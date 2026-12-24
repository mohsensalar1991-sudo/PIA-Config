# -*- coding: utf-8 -*-
"""
Build AmneziaWG (.conf) configs for every PIA region that has AWG servers.

How it works
------------
* Reads PIA's cached region list: C:\\Program Files\\Private Internet Access\\data\\data.json
  (regions[].servers.awg = list of {ip, port} of AmneziaWG servers)
* Reads the logged-in account token: ...\\data\\account.json  (needs Administrator)
* For every AWG server:
     1) generate a fresh WireGuard keypair (Curve25519, pure python)
     2) GET https://<server>:<port>/add-awg-key?pubkey=<b64>&pt=<token>
        -> JSON: server_key, server_ip, server_port, peer_ip, dns_servers, obfuscation{jc,jmin,jmax,s1,s2,h1..h4}
     3) write an AmneziaWG config file (configs/<region>-<ip-with-underscores>.conf)
* Pins each server's self-signed certificate (SHA-256, AWG/cert-pins.json, TOFU) and checks it
  BEFORE sending the account token
* Writes manifest.json + manifest.csv (resume-friendly: skips regions in build-progress.json)

Run elevated (Administrator) because account.json is admin-only.
Usage: python awg_build_all.py [--force] [--workers 16] [--retry-failed] [--accept-new-certs] [--reset-pins]
"""
import base64, csv, hashlib, http.client, json, os, ssl, sys, time, traceback
from concurrent.futures import ThreadPoolExecutor, as_completed
import urllib.parse, urllib.error

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)                      # ...\PIA-Config
OUTDIR = os.path.join(ROOT, "AWG")
CONFDIR = os.path.join(OUTDIR, "configs")
MANIFEST = os.path.join(OUTDIR, "manifest.json")
CSVFILE = os.path.join(OUTDIR, "manifest.csv")
PROGRESS = os.path.join(OUTDIR, "build-progress.json")
PINS = os.path.join(OUTDIR, "cert-pins.json")
DATA = r"C:\Program Files\Private Internet Access\data\data.json"
ACCOUNT = r"C:\Program Files\Private Internet Access\data\account.json"

# Results of the manual handshake tests done on 2026-12-24 (kept as known facts)
TESTED = {
    ("greenland", "91.90.120.131"): ("ok", "2026-12-24 handshake OK, traffic via Greenland"),
    ("greenland", "91.90.120.143"): ("ok", "2026-12-24 handshake OK"),
    ("greenland", "91.90.120.134"): ("failed", "2026-12-24 no handshake reply"),
    ("us_california", "136.144.33.12"): ("ok", "2026-12-24 handshake OK, Los Angeles 136.144.33.55"),
    ("us_california", "136.144.33.2"): ("failed", "2026-12-24 add-awg-key SSL EOF, no config"),
    ("us_california", "147.90.21.4"): ("failed", "2026-12-24 no handshake reply"),
    ("us_south_west", "181.214.93.24"): ("ok", "2026-12-24 handshake OK after server list refresh (Dallas)"),
    ("us_south_west", "181.214.93.23"): ("ok", "2026-12-24 handshake OK, Dallas 181.214.93.34"),
    ("us_south_west", "181.214.93.3"): ("ok", "2026-12-24 handshake OK, Dallas"),
    ("hk", "69.33.198.13"): ("failed", "2026-12-24 add-awg-key HTTP 408, no config"),
}

P = 2**255 - 19
A24 = 121665


def _cswap(swap, x2, x3):
    dummy = -swap & (x2 ^ x3)
    return x2 ^ dummy, x3 ^ dummy


def x25519(k_bytes, u_bytes):
    k = bytearray(k_bytes)
    k[0] &= 248
    k[31] &= 127
    k[31] |= 64
    k = int.from_bytes(k, "little")
    u = int.from_bytes(u_bytes, "little") & ((1 << 255) - 1)
    x_1 = u
    x_2, z_2 = 1, 0
    x_3, z_3 = u, 1
    swap = 0
    for t in range(254, -1, -1):
        k_t = (k >> t) & 1
        swap ^= k_t
        x_2, x_3 = _cswap(swap, x_2, x_3)
        z_2, z_3 = _cswap(swap, z_2, z_3)
        swap = k_t
        A = (x_2 + z_2) % P
        AA = (A * A) % P
        B = (x_2 - z_2) % P
        BB = (B * B) % P
        E = (AA - BB) % P
        C = (x_3 + z_3) % P
        D = (x_3 - z_3) % P
        DA = (D * A) % P
        CB = (C * B) % P
        x_3 = pow((DA + CB) % P, 2, P)
        z_3 = (x_1 * pow((DA - CB) % P, 2, P)) % P
        x_2 = (AA * BB) % P
        z_2 = (E * (AA + A24 * E)) % P
    x_2, x_3 = _cswap(swap, x_2, x_3)
    z_2, z_3 = _cswap(swap, z_2, z_3)
    res = (x_2 * pow(z_2, P - 2, P)) % P
    return res.to_bytes(32, "little")


def b64(b):
    return base64.b64encode(b).decode()


def write_json(path, obj):
    tmp = path + ".tmp"
    with open(tmp, "w", encoding="utf-8") as f:
        json.dump(obj, f, ensure_ascii=False, indent=1)
    os.replace(tmp, path)


def make_conf(priv, data):
    obf = data.get("obfuscation") or {}
    dns = data.get("dns_servers") or ["10.0.0.243", "10.0.0.242"]
    lines = [
        "[Interface]",
        "PrivateKey = " + b64(priv),
        "Address = %s/32" % data["peer_ip"],
        "DNS = " + ", ".join(dns),
        "MTU = 1380",
        "Jc = %s" % obf.get("jc", 0),
        "Jmin = %s" % obf.get("jmin", 0),
        "Jmax = %s" % obf.get("jmax", 0),
        "S1 = %s" % obf.get("s1", 0),
        "S2 = %s" % obf.get("s2", 0),
        "H1 = %s" % obf.get("h1", 0),
        "H2 = %s" % obf.get("h2", 0),
        "H3 = %s" % obf.get("h3", 0),
        "H4 = %s" % obf.get("h4", 0),
        "",
        "[Peer]",
        "PublicKey = " + data["server_key"],
        "Endpoint = %s:%s" % (data.get("server_ip"), data.get("server_port")),
        "AllowedIPs = 0.0.0.0/0",
        "PersistentKeepalive = 25",
        "",
    ]
    return "\r\n".join(lines)


class CertPinError(Exception):
    pass


def request_key(ctx, token, ip, port, pub_b64, pins, accept_new):
    """Checks the self-signed cert fingerprint BEFORE sending the token; returns (json, fp, new_pin)."""
    key = "%s:%d" % (ip, port)
    conn = http.client.HTTPSConnection(ip, port, timeout=20, context=ctx)
    try:
        conn.connect()
        der = conn.sock.getpeercert(binary_form=True)
        fp = hashlib.sha256(der).hexdigest()
        pinned = pins.get(key)
        if pinned and pinned != fp and not accept_new:
            raise CertPinError(
                "certificate changed for %s (pinned %s..., got %s...); run with --accept-new-certs if PIA rotated it"
                % (key, pinned[:12], fp[:12]))
        new_pin = (pinned != fp)
        path = "/add-awg-key?pubkey=%s&pt=%s" % (
            urllib.parse.quote(pub_b64, safe=""), urllib.parse.quote(token, safe=""))
        conn.request("GET", path, headers={"User-Agent": "PIA/3.8.0"})
        r = conn.getresponse()
        body = r.read().decode("utf-8", "replace")
        if r.status != 200:
            raise urllib.error.HTTPError(
                "https://%s:%d%s" % (ip, port, path), r.status, r.reason, r.headers, None)
        return json.loads(body), fp, new_pin
    finally:
        conn.close()


def fetch_server(rid, ip, port, token, pins, accept_new):
    """Runs in worker thread; returns server record dict."""
    sr = {"ip": ip, "port": port, "api_ok": False, "error": None, "peer_ip": None,
          "conf": None, "pubkey": None, "cert_fp": None, "new_pin": False}
    ctx = ssl.create_default_context()
    ctx.check_hostname = False
    ctx.verify_mode = ssl.CERT_NONE
    priv = os.urandom(32)
    pub_b64 = b64(x25519(priv, bytes([9]) + bytes(31)))
    for attempt in (1, 2, 3):
        try:
            d, fp, new_pin = request_key(ctx, token, ip, port, pub_b64, pins, accept_new)
            sr["cert_fp"] = fp
            sr["new_pin"] = new_pin
            if d.get("status") == "OK" and d.get("server_key") and d.get("peer_ip"):
                fname = "%s-%s.conf" % (rid, ip.replace(".", "_"))
                conf_path = os.path.join(CONFDIR, fname)
                tmp = conf_path + ".tmp"
                with open(tmp, "w", encoding="utf-8", newline="") as f:
                    f.write(make_conf(priv, d))
                os.replace(tmp, conf_path)
                sr.update({"api_ok": True, "peer_ip": d.get("peer_ip"), "pubkey": pub_b64,
                           "conf": "configs/" + fname})
                break
            sr["error"] = "unexpected response: " + json.dumps(d)[:200]
            if attempt < 3:
                time.sleep(1.0 * attempt)
                continue
            break
        except CertPinError as e:
            sr["error"] = str(e)
            break
        except urllib.error.HTTPError as e:
            sr["error"] = "HTTP %s" % e.code
            if e.code == 429 and attempt < 3:
                time.sleep(8 * attempt)
                continue
            break
        except Exception as e:
            sr["error"] = repr(e)
            if attempt < 3:
                time.sleep(1.0 * attempt)
    return sr


def main():
    args = sys.argv[1:]
    force = "--force" in args
    retry_failed = "--retry-failed" in args
    accept_new = "--accept-new-certs" in args
    reset_pins = "--reset-pins" in args
    workers = 16
    if "--workers" in args:
        workers = int(args[args.index("--workers") + 1])
    os.makedirs(CONFDIR, exist_ok=True)
    try:
        acc = json.load(open(ACCOUNT, "r", encoding="utf-8"))
    except Exception as e:
        print("ERROR: cannot read PIA account.json at %s (%s)" % (ACCOUNT, e))
        print("Install PIA VPN, log in once, and run Setup as Administrator.")
        return 1
    token = acc.get("token") or ""
    if not token:
        print("ERROR: no token in account.json (is PIA logged in?)")
        return 1
    try:
        data = json.load(open(DATA, "r", encoding="utf-8"))
    except Exception as e:
        print("ERROR: cannot read PIA data.json at %s (%s)" % (DATA, e))
        print("Open the PIA client once (so it caches the server list), then run Setup again.")
        return 1
    regions = data.get("cachedModernRegionsList", {}).get("regions", [])
    regions = [r for r in regions if (r.get("servers") or {}).get("awg")]

    progress = {}
    if os.path.exists(PROGRESS) and not force:
        try:
            progress = json.load(open(PROGRESS, "r", encoding="utf-8"))
        except Exception:
            progress = {}

    pins = {}
    if os.path.exists(PINS) and not reset_pins:
        try:
            pins = json.load(open(PINS, "r", encoding="utf-8"))
        except Exception:
            pins = {}
    if not isinstance(pins, dict):
        pins = {}

    todo_regions = [r for r in regions if r["id"] not in progress]
    tasks = []
    for r in todo_regions:
        for s in (r.get("servers") or {}).get("awg") or []:
            tasks.append((r["id"], s.get("ip"), int(s.get("port") or 1338)))

    retry_rids = set()
    if retry_failed and not force:
        for r in regions:
            rid = r["id"]
            if rid not in progress:
                continue
            have = {x.get("ip"): x for x in progress[rid].get("servers", [])}
            need = []
            for s in (r.get("servers") or {}).get("awg") or []:
                ip = s.get("ip")
                known = have.get(ip)
                conf_file = None
                if known and known.get("conf"):
                    conf_file = os.path.join(OUTDIR, known["conf"].replace("/", os.sep))
                if known and known.get("api_ok") and conf_file and os.path.exists(conf_file):
                    continue
                need.append((rid, ip, int(s.get("port") or 1338)))
            if need:
                retry_rids.add(rid)
                tasks.extend(need)

    results = {}
    start = time.time()
    if tasks:
        with ThreadPoolExecutor(max_workers=workers) as ex:
            futs = {ex.submit(fetch_server, rid, ip, port, token, pins, accept_new): (rid, ip) for rid, ip, port in tasks}
            done = 0
            for fut in as_completed(futs):
                key = futs[fut]
                try:
                    results[key] = fut.result()
                except Exception as e:
                    results[key] = {"ip": key[1], "port": 1338, "api_ok": False, "error": repr(e),
                                    "peer_ip": None, "conf": None, "pubkey": None}
                done += 1
                if done % 60 == 0:
                    print("progress %d/%d  %.0fs" % (done, len(tasks), time.time() - start), flush=True)

    for r in todo_regions:
        rid = r["id"]
        rec = {"id": rid, "name": r.get("name", rid), "country": r.get("country", ""), "servers": []}
        for s in (r.get("servers") or {}).get("awg") or []:
            ip = s.get("ip")
            sr = results.get((rid, ip)) or {"ip": ip, "port": int(s.get("port") or 1338),
                                            "api_ok": False, "error": "no result", "peer_ip": None,
                                            "conf": None, "pubkey": None}
            t = TESTED.get((rid, ip))
            sr["tested"] = t[0] if t else None
            sr["test_note"] = t[1] if t else None
            rec["servers"].append(sr)
        ok_servers = [x for x in rec["servers"] if x.get("api_ok")]
        tested_ok = [x for x in rec["servers"] if x.get("tested") == "ok"]
        if tested_ok:
            primary = tested_ok[0]["ip"]
        elif ok_servers:
            primary = ok_servers[0]["ip"]
        else:
            primary = None
        rec["primary"] = primary
        if tested_ok:
            rec["region_tested"] = "ok"
        elif any(x.get("tested") == "failed" for x in rec["servers"]):
            rec["region_tested"] = "failed"
        else:
            rec["region_tested"] = None
        progress[rid] = rec

    for rid in retry_rids:
        rec = progress.get(rid)
        if not rec:
            continue
        by_ip = {x.get("ip"): x for x in rec.get("servers", [])}
        for (rrid, ip), sr in results.items():
            if rrid != rid:
                continue
            t = TESTED.get((rid, ip))
            sr["tested"] = t[0] if t else None
            sr["test_note"] = t[1] if t else None
            by_ip[ip] = sr
        merged = []
        seen = set()
        for x in rec.get("servers", []):
            ip = x.get("ip")
            merged.append(by_ip.get(ip, x))
            seen.add(ip)
        for ip, x in by_ip.items():
            if ip not in seen:
                merged.append(x)
        rec["servers"] = merged
        ok_servers = [x for x in merged if x.get("api_ok")]
        tested_ok = [x for x in merged if x.get("tested") == "ok"]
        if tested_ok:
            rec["primary"] = tested_ok[0]["ip"]
        elif ok_servers:
            rec["primary"] = ok_servers[0]["ip"]
        else:
            rec["primary"] = None
        rec["region_tested"] = "ok" if tested_ok else (
            "failed" if any(x.get("tested") == "failed" for x in merged) else None)
        progress[rid] = rec

    pins_changed = False
    for sr in results.values():
        fp = sr.get("cert_fp")
        if fp and sr.get("new_pin"):
            key = "%s:%d" % (sr.get("ip"), int(sr.get("port") or 1338))
            if pins.get(key) != fp:
                pins[key] = fp
                pins_changed = True
    if pins_changed or reset_pins:
        write_json(PINS, pins)

    write_json(PROGRESS, progress)

    out_regions = [progress[r["id"]] for r in regions if r["id"] in progress]
    manifest = {
        "project": "pia-awg-configs",
        "generated": time.strftime("%Y-%m-%d %H:%M:%S"),
        "source": "add-awg-key endpoint per AWG server, token from account.json",
        "counts": {
            "regions": len(out_regions),
            "regions_with_config": sum(1 for x in out_regions if x.get("primary")),
            "server_configs": sum(1 for x in out_regions for s in x["servers"] if s.get("api_ok")),
            "tested_ok_servers": sum(1 for x in out_regions for s in x["servers"] if s.get("tested") == "ok"),
            "tested_failed_servers": sum(1 for x in out_regions for s in x["servers"] if s.get("tested") == "failed"),
        },
        "regions": out_regions,
    }
    write_json(MANIFEST, manifest)
    if force:
        keep = set()
        for x in out_regions:
            for s in x["servers"]:
                if s.get("conf"):
                    keep.add(os.path.basename(s["conf"]))
        removed = 0
        for fname in os.listdir(CONFDIR):
            if fname.lower().endswith(".conf") and fname not in keep:
                try:
                    os.remove(os.path.join(CONFDIR, fname))
                    removed += 1
                except OSError:
                    pass
        if removed:
            print("removed %d orphan config file(s)" % removed)
    with open(CSVFILE, "w", encoding="utf-8-sig", newline="") as f:
        w = csv.writer(f)
        w.writerow(["region_id", "region_name", "country", "server_ip", "port", "api_status", "peer_ip",
                    "conf", "tested", "test_note"])
        for x in out_regions:
            for s in x["servers"]:
                w.writerow([x["id"], x["name"], x["country"], s["ip"], s["port"],
                            "ok" if s["api_ok"] else ("error: " + str(s["error"])[:80]),
                            s.get("peer_ip") or "", s.get("conf") or "",
                            s.get("tested") or "", s.get("test_note") or ""])
    print("DONE regions=%d with_config=%d configs=%d tested_ok=%d tested_failed=%d in %.0fs" % (
        manifest["counts"]["regions"], manifest["counts"]["regions_with_config"],
        manifest["counts"]["server_configs"], manifest["counts"]["tested_ok_servers"],
        manifest["counts"]["tested_failed_servers"], time.time() - start))
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except Exception:
        with open(os.path.join(OUTDIR, "build-error.txt"), "w", encoding="utf-8") as f:
            f.write(traceback.format_exc())
        raise

# -*- coding: utf-8 -*-
"""Phase 0 experiment 1: PIA login token, server list (v6/v7), verified AWG API call.

Uses only stdlib. Never prints the password, token or generated private key.
Writes a sanitized JSON result file and (on success) a temporary .conf file.
"""
import argparse
import base64
import hashlib
import http.client
import importlib.util
import json
import os
import socket
import ssl
import sys
import urllib.error
import urllib.parse
import urllib.request
from datetime import datetime, timezone


REPO_ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
TOOLS_PY = os.path.join(REPO_ROOT, "tools", "awg_build_all.py")

TOKEN_URL = "https://www.privateinternetaccess.com/api/client/v2/token"
SERVERLIST_V6 = "https://serverlist.piaservers.net/vpninfo/servers/v6"
SERVERLIST_V7 = "https://serverlist.piaservers.net/vpninfo/servers/v7"


def load_x25519():
    spec = importlib.util.spec_from_file_location("awg_build_all_local", TOOLS_PY)
    mod = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(mod)
    return mod.x25519, mod.b64


def write_json(path, obj):
    os.makedirs(os.path.dirname(os.path.abspath(path)), exist_ok=True)
    with open(path, "w", encoding="utf-8") as f:
        json.dump(obj, f, indent=2, ensure_ascii=False)


class HostVerifiedHTTPSConnection(http.client.HTTPSConnection):
    """Connect to a fixed IP while verifying the certificate for hostname/SNI."""

    def __init__(self, ip, host, port, context, timeout=25):
        super().__init__(host, port, timeout=timeout, context=context)
        self._p0_ip = ip
        self._p0_context = context

    def connect(self):
        sock = socket.create_connection((self._p0_ip, self.port), self.timeout)
        try:
            self.sock = self._p0_context.wrap_socket(sock, server_hostname=self.host)
        except Exception:
            sock.close()
            raise


def fetch_serverlist(url, timeout=25):
    """PIA serverlist responses are multi-line: the JSON object is on the first
    line and a signature follows. Parse only the first JSON value."""
    req = urllib.request.Request(url, headers={"User-Agent": "PIAConfig-Phase0/1.0"})
    with urllib.request.urlopen(req, timeout=timeout) as r:
        status = r.status
        raw = r.read()
    text = raw.decode("utf-8", "replace").lstrip("\ufeff \t\r\n")
    start = text.find("{")
    if start < 0:
        raise ValueError("no JSON object in serverlist response")
    data, end = json.JSONDecoder().raw_decode(text[start:])
    trailing = [ln for ln in text[start + end:].splitlines() if ln.strip()]
    return status, len(raw), data, len(trailing)


def awg_entries(region):
    awg = (region.get("servers") or {}).get("awg")
    if isinstance(awg, dict):
        return [awg]
    if isinstance(awg, list):
        return awg
    return []


def serverlist_summary(data):
    regions = data.get("regions", []) if isinstance(data, dict) else []
    groups = set()
    awg_regions = 0
    awg_servers = 0
    awg_sample = None
    for r in regions:
        servers = r.get("servers") or {}
        for g in servers.keys():
            groups.add(g)
        awg = awg_entries(r)
        if awg:
            awg_regions += 1
            awg_servers += len(awg)
            if awg_sample is None and isinstance(awg[0], dict):
                awg_sample = {k: awg[0].get(k) for k in ("ip", "cn", "port") if k in awg[0]}
                awg_sample["keys"] = sorted(awg[0].keys())
    return {
        "top_level_keys": sorted(data.keys()) if isinstance(data, dict) else [],
        "regions": len(regions),
        "server_groups": sorted(groups),
        "has_awg_group": "awg" in groups,
        "awg_regions": awg_regions,
        "awg_servers": awg_servers,
        "awg_sample": awg_sample,
    }


def decode_jwt_times(token):
    parts = token.split(".")
    if len(parts) != 3:
        return {"jwt": False}
    try:
        payload = parts[1] + "=" * (-len(parts[1]) % 4)
        d = json.loads(base64.urlsafe_b64decode(payload).decode("utf-8", "replace"))
    except Exception:
        return {"jwt": True, "payload_parse": "failed"}
    out = {"jwt": True}
    for key in ("iat", "exp", "nbf"):
        v = d.get(key)
        if isinstance(v, (int, float)):
            out[key] = int(v)
            out[key + "_utc"] = datetime.fromtimestamp(v, timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")
    if isinstance(out.get("iat"), int) and isinstance(out.get("exp"), int):
        out["lifetime_seconds"] = out["exp"] - out["iat"]
    return out


def build_conf(priv_b64, data, chosen_ip, chosen_port):
    obf = data.get("obfuscation") or {}
    dns = data.get("dns_servers") or ["10.0.0.243", "10.0.0.242"]
    server_ip = data.get("server_ip") or chosen_ip
    server_port = data.get("server_port") or chosen_port
    lines = [
        "[Interface]",
        "PrivateKey = " + priv_b64,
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
        "Endpoint = %s:%s" % (server_ip, server_port),
        "AllowedIPs = 0.0.0.0/0",
        "PersistentKeepalive = 25",
        "",
    ]
    return "\r\n".join(lines)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--ca", required=True)
    ap.add_argument("--work", required=True)
    ap.add_argument("--results", required=True)
    ap.add_argument("--conf", required=True)
    ap.add_argument("--region", default="")
    args = ap.parse_args()

    result = {
        "experiment1": {
            "status": "failed",
            "credentials_present": False,
            "token": {},
            "serverlist": {},
            "chosen_server": {},
            "cert_verification": {},
            "add_awg_key": {},
            "config_written": False,
            "errors": [],
        }
    }
    user = os.environ.get("PIA_USER", "")
    password = os.environ.get("PIA_PASS", "")
    token = ""
    priv_b64 = ""

    def redact(text):
        s = str(text)
        if token:
            s = s.replace(token, "***")
        if password:
            s = s.replace(password, "***")
        if priv_b64:
            s = s.replace(priv_b64, "***")
        return s[:400]

    exp = result["experiment1"]
    try:
        if not user or not password:
            exp["status"] = "blocked"
            exp["errors"].append("PIA_USER / PIA_PASS secrets not set")
            write_json(args.results, result)
            print("exp1: blocked (no credentials)")
            return 0
        exp["credentials_present"] = True

        # 1) token
        body = urllib.parse.urlencode({"username": user, "password": password}).encode("utf-8")
        req = urllib.request.Request(
            TOKEN_URL, data=body, method="POST",
            headers={"User-Agent": "PIAConfig-Phase0/1.0",
                     "Content-Type": "application/x-www-form-urlencoded"})
        try:
            with urllib.request.urlopen(req, timeout=25) as r:
                status = r.status
                raw = r.read()
        except urllib.error.HTTPError as e:
            exp["errors"].append("token endpoint HTTP %s" % e.code)
            write_json(args.results, result)
            print("exp1: token request failed HTTP", e.code)
            return 0
        d = json.loads(raw.decode("utf-8", "replace"))
        token = d.get("token") or ""
        if not token:
            exp["errors"].append("token missing in response")
            write_json(args.results, result)
            print("exp1: token missing")
            return 0
        analysis = decode_jwt_times(token)
        analysis["hex_charset"] = all(c in "0123456789abcdefABCDEF" for c in token)
        exp["token"] = {"acquired": True, "http_status": status,
                        "response_keys": sorted(d.keys()),
                        "length": len(token), "analysis": analysis}
        print("exp1: token acquired")

        # 2) server lists
        for name, url in (("v6", SERVERLIST_V6), ("v7", SERVERLIST_V7)):
            try:
                st, size, data, siglines = fetch_serverlist(url)
                summ = serverlist_summary(data)
                summ["http_status"] = st
                summ["bytes"] = size
                summ["trailing_signature_lines"] = siglines
                summ["url"] = url
                exp["serverlist"][name] = summ
                if name == "v7":
                    serverlist_v7 = data
                print("exp1: serverlist %s ok (awg regions=%s servers=%s)" % (
                    name, summ.get("awg_regions"), summ.get("awg_servers")))
            except Exception as e:
                exp["serverlist"][name] = {"error": redact(repr(e)), "url": url}
                print("exp1: serverlist %s failed" % name)
        if "serverlist_v7" not in locals():
            exp["errors"].append("serverlist v7 unavailable; cannot select AWG server")
            write_json(args.results, result)
            return 0
        with open(os.path.join(args.work, "serverlist-v7.json"), "w", encoding="utf-8") as f:
            json.dump(serverlist_v7, f)

        # 3) choose AWG server
        want = args.region or os.environ.get("PIA_REGION", "")
        preferred = [want] if want else ["us_california", "greenland", "us_south_west"]
        chosen = None
        for rid in preferred:
            for r in serverlist_v7.get("regions", []):
                if r.get("id") != rid:
                    continue
                awg = awg_entries(r)
                if awg:
                    s = awg[0]
                    chosen = {"region": rid, "ip": s.get("ip"), "cn": s.get("cn"),
                              "port": int(s.get("port") or 1338)}
                    break
            if chosen:
                break
        if not chosen:
            for r in serverlist_v7.get("regions", []):
                awg = awg_entries(r)
                if awg:
                    s = awg[0]
                    chosen = {"region": r.get("id"), "ip": s.get("ip"), "cn": s.get("cn"),
                              "port": int(s.get("port") or 1338)}
                    break
        if not chosen:
            exp["errors"].append("no AWG server found in v7 list")
            write_json(args.results, result)
            return 0
        if not chosen.get("ip") and chosen.get("cn"):
            chosen["ip"] = socket.gethostbyname(chosen["cn"])
            chosen["ip_resolved_from_cn"] = True
        if not chosen.get("ip") or not chosen.get("cn"):
            exp["errors"].append("chosen AWG server has no ip or cn")
            write_json(args.results, result)
            return 0
        exp["chosen_server"] = chosen
        print("exp1: chosen server", chosen["region"], chosen["cn"], chosen["port"])

        # 4) TLS verification against PIA CA + server cn BEFORE sending token
        cert = {}
        try:
            ctx = ssl.create_default_context(cafile=args.ca)
            ctx.check_hostname = True
            ctx.verify_mode = ssl.CERT_REQUIRED
            probe = HostVerifiedHTTPSConnection(
                chosen["ip"], chosen["cn"], chosen["port"], ctx, timeout=20)
            probe.connect()
            try:
                pc = probe.sock.getpeercert()
                der = probe.sock.getpeercert(binary_form=True)
                subject = {k: v for t in pc.get("subject", ()) for k, v in t}
                issuer = {k: v for t in pc.get("issuer", ()) for k, v in t}
                cert = {
                    "verified": True,
                    "subject_cn": subject.get("commonName"),
                    "issuer_cn": issuer.get("commonName"),
                    "not_after": pc.get("notAfter"),
                    "sha256": hashlib.sha256(der).hexdigest(),
                }
            finally:
                probe.close()
            exp["cert_verification"] = cert
            print("exp1: TLS cert verified against PIA CA and cn")
        except Exception as e:
            exp["cert_verification"] = {"verified": False, "error": redact(repr(e))}
            exp["errors"].append("TLS verification failed; token NOT sent")
            # hard stop: token must not be sent to an unverified server
            exp["status"] = "failed"
            write_json(args.results, result)
            print("exp1: TLS verification failed:", exp["cert_verification"]["error"])
            return 0

        # 5) generate keypair and call add-awg-key over the verified connection
        x25519, b64 = load_x25519()
        priv = os.urandom(32)
        priv_b64 = b64(priv)
        pub_b64 = b64(x25519(priv, bytes([9]) + bytes(31)))
        path = "/add-awg-key?pubkey=%s&pt=%s" % (
            urllib.parse.quote(pub_b64, safe=""), urllib.parse.quote(token, safe=""))
        conn = HostVerifiedHTTPSConnection(
            chosen["ip"], chosen["cn"], chosen["port"], ctx, timeout=25)
        try:
            conn.request("GET", path, headers={"User-Agent": "PIA/3.8.0"})
            resp = conn.getresponse()
            rstatus = resp.status
            raw_body = resp.read()
        finally:
            conn.close()
        add = {"http_status": rstatus, "ok": False}
        if rstatus != 200:
            exp["errors"].append("add-awg-key HTTP %s" % rstatus)
            exp["add_awg_key"] = add
            write_json(args.results, result)
            print("exp1: add-awg-key HTTP", rstatus)
            return 0
        data = json.loads(raw_body.decode("utf-8", "replace"))
        ok = data.get("status") == "OK" and bool(data.get("server_key")) and bool(data.get("peer_ip"))
        add.update({
            "ok": ok,
            "status_field": data.get("status"),
            "response_keys": sorted(data.keys()),
            "has_server_key": bool(data.get("server_key")),
            "peer_ip": data.get("peer_ip"),
            "server_ip": data.get("server_ip"),
            "server_port": data.get("server_port"),
            "dns_servers": data.get("dns_servers"),
            "obfuscation": data.get("obfuscation"),
        })
        exp["add_awg_key"] = add
        if not ok:
            exp["errors"].append("unexpected add-awg-key response")
            write_json(args.results, result)
            return 0

        # 6) write temporary config (contains private key; runner temp only)
        conf_text = build_conf(priv_b64, data, chosen["ip"], chosen["port"])
        os.makedirs(os.path.dirname(os.path.abspath(args.conf)), exist_ok=True)
        with open(args.conf, "w", encoding="utf-8", newline="") as f:
            f.write(conf_text)
        exp["config_written"] = True
        exp["status"] = "passed"
        write_json(args.results, result)
        print("exp1: passed (config generated)")
        return 0
    except Exception as e:  # noqa: BLE001 - sanitized result must always be written
        exp["errors"].append(redact(repr(e)))
        write_json(args.results, result)
        print("exp1: failed:", exp["errors"][-1])
        return 0


if __name__ == "__main__":
    raise SystemExit(main())

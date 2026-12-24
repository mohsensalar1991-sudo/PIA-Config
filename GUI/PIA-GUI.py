# -*- coding: utf-8 -*-
"""
PIA VPN / AWG control panel - local web GUI (stdlib only).

* Self-elevates (UAC) because installing an AmneziaWG tunnel needs Administrator.
* Serves a small RTL Persian HTML control panel at http://127.0.0.1:8765 and opens it in the browser.
* Reads AWG\\manifest.json (built by tools\\awg_build_all.py) for the list of regions/servers.
* Buttons: connect (choose region), disconnect / restore, refresh status, reset PIA settings, quit.
"""
import ctypes
import json
import os
import re
import secrets
import subprocess
import sys
import threading
import time
import urllib.request
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
MANIFEST = os.path.join(ROOT, "AWG", "manifest.json")
GUI_EXE = r"C:\Program Files\AmneziaWG\amneziawg.exe"
AWG_EXE = r"C:\Program Files\AmneziaWG\awg.exe"
UI_FILE = os.path.join(HERE, "ui.html")
LEGACY_RESET = os.path.join(ROOT, "legacy-pia-client", "Reset-PIA-Defaults.ps1")
PIACTL = r"C:\Program Files\Private Internet Access\piactl.exe"
SERVICE_PREFIX = "AmneziaWGTunnel$"
IDLE_EXIT_SEC = 45 * 60

LAST_REQ = time.time()
STATE_LOCK = threading.Lock()
TOKEN = secrets.token_hex(16)


def is_admin():
    try:
        return bool(ctypes.windll.shell32.IsUserAnAdmin())
    except Exception:
        return False


def msgbox(text, flags=0x30):
    try:
        ctypes.windll.user32.MessageBoxW(None, text, "PIA VPN - AWG", flags)
    except Exception:
        pass


NO_WINDOW = getattr(subprocess, "CREATE_NO_WINDOW", 0)


def run_cmd(args, timeout=60):
    try:
        p = subprocess.run(args, capture_output=True, text=True, timeout=timeout, errors="replace", creationflags=NO_WINDOW, stdin=subprocess.DEVNULL)
        return p.returncode, (p.stdout or "") + (p.stderr or "")
    except Exception as e:
        return -1, repr(e)


def list_tunnels():
    """Returns list of {name, state} for installed AmneziaWG tunnel services (locale-independent)."""
    names = []
    try:
        import winreg
        root = winreg.OpenKey(winreg.HKEY_LOCAL_MACHINE, r"SYSTEM\CurrentControlSet\Services")
        try:
            i = 0
            while True:
                try:
                    nm = winreg.EnumKey(root, i)
                except OSError:
                    break
                if nm.startswith(SERVICE_PREFIX):
                    names.append(nm[len(SERVICE_PREFIX):])
                i += 1
        finally:
            winreg.CloseKey(root)
    except Exception:
        return []
    if not names:
        return []
    ps = ("Get-Service -Name " + ",".join("'AmneziaWGTunnel$%s'" % n.replace("'", "''") for n in names)
          + " -ErrorAction SilentlyContinue | ForEach-Object { $_.Name + '|' + $_.Status }")
    rc, out = run_cmd(["powershell.exe", "-NoProfile", "-Command", ps], timeout=30)
    states = {}
    for line in (out or "").splitlines():
        if "|" in line:
            nm, st = line.split("|", 1)
            nm = nm.strip()
            if nm.startswith(SERVICE_PREFIX):
                states[nm[len(SERVICE_PREFIX):]] = st.strip().upper()
    return [{"name": n, "state": states.get(n, "UNKNOWN")} for n in names]


def tunnel_handshake():
    """True = AWG handshake present, False = none, None = cannot tell (awg.exe missing or failed)."""
    if not os.path.exists(AWG_EXE):
        return None
    rc, out = run_cmd([AWG_EXE, "show"], timeout=15)
    if rc != 0:
        return None
    for line in (out or "").splitlines():
        s = line.strip().lower()
        if s.startswith("latest handshake:"):
            if "none" not in s:
                return True
        if s.startswith("transfer:"):
            m = re.search(r"transfer:\s*([0-9]+(?:\.[0-9]+)?)\s*[a-z]*\s*received", s)
            if m and float(m.group(1)) > 0:
                return True
    return False


IP_CACHE = {"t": 0.0, "v": None}


def ip_info(force=False):
    now = time.time()
    if not force and (now - IP_CACHE["t"]) < 8:
        return IP_CACHE["v"]
    res = None
    # provider 1: ipinfo.io (HTTPS)
    try:
        req = urllib.request.Request("https://ipinfo.io/json", headers={"User-Agent": "curl/8"})
        with urllib.request.urlopen(req, timeout=4) as r:
            d = json.loads(r.read().decode("utf-8", "replace"))
            if d.get("ip"):
                res = {"ip": d.get("ip"), "country": d.get("country"), "cc": d.get("country"),
                       "region": d.get("region"), "city": d.get("city"), "isp": d.get("org")}
    except Exception:
        pass
    # provider 2: ip-api.com (plain HTTP fallback; free tier has no HTTPS)
    if res is None:
        try:
            req = urllib.request.Request("http://ip-api.com/json", headers={"User-Agent": "curl/8"})
            with urllib.request.urlopen(req, timeout=4) as r:
                d = json.loads(r.read().decode("utf-8", "replace"))
                if d.get("status") == "success":
                    res = {"ip": d.get("query"), "country": d.get("country"), "cc": d.get("countryCode"),
                           "region": d.get("regionName"), "city": d.get("city"), "isp": d.get("isp")}
        except Exception:
            pass
    IP_CACHE["t"] = time.time()
    IP_CACHE["v"] = res
    return res


def pia_state():
    if not os.path.exists(PIACTL):
        return None
    rc, out = run_cmd([PIACTL, "get", "connectionstate"], timeout=15)
    return out.strip() if rc == 0 else None


def load_manifest():
    try:
        with open(MANIFEST, "r", encoding="utf-8") as f:
            return json.load(f)
    except Exception:
        return {"regions": []}


def load_ui():
    with open(UI_FILE, "r", encoding="utf-8") as f:
        return f.read().replace("__PIA_TOKEN__", TOKEN).encode("utf-8")


def conf_path(region_id, server_ip=None):
    m = load_manifest()
    for r in m.get("regions", []):
        if r.get("id") == region_id:
            picks = []
            for s in r.get("servers", []):
                if server_ip and s.get("ip") != server_ip:
                    continue
                if s.get("api_ok") and s.get("conf"):
                    picks.append(s)
            if not picks:
                return None, None
            # prefer tested-ok, then primary, then first
            for s in picks:
                if s.get("tested") == "ok":
                    return os.path.join(ROOT, "AWG", s["conf"].replace("/", os.sep)), s["ip"]
            for s in picks:
                if s.get("ip") == r.get("primary"):
                    return os.path.join(ROOT, "AWG", s["conf"].replace("/", os.sep)), s["ip"]
            return os.path.join(ROOT, "AWG", picks[0]["conf"].replace("/", os.sep)), picks[0]["ip"]
    return None, None


def disconnect_all():
    removed = []
    for t in list_tunnels():
        run_cmd([GUI_EXE, "/uninstalltunnelservice", t["name"]], timeout=30)
        removed.append(t["name"])
    if removed:
        time.sleep(1.5)
    return removed


def do_connect(region_id, server_ip=None):
    with STATE_LOCK:
        if not os.path.exists(GUI_EXE):
            return {"ok": False, "message": "کلاینت AmneziaWG نصب نیست (C:\\Program Files\\AmneziaWG)"}
        conf, srv = conf_path(region_id, server_ip)
        if not conf or not os.path.exists(conf):
            return {"ok": False, "message": "کانفیگی برای این منطقه ساخته نشده است"}
        old = disconnect_all()
        before = ip_info(True)
        before_ip = (before or {}).get("ip")
        rc, out = run_cmd([GUI_EXE, "/installtunnelservice", conf], timeout=40)
        connected = False
        handshake = None
        info = None
        tunnels = []
        reason = ""
        for _ in range(12):
            time.sleep(2)
            tunnels = list_tunnels()
            running = any(t["state"] == "RUNNING" for t in tunnels)
            handshake = tunnel_handshake() if running else None
            info = ip_info(True)
            after_ip = (info or {}).get("ip")
            ip_changed = bool(before_ip and after_ip and before_ip != after_ip)
            if running:
                connected = handshake if handshake is not None else ip_changed
            else:
                connected = False
            if connected:
                break
            if not running:
                reason = "سرویس تونل اجرا نشد"
            elif handshake is False:
                reason = "هندشیک انجام نشد (سرور جواب نداد)"
            elif handshake is None and not ip_changed:
                reason = "ترافیک از تونل عبور نکرد"
        msg = "اتصال برقرار شد" if connected else (
            "اتصال برقرار نشد" + (" — " + reason if reason else " یا هنوز کامل نشده"))
        return {"ok": bool(connected), "message": msg, "server": srv, "replaced": old,
                "tunnels": tunnels, "ip": info, "install_rc": rc,
                "handshake": handshake, "ip_before": before_ip}


class Handler(BaseHTTPRequestHandler):
    server_version = "PIAGUI/1.0"

    def log_message(self, *a):
        pass

    def _send(self, code, body, ctype="application/json; charset=utf-8"):
        if isinstance(body, (dict, list)):
            body = json.dumps(body, ensure_ascii=False).encode("utf-8")
        elif isinstance(body, str):
            body = body.encode("utf-8")
        self.send_response(code)
        self.send_header("Content-Type", ctype)
        self.send_header("Content-Length", str(len(body)))
        self.send_header("Cache-Control", "no-store")
        self.end_headers()
        self.wfile.write(body)

    def _host_ok(self):
        host = (self.headers.get("Host") or "").strip().lower()
        port = self.server.server_port
        return host in ("127.0.0.1:%d" % port, "localhost:%d" % port)

    def _origin_ok(self):
        origin = self.headers.get("Origin")
        if origin is None:
            return True
        port = self.server.server_port
        return origin.strip().lower() in ("http://127.0.0.1:%d" % port, "http://localhost:%d" % port)

    def do_GET(self):
        global LAST_REQ
        if not self._host_ok():
            self._send(403, {"error": "forbidden"})
            return
        LAST_REQ = time.time()
        path = self.path.split("?")[0]
        if path in ("/", "/index.html"):
            try:
                self._send(200, load_ui(), "text/html; charset=utf-8")
            except Exception:
                self._send(500, "<h1>ui.html missing</h1>", "text/html; charset=utf-8")
            return
        if path == "/api/status":
            info = ip_info()
            tunnels = list_tunnels()
            running = any(t["state"] == "RUNNING" for t in tunnels)
            self._send(200, {"admin": is_admin(), "tunnels": tunnels, "ip": info,
                             "handshake": tunnel_handshake() if running else False,
                             "pia_state": pia_state(), "gui_ok": os.path.exists(GUI_EXE)})
            return
        if path == "/api/regions":
            m = load_manifest()
            rs = []
            for r in m.get("regions", []):
                rs.append({"id": r.get("id"), "name": r.get("name"), "country": r.get("country"),
                           "primary": r.get("primary"), "tested": r.get("region_tested"),
                           "servers": [{"ip": s.get("ip"), "api_ok": s.get("api_ok"),
                                        "tested": s.get("tested")} for s in r.get("servers", [])]})
            self._send(200, {"generated": m.get("generated"), "counts": m.get("counts"), "regions": rs})
            return
        self._send(404, {"error": "not found"})

    def do_POST(self):
        global LAST_REQ
        if not self._host_ok():
            self._send(403, {"ok": False, "error": "forbidden"})
            return
        token = (self.headers.get("X-PIA-Token") or "").strip()
        if not secrets.compare_digest(token.encode("utf-8", "replace"), TOKEN.encode("ascii")):
            self._send(403, {"ok": False, "error": "invalid token"})
            return
        ctype = (self.headers.get("Content-Type") or "").split(";")[0].strip().lower()
        if ctype != "application/json":
            self._send(415, {"ok": False, "error": "expected application/json"})
            return
        if not self._origin_ok():
            self._send(403, {"ok": False, "error": "bad origin"})
            return
        LAST_REQ = time.time()
        path = self.path.split("?")[0]
        n = int(self.headers.get("Content-Length") or 0)
        raw = self.rfile.read(n) if n else b"{}"
        try:
            body = json.loads(raw.decode("utf-8") or "{}")
        except Exception:
            body = {}
        try:
            if path == "/api/connect":
                rid = body.get("region")
                sip = body.get("server")
                res = do_connect(rid, sip)
                res["status"] = {"tunnels": list_tunnels(), "ip": ip_info()}
                self._send(200, res)
                return
            if path == "/api/disconnect":
                with STATE_LOCK:
                    removed = disconnect_all()
                self._send(200, {"ok": True, "removed": removed, "tunnels": list_tunnels(), "ip": ip_info()})
                return
            if path == "/api/reset-pia":
                if not os.path.exists(LEGACY_RESET):
                    self._send(200, {"ok": False, "message": "اسکریپت ریست PIA پیدا نشد"})
                    return
                rc, out = run_cmd(["powershell.exe", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", LEGACY_RESET, "-NoPause", "-NoLaunch"], timeout=60)
                self._send(200, {"ok": rc == 0, "message": "تنظیمات PIA ریست شد" if rc == 0 else "خطا در ریست PIA", "out": out[-600:]})
                return
            if path == "/api/quit":
                self._send(200, {"ok": True})
                threading.Timer(0.4, lambda: os._exit(0)).start()
                return
        except Exception as e:
            self._send(200, {"ok": False, "message": repr(e)})
            return
        self._send(404, {"error": "not found"})


def idle_watchdog():
    while True:
        time.sleep(60)
        if time.time() - LAST_REQ > IDLE_EXIT_SEC:
            os._exit(0)


def main():
    if not is_admin():
        rc = 0
        try:
            rc = ctypes.windll.shell32.ShellExecuteW(None, "runas", sys.executable, '"%s"' % os.path.abspath(__file__), None, 1)
        except Exception:
            rc = 0
        if not rc or int(rc) <= 32:
            msgbox("Administrator permission is required to run the panel (accept the UAC prompt).")
        return
    port = 8765
    httpd = None
    for p in range(8765, 8790):
        try:
            httpd = ThreadingHTTPServer(("127.0.0.1", p), Handler)
            port = p
            break
        except OSError:
            continue
    if httpd is None:
        msgbox("No free port found (8765-8789) for the local panel.")
        return
    threading.Thread(target=idle_watchdog, daemon=True).start()
    url = "http://127.0.0.1:%d/" % port
    try:
        subprocess.Popen([r"C:\Windows\explorer.exe", url], creationflags=NO_WINDOW)
    except Exception:
        try:
            import webbrowser
            webbrowser.open(url)
        except Exception:
            pass
    httpd.serve_forever()


if __name__ == "__main__":
    main()

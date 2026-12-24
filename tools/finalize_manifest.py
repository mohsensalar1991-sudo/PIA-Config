# -*- coding: utf-8 -*-
"""Re-apply the TESTED map (from awg_build_all.py) to AWG\\manifest.json, manifest.csv and build-progress.json."""
import csv, json, os, time

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
OUT = os.path.join(ROOT, "AWG")
import importlib.util
spec = importlib.util.spec_from_file_location("awg_build_all", os.path.join(HERE, "awg_build_all.py"))
mod = importlib.util.module_from_spec(spec)
spec.loader.exec_module(mod)
TESTED = mod.TESTED


def apply(regions):
    for r in regions:
        rid = r["id"]
        for s in r.get("servers", []):
            t = TESTED.get((rid, s.get("ip")))
            s["tested"] = t[0] if t else None
            s["test_note"] = t[1] if t else None
        ok_servers = [x for x in r["servers"] if x.get("api_ok")]
        tested_ok = [x for x in r["servers"] if x.get("tested") == "ok"]
        if tested_ok:
            r["primary"] = tested_ok[0]["ip"]
        elif ok_servers:
            r["primary"] = ok_servers[0]["ip"]
        else:
            r["primary"] = None
        r["region_tested"] = "ok" if tested_ok else (
            "failed" if any(x.get("tested") == "failed" for x in r["servers"]) else None)
    return regions


def _write_json(path, obj):
    tmp = path + ".tmp"
    with open(tmp, "w", encoding="utf-8") as f:
        json.dump(obj, f, ensure_ascii=False, indent=1)
    os.replace(tmp, path)


def main():
    prog_path = os.path.join(OUT, "build-progress.json")
    man_path = os.path.join(OUT, "manifest.json")
    if not os.path.exists(prog_path) or not os.path.exists(man_path):
        print("ERROR: run tools\\awg_build_all.py first (manifest.json / build-progress.json missing)")
        return 1
    progress = json.load(open(prog_path, "r", encoding="utf-8"))
    apply(list(progress.values()))
    _write_json(prog_path, progress)
    man = json.load(open(man_path, "r", encoding="utf-8"))
    regions = apply(man["regions"])
    man["counts"] = {
        "regions": len(regions),
        "regions_with_config": sum(1 for x in regions if x.get("primary")),
        "server_configs": sum(1 for x in regions for s in x["servers"] if s.get("api_ok")),
        "tested_ok_servers": sum(1 for x in regions for s in x["servers"] if s.get("tested") == "ok"),
        "tested_failed_servers": sum(1 for x in regions for s in x["servers"] if s.get("tested") == "failed"),
    }
    man["generated"] = time.strftime("%Y-%m-%d %H:%M:%S")
    _write_json(man_path, man)
    with open(os.path.join(OUT, "manifest.csv"), "w", encoding="utf-8-sig", newline="") as f:
        w = csv.writer(f)
        w.writerow(["region_id", "region_name", "country", "server_ip", "port", "api_status", "peer_ip",
                    "conf", "tested", "test_note"])
        for x in regions:
            for s in x["servers"]:
                w.writerow([x["id"], x["name"], x["country"], s["ip"], s["port"],
                            "ok" if s["api_ok"] else ("error: " + str(s.get("error"))[:80]),
                            s.get("peer_ip") or "", s.get("conf") or "",
                            s.get("tested") or "", s.get("test_note") or ""])
    print("finalized:", json.dumps(man["counts"]))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())

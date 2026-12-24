# -*- coding: utf-8 -*-
"""Read the ringlogger binary written by tunnel.dll and write sanitized lines."""
import argparse
import re
import struct


def sanitize(line):
    s = re.sub(r"[A-Za-z0-9+/]{43}=", "<key>", line)
    s = re.sub(r"\b[0-9a-fA-F]{128}\b", "<token>", s)
    s = re.sub(r"\b[0-9a-fA-F]{64}\b", "<hex>", s)
    return s[:400]


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--path", required=True)
    ap.add_argument("--out", required=True)
    ap.add_argument("--max-lines", type=int, default=80)
    args = ap.parse_args()

    lines = []
    try:
        with open(args.path, "rb") as f:
            data = f.read()
        if len(data) < 8:
            raise ValueError("log file too small")
        magic, _next_index = struct.unpack_from("<II", data, 0)
        line_size = 8 + 512
        max_lines = min((len(data) - 8) // line_size, 2048)
        entries = []
        for i in range(max_lines):
            off = 8 + i * line_size
            if off + line_size > len(data):
                break
            ts, = struct.unpack_from("<q", data, off)
            if ts == 0:
                continue
            raw = data[off + 8:off + 8 + 512]
            nul = raw.find(b"\x00")
            if nul < 0:
                nul = len(raw)
            text = raw[:nul].decode("utf-8", "replace")
            entries.append((ts, text))
        entries.sort(key=lambda x: x[0])
        lines.append("ringlogger entries: %d (magic=0x%x)" % (len(entries), magic))
        for _ts, text in entries[-args.max_lines:]:
            lines.append(sanitize(text))
    except Exception as e:  # noqa: BLE001 - always write a readable result file
        lines = ["read_tunnel_log error: %r" % (e,)]
    with open(args.out, "w", encoding="utf-8") as f:
        f.write("\n".join(lines))
    print("tunnel log lines: %d" % len(lines))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())

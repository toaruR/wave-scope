"""Extract lossless words and tentative signed 10-bit fields, not calibrated IQ."""
import base64
import csv
from pathlib import Path
import struct
import sys


def signed(v):
    return ((v & 1023) ^ 512) - 512


def decode(path):
    rows = []
    taps = iter((17, 21, 25, 29))
    lines = iter(path.read_text().splitlines())
    for line in lines:
        if not line.startswith("header "):
            continue
        h = [int(s, 0) for s in line.split()[1:]]
        tap = next(taps)
        if h[:7] != [0x31425149, 96, 0, 0xafff, 0, tap, 0xafff] or not 0 <= h[7] < 2048:
            raise ValueError(line)
        prefix, data = next(lines).split()
        if prefix != "burst":
            raise ValueError(prefix)
        words = struct.unpack("<96I", base64.b64decode(data, validate=True))
        print(path.stem, hex(tap), "distinct", len(set(words)), "repeated low field",
              sum((x & 1023) == (x >> 20 & 1023) for x in words))
        for i, x in enumerate(words):
            rows.append((hex(tap), i, f"0x{x:08x}", signed(x), signed(x >> 10),
                         signed(x >> 20), x >> 30))
    if len(rows) != 384:
        raise ValueError("expected four complete windows")
    with path.with_suffix(".csv").open("w", newline="") as f:
        writer = csv.writer(f)
        writer.writerow(("tap", "index", "raw32", "s10_0", "s10_10", "s10_20", "flags30"))
        writer.writerows(rows)


if __name__ == "__main__":
    for name in sys.argv[1:]:
        decode(Path(name))

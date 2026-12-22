"""Validate fixed-offset 7.45.189 snapshots across interrupted runs."""
from pathlib import Path
import sys, base64, struct, csv

groups = {k: [] for k in (0,16,32,112,128,144)}
for path in sys.argv[1:]:
    for line in Path(path).read_text(encoding="utf-8-sig").splitlines():
        if not line.startswith("snapshot "):
            continue
        frame = struct.unpack("<24H",base64.b64decode(line.split()[1],validate=True))
        if frame[:7] != (0x5253,1,7,16,0x30b,20,16) or 0xa55a in frame[8:]:
            sys.exit("Invalid snapshot")
        groups[frame[7]].append(frame[8:])
for k, rows in groups.items():
    print(hex(k), len(rows), len(set(rows)), file=sys.stderr)
    if len(rows)<3 or len(set(rows))!=1:
        sys.exit("Insufficient or inconsistent snapshots")
out=csv.writer(sys.stdout,lineterminator="\n")
out.writerow(["slot","RX2TX_hex","delay","TX2RX_hex","delay","RESET2RX_hex","delay"])
for i in range(16):
    row=[i]
    for k in (0,16,32):
        row.extend([f"{groups[k][0][i]:04x}",groups[k+112][0][i]])
    out.writerow(row)

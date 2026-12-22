"""Check three independent GET 631 frames before interpreting any words."""
import base64
import struct
import sys
from pathlib import Path

frames = []
for line in Path(sys.argv[1]).read_text(encoding="utf-8-sig").splitlines():
    if line.startswith("snapshot "):
        data = base64.b64decode(line.split()[1], validate=True)
        frame = struct.unpack("<24H", data)
        if frame[:8] != (0x5253, 1, 7, 16, 0x30b, 20, 16, 0):
            sys.exit("Unexpected header")
        frames.append(frame[8:])
if len(frames) != 3 or len(set(frames)) != 1:
    sys.exit("Need three matching snapshots")
if 0xa55a in frames[0] or len(set(frames[0])) < 2:
    sys.exit("Incomplete or constant data")
print("Table 7 candidate, offsets 0..15, three identical reads")
print(" ".join(f"{word:04x}" for word in frames[0]))

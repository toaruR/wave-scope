"""Offline LPF and RC calibration evidence for BCM43455c0 7.45.189."""
from collections import Counter
from pathlib import Path
import hashlib
import re
import struct
import sys

fw = Path(sys.argv[1]).read_bytes()
if hashlib.sha256(fw).hexdigest() != "5462f1ec236b7014005d9d0927101e79cff545b9c979d353b536a94ad47a7bd1":
    sys.exit("Unexpected firmware")
base = 0x198000


def read(addr, fmt):
    return struct.unpack_from("<" + fmt, fw, addr - base)


def ptr(addr):
    return read(addr, "I")[0]


for p in (0x1d0524, 0x1d0520, 0x1d1dbc):
    print(hex(p), fw[ptr(p)-base:].split(b"\0",1)[0].decode().strip())
print("BQ gain keys", read(ptr(0x1d052c), "15b"))
print("scale constants", read(0x1d1fc4, "II"))
params = ptr(0x1d1fc0)
for i in range(3):
    print("phase", i, "parameters", *(read(params+d+i,"B")[0] for d in (993,996,999)),
          read(params+1002+2*i,"H")[0])

blocks = [(0x1d1dfc,0x1d1fbe),(0x1d03a0,0x1d0506)]
calls = {start:Counter() for start,_ in blocks}
with open(sys.argv[2],errors="replace") as listing:
    for line in listing:
        parts = line.strip().split("\t")
        if not re.fullmatch("1d[0-9a-f]{4}:",parts[0]):
            continue
        pc = int(parts[0][:-1],16)
        for start,end in blocks:
            if start <= pc < end:
                raw = b"".join(int(h,16).to_bytes(2,"little") for h in parts[1].split())
                if fw[pc-base:pc-base+len(raw)] != raw:
                    sys.exit("Disassembly mismatch")
                if parts[2] in ("bl","blx","b.w") and not start <= int(parts[3],16) < end:
                    calls[start][parts[3]] += 1
for start, targets in calls.items():
    if not targets:
        sys.exit("Missing listing")
    print(hex(start), dict(targets))

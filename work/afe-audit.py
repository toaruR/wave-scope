"""Offline reconstruction only. Read a pinned RAM image and its Thumb listing."""
import hashlib
import re
import sys
from pathlib import Path

fw = Path(sys.argv[1]).read_bytes()
if hashlib.sha256(fw).hexdigest() != "5462f1ec236b7014005d9d0927101e79cff545b9c979d353b536a94ad47a7bd1":
    sys.exit("Wrong firmware")
regs, buf, entries = {}, {}, {}
with open(sys.argv[2], errors="replace") as listing:
    for line in listing:
        parts = line.strip().split("\t")
        if not re.fullmatch("1d[0-9a-f]{4}:", parts[0]):
            continue
        pc = int(parts[0][:-1], 16)
        if pc != 0x1d7596 and not 0x1d759e <= pc <= 0x1d765c:
            continue
        raw = b"".join(int(h, 16).to_bytes(2, "little") for h in parts[1].split())
        if fw[pc-0x198000:pc-0x198000+len(raw)] != raw:
            sys.exit("Listing mismatch")
        op, args = parts[2].split(".")[0], parts[3].strip()
        if op in ("mov", "movs"):
            dst, src = args.split(", ")
            regs[dst] = int(src[1:]) if src.startswith("#") else regs.get(src)
        elif op == "strh":
            off = int(re.search(r"#(\d+)", args)[1])
            buf[off] = regs[args.split(",")[0]]
        elif op == "bl":
            if args != "0x1d2c20" or (regs["r1"],regs["r2"],regs["r6"]) != (20,1,48):
                sys.exit("Unexpected table call")
            entries[regs["r3"]] = tuple(buf[i] for i in (364,366,368))
            for k in ("r0","r1","r2","r3"):
                regs.pop(k,None)
        elif op not in ("str","add"):
            sys.exit("Unknown instruction " + line)
if sorted(entries) != list(range(6)):
    sys.exit("Incomplete listing")
for i, words in sorted(entries.items()):
    print(i, *(f"{w:04x}" for w in words))
print("4 XOR 5", *(f"{a^b:04x}" for a,b in zip(entries[4],entries[5])))


# Matrix columns use the storage order, not an assumed hardware pin order.
from collections import defaultdict
import struct

groups = defaultdict(list)
for bit in range(48):
    pattern = "".join(str((entries[i][bit//16] >> (bit%16)) & 1) for i in range(6))
    groups[pattern].append(bit)
for pattern, bits in groups.items():
    print("index 0..5", pattern, "bits", ",".join(map(str,bits)))
if sum(len(bits) for bits in groups.values()) != 48:
    sys.exit("Incomplete signal matrix")

# Follow the Thumb literal loads in the two invalid-argument branches.
for pc, keyword in [(0x1cfcde,b"swap"),(0x1cfd0e,b"types"),(0x1cfd1a,b"ACPHY_TEMPSENSE_VBE/ACPHY_TEMPSENSE_VBG")]:
    ins, = struct.unpack_from("<H",fw,pc-0x198000)
    if ins & 0xf800 != 0x4800:
        sys.exit("Not a literal load")
    literal = ((pc+4)&~3) + 4*(ins&255)
    ptr, = struct.unpack_from("<I",fw,literal-0x198000)
    msg = fw[ptr-0x198000:].split(b"\0",1)[0]
    if keyword not in msg:
        sys.exit("Unexpected ADC selector diagnostic")
    print(hex(pc),hex(ptr),msg.decode().strip())

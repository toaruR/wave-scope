"""Offline BCM43455c0 7.45.189 DAC branch checks. No radio I/O."""
import hashlib
from pathlib import Path
import struct
import sys

fw = Path(sys.argv[1]).read_bytes()
if hashlib.sha256(fw).hexdigest() != "5462f1ec236b7014005d9d0927101e79cff545b9c979d353b536a94ad47a7bd1":
    sys.exit("Wrong firmware")
base = 0x198000


def read(fmt, addr):
    return struct.unpack_from("<" + fmt, fw, addr - base)


# Thumb instructions verified against fw.lst. Include both stack frames.
for pc, expected in {
    0x1d83b6: (0xf89d, 0x6030), 0x1d8416: (0x9601, 0xf7ff, 0xfed2),
    0x1d81c8: (0xf89d, 0x9024), 0x1d81e2: (0xf1b9, 0x0f01),
    0x1d81e8: (0xf240, 0x4171, 0xd11b), 0x1d8202: (0xf240, 0x4171),
    0x1d821e: (0x2100, 0xf7fe, 0xfc0c, 0xe07c),
    0x1d6ab8: (0xf240, 0x4102), 0x1d6acc: (0xf240, 0x4103),
}.items():
    if read("H" * len(expected), pc) != expected:
        sys.exit(f"Unexpected code at {pc:x}")

ptr, = read("I", 0x1d6b08)
name = fw[ptr-base:].split(b"\0", 1)[0].decode()
if name != "wlc_phy_force_rfseq_acphy":
    sys.exit("Unexpected diagnostic")
table = 0x1d6a4c
for arg, branch in enumerate(read("6B", table)):
    dest = table + 2 * branch
    op, = read("H", dest)
    if op >> 8 != 0x25:
        sys.exit("Expected MOVS r5")
    print(name, arg, hex(dest), hex(op & 255))

"""BCM43455c0 7.45.189 offline call and table checks. No device access."""
import hashlib
from pathlib import Path
import struct
import sys

fw = Path(sys.argv[1]).read_bytes()
if hashlib.sha256(fw).hexdigest() != "5462f1ec236b7014005d9d0927101e79cff545b9c979d353b536a94ad47a7bd1":
    sys.exit("Unsupported build")


def read(pc, fmt):
    return struct.unpack_from("<" + fmt, fw, pc - 0x198000)


def branch(pc):
    hi, lo = read(pc, "HH")
    if hi & 0xf800 != 0xf000 or lo & 0xd000 != 0xd000:
        raise ValueError(hex(pc))
    s = (hi >> 10) & 1
    i1 = 1 ^ s ^ ((lo >> 13) & 1)
    i2 = 1 ^ s ^ ((lo >> 11) & 1)
    return pc + 4 - (s << 24) + (i1 << 23) + (i2 << 22) + ((hi & 1023) << 12) + ((lo & 2047) << 1)


for name, sites in {
    "RX candidate": [0x1d8c1a,0x1d8c4c,0x1d8ca4,0x1d8cd0,0x1d8cde,
                     0x1d8cf2,0x1d8cf8,0x1d8cfe,0x1d8d48],
    "TX candidate": [0x1dd352,0x1db632,0x1db776,0x1db85e,0x1db86a,0x1db886],
    "shared": [0x1d83c6,0x1d8418,0x1d8218,0x1d8220,0x1d82e4]
}.items():
    print(name, "call sites, including conditional branches")
    for pc in sites:
        print(f"{pc:x} -> {branch(pc):x}")

for literal, count in [(0x1d16f0,9),(0x1d16f4,51),(0x1d16f8,9)]:
    ptr, = read(literal,"I")
    words = read(ptr, f"{count}H")
    print(f"TX table {ptr:x}")
    for addr, mask, value in zip(words[::3],words[1::3],words[2::3]):
        if addr >> 13 != 4:
            sys.exit("Unexpected table opcode")
        print(f"Radio {addr & 8191:03x} mask {mask:04x} masked value {mask & value:04x}")

# Cross-check TX gain paths independently of the analog routing hypothesis.
for pc, target in [(0x1d4b26,0x1d49d6),(0x1d8a9a,0x1d49d6),
                   (0x1d4a00,0x1d499a),(0x1d49ac,0x1d4210),
                   (0x1d4a12,0x1d2c20),(0x1d4a28,0x1d2c20),
                   (0x1d4a3e,0x1d2c20),(0x1d4a48,0x1d33d8)]:
    if branch(pc) != target:
        sys.exit(f"Unexpected call at {pc:x}")
    print(f"gain candidate {pc:x} -> {target:x}")

def thumb_layout(x):
    a,b,c = struct.unpack("<HHH",x)
    return ((a>>8 | b<<8)&65535,(b>>8 | c<<8)&65535,c>>8,a&255)

def comparison_layout(x):
    return (int.from_bytes(x[1:3],"little"),int.from_bytes(x[3:5],"little"),x[5],x[0])

for bit in range(48):
    data = (1<<bit).to_bytes(6,"little")
    if thumb_layout(data) != comparison_layout(data):
        sys.exit(f"Layout mismatch at bit {bit}")
print("48 single-bit inputs agree for the two transcribed layouts")

"""Offline check of selected Thumb references in BCM43455c0 7.45.189."""
import hashlib
from pathlib import Path
import struct
import sys

data = Path(sys.argv[1]).read_bytes()
base = 0x198000
digest = hashlib.sha256(data).hexdigest()
if digest != "5462f1ec236b7014005d9d0927101e79cff545b9c979d353b536a94ad47a7bd1":
    sys.exit("Unexpected firmware SHA256 " + digest)
print("SHA256", digest)

for pc in (0x1D9754, 0x1D2E1E, 0x1DA4D2, 0x1D3A76):
    op, = struct.unpack_from("<H", data, pc - base)
    if op & 0xF800 != 0x4800:
        sys.exit(f"Expected LDR literal at {pc:x}")
    literal = ((pc + 4) & ~3) + 4 * (op & 255)
    ptr, = struct.unpack_from("<I", data, literal - base)
    label = data[ptr - base:].split(b"\0", 1)[0].decode("ascii")
    print(f"{pc:x} LDR [{literal:x}] -> {ptr:x} {label}")

# Selected instruction boundaries from the Thumb disassembly, not a call graph.
for pc in (0x1DA60A, 0x1DA658, 0x1DA662, 0x1DA690, 0x1DA6BE,
           0x1DA6C6, 0x1DA72E, 0x1D834A, 0x1D7332, 0x1D3A60, 0x1DEA44):
    hi, lo = struct.unpack_from("<HH", data, pc - base)
    if hi & 0xF800 != 0xF000 or lo & 0xD000 != 0xD000:
        sys.exit(f"Expected BL at {pc:x}")
    sign = (hi >> 10) & 1
    i1 = 1 ^ sign ^ ((lo >> 13) & 1)
    i2 = 1 ^ sign ^ ((lo >> 11) & 1)
    delta = (i1 << 23) | (i2 << 22) | ((hi & 1023) << 12) | ((lo & 2047) << 1)
    print(f"{pc:x} BL {pc + 4 + delta - (sign << 24):x}")

# PAPD setup passes 126 halfwords to 1e2dfc at 1d1366.
# Opcode 0 selects the PHY helper, not the radio helper.
words = struct.unpack_from("<126H", data, 0x1fe004 - base)
fields = {}
for i in range(0, len(words), 3):
    reg, mask, value = words[i:i+3]
    if reg >> 13:
        sys.exit("Unexpected table opcode")
    old_mask, old_value = fields.get(reg, (0, 0))
    fields[reg] = old_mask | mask, (old_value & ~mask) | (value & mask)
for reg, (mask, value) in fields.items():
    print(f"PHY {reg:04x} mask {mask:04x} value {value:04x}")

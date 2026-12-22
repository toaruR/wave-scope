"""Candidate PHY tables from nearby literal loads in BCM43455c0 7.45.189."""
import hashlib
import re
import struct
import sys
from pathlib import Path

fw = Path(sys.argv[1]).read_bytes()
if hashlib.sha256(fw).hexdigest() != "5462f1ec236b7014005d9d0927101e79cff545b9c979d353b536a94ad47a7bd1":
    sys.exit("Wrong firmware")
base = 0x198000
targets = (0x721, 0x729, 0x724, 0x736)


def decode(ptr, count):
    if not (0 < count <= 1024 and base <= ptr <= base + len(fw) - count * 2):
        return []
    words = struct.unpack_from(f"<{count}H", fw, ptr - base)
    events = []
    i = 0
    while i < count:
        kind, addr = divmod(words[i], 8192)
        size = 3 if kind in (0, 4) else 2
        if i + size > count:
            return []
        if kind < 4 and addr in targets:
            arg = words[i+1]
            mask, value = [(arg, words[i+2] if size == 3 else 0),
                           (65535 ^ arg, 0), (65535, arg), (arg, arg)][kind]
            events.append((addr, mask, value & mask))
        i += size
    return events


history = []
with open(sys.argv[2], errors="replace") as listing:
    for line in listing:
        if re.search(r"\b(?:bl|b\.w)\s+0x1e2dfc\b", line):
            window = "".join(history[-8:])
            loads = re.findall(r"ldr(?:\.w)?\s+r1, \[pc, .*?\(0x(\w+)\)", window)
            sizes = re.findall(r"mov(?:s|w|\.w)?\s+r2, #(\d+)", window)
            if loads and sizes:
                ptr, = struct.unpack_from("<I", fw, int(loads[-1], 16) - base)
                count = int(sizes[-1])
                events = decode(ptr, count)
                if events:
                    print(line.split(":")[0].strip(), f"{ptr:x}", count,
                          " ".join(f"{a:x}:{m:x}/{v:x}" for a, m, v in events))
            history.clear()
        history.append(line)

# The nonzero branch at 1cf5d6 has its own pointer and size.
alternate, = struct.unpack_from("<I", fw, 0x1cf5f4 - base)
assert decode(alternate, 18)[-2:] == [(0x721, 256, 256), (0x729, 256, 0)]
assert not decode(0x1fd7e0, 6)
papd = decode(0x1fe004, 126)
assert len(papd) == 42
assert papd[-2:] == [(0x721, 4, 4), (0x729, 2, 2)]
for addr in targets:
    bits = {}
    for reg, mask, val in papd:
        if addr == reg:
            for bit in range(16):
                if mask & (1 << bit):
                    bits.setdefault(bit, []).append(str((val >> bit) & 1))
    print(f"{addr:x}", " ".join(f"b{k}={''.join(v)}" for k, v in sorted(bits.items())))
print(f"1cf5e2 nonzero {alternate:x} 721:100/100 729:100/0")

# Paired paths through 1cf4ec and 1d1064. Decode the two alternative
# radio tables and the two shared ones. No device access.
for literal, count in [(0x1d115c, 18), (0x1d1160, 18),
                       (0x1d1164, 24), (0x1d1168, 24)]:
    ptr, = struct.unpack_from("<I", fw, literal - base)
    words = struct.unpack_from(f"<{count}H", fw, ptr - base)
    if any(w >> 13 != 4 for w in words[::3]):
        sys.exit(f"Unexpected radio table format at {ptr:x}: {words}")
    print(f"{literal:x} -> {ptr:x}", " ".join(
        f"{reg & 8191:x}:{mask:x}/{mask & val:x}"
        for reg, mask, val in zip(words[::3], words[1::3], words[2::3])))

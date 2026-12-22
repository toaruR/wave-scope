"""Read-only analysis of selected 7.45.189 Thumb basic blocks in fw.lst."""
import re
import sys

ops = {}
with open(sys.argv[1], encoding="ascii", errors="replace") as listing:
    for line in listing:
        match = re.match(r"\s*(1d[01][0-9a-f]{3}):\s+(?:[0-9a-f]{4}\s+){1,2}([a-z.]+)\s+([^;\n]+)", line)
        if match:
            pc, op, args = match.groups()
            ops[int(pc, 16)] = op.split(".")[0], args.strip().split(", ")

# The caller at 1da65c supplies 3,3. Both conditional rewrites give
# the same masked values, so follow the zero-flag path at [r4+1049].
def extract(blocks):
    regs = {"r5": 0, "r6": 3, "r7": 3}
    result = {}
    for start, end in blocks:
        for pc in sorted(k for k in ops if start <= k <= end):
            op, args = ops[pc]
            dst = args[0]
            if op in ("mov", "movs", "movw"):
                src = args[1]
                regs[dst] = int(src[1:]) if src.startswith("#") else regs.get(src)
            elif op == "lsls":
                regs[dst] = regs[args[1]] << int(args[2][1:])
            elif op == "ands":
                regs[dst] &= regs[args[1]]
            elif op == "bl":
                if dst == "0x1e2d62":
                    addr, mask, val = (regs[x] for x in ("r1", "r2", "r3"))
                    m, v = result.get(addr, (0, 0))
                    result[addr] = m | mask, (v & ~mask) | (val & mask)
                for key in ("r1", "r2", "r3"):
                    regs.pop(key, None)
            elif op not in ("b", "strh"):
                raise ValueError(hex(pc))
    return result

for band, first, last in [
    ("2G", (0x1d1184, 0x1d1226), (0x1d0710, 0x1d0782)),
    ("5G", (0x1d1246, 0x1d12f2), (0x1d0784, 0x1d07ee)),
]:
    setup = extract([first] + ([(0x1d1314, 0x1d132a)] if band == "5G" else [])
                    + [(0x1d136a, 0x1d13be)])
    cleanup = extract([last, (0x1d07f0, 0x1d081a)])
    def pair(d, a):
        return "%04x/%04x" % d[a] if a in d else "-"
    for a in sorted(set(setup) | set(cleanup)):
        print(band, "%02x" % a, pair(setup, a), pair(cleanup, a))
    if len(setup) != (11 if band == "2G" else 12) or setup.get(0x81) != (2, 2) or cleanup.get(0x81) != (2, 0):
        sys.exit("Incomplete or incompatible listing")

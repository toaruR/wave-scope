"""Compare offline RFSEQ arrays. Run after dac-audit.py using the same firmware."""
import hashlib
from pathlib import Path
import subprocess
import sys

fw, obj = (Path(path).read_bytes() for path in sys.argv[1:3])
for blob, digest in [(fw, "5462f1ec236b7014005d9d0927101e79cff545b9c979d353b536a94ad47a7bd1"),
                     (obj, "efe45d5c2c704f982cfa059e6746c8b00dcd1b3777f676e62a64eecfe18cd656")]:
    if hashlib.sha256(blob).hexdigest() != digest:
        sys.exit("Unsupported build")

# Section offsets from readelf -SW on the pinned object.
checked = 0
for line in subprocess.check_output(["nm", "-S", sys.argv[2]], text=True).splitlines():
    fields = line.split()
    if len(fields) != 4:
        continue
    addr, size, section, name = fields
    if not (section.lower() in ("r", "d") and name.startswith("rfseq_")
            and "cmd" in name and ("rx2tx" in name or "tx2rx" in name)
            and int(size, 16) >= 16):
        continue
    start = (0x39ee68 if section.lower() == "r" else 0x7b15e0) + int(addr, 16)
    data = obj[start:start+int(size, 16)]
    checked += 1
    for length in range(len(data), 15, -2):
        pos = fw.find(data[:length])
        if pos >= 0:
            print(name, length, "/", len(data), hex(pos + 0x198000), fw.count(data[:length]))
            break
print("arrays checked", checked)
if len(sys.argv) == 4:
    import difflib
    import base64
    line = next(x for x in Path(sys.argv[3]).read_text().splitlines() if x.startswith("snapshot "))
    actual = base64.b64decode(line.split()[1])[16:]
    candidates = []
    for row in subprocess.check_output(["nm", "-S", sys.argv[2]], text=True).splitlines():
        f = row.split()
        if len(f) != 4 or f[2].lower() not in ("r", "d") or "cmd" not in f[3] or int(f[1],16)!=32:
            continue
        start = (0x39ee68 if f[2].lower()=="r" else 0x7b15e0) + int(f[0],16)
        def words(b):
            return [int.from_bytes(b[i:i+2],"little") for i in range(0,len(b),2)]
        ref = words(obj[start:start+32])
        score = sum(m.size for m in difflib.SequenceMatcher(None,words(actual),ref).get_matching_blocks())
        candidates.append((score,f[3]," ".join(f"{n:02x}" for n in ref)))
    for item in sorted(candidates, reverse=True)[:6]:
        print(*item)

    for width, pattern in [(16,actual),(8,actual[::2])]:
        for n in range(16,5,-1):
            hits = [(i,fw.find(pattern[i*width//8:(i+n)*width//8])) for i in range(17-n)]
            hits = [(i,hex(p+0x198000)) for i,p in hits if p>=0]
            if hits:
                print("longest firmware match",width,n,hits)
                break
        else:
            print("no match >=6",width)

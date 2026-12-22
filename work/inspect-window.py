"""Check page sequence, restore checks and inferred PHY lanes. No gap filling."""
from pathlib import Path
import base64
import csv
import sys
import numpy as np
from iq_spectrum import PATTERN


def read_windows(path):
    pending = None
    for line in path.read_text().splitlines():
        fields=line.split()
        if not fields:
            continue
        if fields[0]=="header":
            if pending is not None:
                raise ValueError("unfinished window")
            h=list(map(int,fields[1:]))
            if len(h)!=12 or h[0]!=0x31575149:
                raise ValueError("bad header")
            if h[2] in (1,2):
                continue  # explicit allocation failure in earlier builds
            if h[2] or h[6]!=0xafff or h[8:11]!=[h[3],0,0]:
                raise ValueError("capture/restore failed")
            pending=h
            data=bytearray()
        elif fields[0]=="sample":
            if pending is None or int(fields[1])!=pending[1] or int(fields[2])*4!=len(data):
                raise ValueError("missing, repeated or reordered page")
            page=base64.b64decode(fields[3],validate=True)
            if len(page)!=768:
                raise ValueError("short page")
            data.extend(page)
        elif fields[0]=="read_us":
            if pending is None or int(fields[1])!=pending[1] or len(data)!=4*pending[3]:
                raise ValueError("wrong window length")
            yield pending,np.frombuffer(data,"<u4"),int(fields[2])
            pending=None
    if pending is not None:
        raise ValueError("truncated window")


def analyze(path):
    previous=None
    rows=[]
    for h,x,read in read_windows(path):
        dt=(h[5]-h[4])%2**32
        gap="" if previous is None else (h[4]-previous)%2**32
        previous=h[5]
        stride=round(len(x)/(dt*40))
        if stride not in (1,2,3):
            raise ValueError("unknown timing mode")
        lanes=[x[i::stride] for i in range(stride)]
        def errors(y):
            return min(np.count_nonzero((y>>30)!=np.resize(np.roll(PATTERN,i),len(y))) for i in range(8))
        if stride==3:
            index=max(range(stride),key=lambda i:len(set(lanes[i])))
        else:
            index=min(range(stride),key=lambda i:(errors(lanes[i]),-len(set(lanes[i]))))
        y=lanes[index]
        mismatches=np.count_nonzero((y&1023)!=(y>>20&1023))
        tags=errors(y) if np.any(y>>30) else None
        def field(k):
            return (((y>>k)&1023).astype(float)+512)%1024-512
        z=field(0)+1j*field(10)*(-1 if tags is None else 1)
        if not mismatches and tags==0 and len(z)>=2667:
            z.astype("<c8").tofile(path.with_suffix(f".{h[1]}.cf32"))
        rows.append([h[1],len(x),dt,stride,index,len(y),len(y)/40,mismatches,tags,read,gap])
    if not rows:
        raise ValueError("no data")
    with path.with_suffix(".csv").open("w",newline="") as f:
        out=csv.writer(f)
        out.writerow("seq words tsf_us stride lane samples estimated_us field_errors tag_errors read_us gap_us".split())
        out.writerows(rows)
    print(path.stem,*rows[-4:],sep="\n")


if __name__=="__main__":
    for f in sys.argv[1:]:
        analyze(Path(f))

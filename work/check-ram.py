"""Offline check of chip readback hashes and synthetic PSS over Wi-Fi IQ."""
import hashlib
from pathlib import Path
import runpy
import sys
import numpy as np

vector = runpy.run_path(str(Path(__file__).with_name("iq-ram-test.py")))["vector"]
log = Path(sys.argv[1])
refs = {}
for line in log.read_text().splitlines():
    if not line.startswith("memory "):
        continue
    _,kind,i,size,diff,restore,ctrl,digest = line.split()
    raw = vector(kind,int(i))
    if [diff,restore,ctrl]!=["0"]*3 or len(raw)!=int(size) or hashlib.sha256(raw).hexdigest()!=digest:
        raise ValueError("Pi readback failed")
    q,r = np.frombuffer(raw,"<i2").reshape(-1,2)[:2667].T
    y=r+1j*q
    refs[kind+i]=y/y.std()
if len(refs)!=6:
    raise ValueError("missing reference")
bank=np.array(list(refs.values()))
bank-=bank.mean(axis=1,keepdims=True)
bank/=np.linalg.norm(bank,axis=1,keepdims=True)
length=bank.shape[1]


def detect(x):
    n=1<<(len(x)+length-2).bit_length()
    corr=np.fft.ifft(np.fft.fft(x,n)*np.fft.fft(bank[:,::-1].conj(),n))[:,length-1:len(x)]
    p=np.r_[0.,np.cumsum(abs(x)**2)]
    scores=abs(corr)**2/np.maximum(p[length:]-p[:-length],1e-12)
    row,pos=np.unravel_index(scores.argmax(),scores.shape)
    return list(refs)[row],pos,float(scores[row,pos])


for path in sys.argv[2:]:
    x=np.fromfile(path,"<c8").astype(complex)
    if len(x)<length or x.std()==0:
        raise ValueError("bad input")
    x=(x-x.mean())/x.std()
    bg=detect(x)[2]
    scores=[]
    for j,(name,ref) in enumerate(refs.items()):
        start=(len(x)-length)*j//5
        z=x.copy()
        z[start:start+length]+=2j*ref
        hit,pos,score=detect(z)
        if hit!=name or abs(pos-start)>10 or score<=max(.25,bg):
            raise ValueError((path,name,hit,start,pos,score))
        scores.append(score)
    print(path,"6/6","background",round(bg,4),"min",round(min(scores),4))

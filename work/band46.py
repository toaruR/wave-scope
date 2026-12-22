"""Passive Band 46 PSS screening. Scores are candidates, not cell IDs."""
from pathlib import Path
import csv
import runpy
import sys
import numpy as np

read_windows = runpy.run_path(str(Path(__file__).with_name("inspect-window.py")))["read_windows"]
from iq_spectrum import PATTERN

FS = 40_000_000
STEP = 20
L = 133
ROOTS = (25,29,34)
# 20 MHz LAA raster +/- 200 kHz plus 50 kHz oscillator margin.
OFFSETS = np.arange(-250000,250001,5000)
THRESHOLD = .45
# 2 MHz complex after filtering; 133 samples span about 66.5 us.
t = np.arange(L)*STEP/FS
k = np.delete(np.arange(63),31)
tones = np.exp(2j*np.pi*np.outer(k-31,15000*t))
base = np.array([np.exp(-1j*np.pi*u*k*(k+1)/63)@tones for u in ROOTS])
refs = (base[:,None,:]*np.exp(2j*np.pi*OFFSETS[:,None]*t)).reshape(-1,L)
refs -= refs.mean(axis=1,keepdims=True)
refs /= np.linalg.norm(refs,axis=1,keepdims=True)
m = np.arange(-160,161)
fir = np.sinc(2*800000*m/FS)*np.kaiser(len(m),8)
fir /= fir.sum()


def detect(x):
    z = np.convolve(x, fir, mode="valid")[::STEP]
    if len(z)<L or not np.isfinite(z).all() or z.std()==0:
        raise ValueError("invalid waveform")
    z -= z.mean()
    n = 1 << (len(z)+L-2).bit_length()
    w = np.fft.fft(refs[:,::-1].conj(),n)
    def rolling(v):
        s = np.r_[0.,np.cumsum(v)]
        return s[L:]-s[:-L]
    energy = rolling(abs(z)**2)-abs(rolling(z))**2/L
    corr = np.fft.ifft(w*np.fft.fft(z,n))[:,L-1:len(z)]
    score = abs(corr)**2 / np.maximum(energy,1e-12)
    r,pos = np.unravel_index(score.argmax(),score.shape)
    return float(score[r,pos]),int(r//len(OFFSETS)),int(OFFSETS[r%len(OFFSETS)]),int(pos*STEP+160)


def extract(x,h):
    stride=round(len(x)/(((h[5]-h[4])%2**32)*40))
    if stride not in (1,2,3):
        return None
    good=[]
    for j in range(stride):
        y=x[j::stride]
        if len(y)<3000 or len(set(y))<64 or not np.array_equal(y&1023,(y>>20)&1023):
            continue
        tags = y>>30
        if not tags.any() and stride==1:
            # No periodic continuity check; report separately.
            quality="untagged"
        elif any(np.array_equal(tags,np.resize(np.roll(PATTERN,a),len(y))) for a in range(8)):
            quality="tagged"
        else:
            continue
        def field(a):
            return (((y>>a)&1023).astype(float)+512)%1024-512
        good.append((field(0)+1j*field(10),quality))
    return good[0] if len(good)==1 else None


def scan(path):
    channel={}
    ch=None
    for line in path.read_text().splitlines():
        if line.startswith("tune "):
            ch=int(line.split()[1])
            if f"0x{0xd000+ch:04x}" not in line.lower():
                ch=None
        elif line.startswith("header "):
            if ch is None:
                raise ValueError("unconfirmed tune")
            channel[int(line.split()[2])]=ch
    rows=[]
    test=None
    for h,x,_ in read_windows(path):
        result=extract(x,h)
        if result is None:
            continue
        z,quality=result
        if test is None:
            test=z
        # 5 GHz IQ orientation is not assumed to match 2.4 GHz.
        best=max((*detect(z if sign==1 else z.conj()),sign) for sign in (1,-1))
        rows.append([channel[h[1]],h[1],h[4],len(z),*best,quality])
    with path.with_suffix(".pss.csv").open("w",newline="") as f:
        out=csv.writer(f)
        out.writerow("channel seq tsf_us samples score nid2 offset_hz start q_sign quality".split())
        out.writerows(rows)
    for c in sorted(set(channel.values())):
        a=[r for r in rows if r[0]==c]
        print(path.stem,c,len(a),sum(r[3] for r in a)/40,
              round(max((r[4] for r in a),default=-1),4),sum(r[4]>=THRESHOLD for r in a))
    if test is not None:
        # Positive control only, never mixed into the search CSV.
        from lte_pss import pss
        for i,u in enumerate(ROOTS):
            freq=(-202000,0,201000)[i]
            ref=np.fft.fft(pss(u))[k-31]/128
            tt=np.arange(2667)/FS
            wave=ref@np.exp(2j*np.pi*np.outer((k-31)*15000+freq,tt))
            z=test/test.std()
            z[400:3067]+=2*wave
            s,root,offset,pos=detect(z)
            if not (s>=THRESHOLD and root==i and abs(offset-freq)<=5000 and abs(pos-400)<=20):
                raise ValueError((s,root,offset,pos))
        print("synthetic controls passed")


if __name__=="__main__":
    for name in sys.argv[1:]:
        scan(Path(name))

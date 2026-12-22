"""Offline only. Add synthetic LTE PSS to copies of measured Wi-Fi windows."""
from pathlib import Path
import sys
import numpy as np
from lte_pss import pss

roots = (25, 29, 34)
length = 2667
bins = np.r_[-31:0, 1:32]
phase = 2j * np.pi * 15000 / 40e6
osc = np.exp(phase * np.outer(np.arange(length), bins))
refs = np.array([osc @ (np.fft.fft(pss(u))[bins]/128) for u in roots])


def detect(z):
    # Normalized complex correlation, one score per possible start and root.
    n = 1 << (len(z)+length-2).bit_length()
    corr = np.fft.ifft(np.fft.fft(z,n)*np.fft.fft(refs[:,::-1].conj(),n))
    energy = np.r_[0., np.cumsum(abs(z)**2)]
    den = (energy[length:]-energy[:-length]) * (abs(refs)**2).sum(1)[:,None]
    scores = abs(corr[:,length-1:len(z)])**2 / np.maximum(den,1e-12)
    root, start = np.unravel_index(scores.argmax(),scores.shape)
    return root, start, scores[root,start]


for name in sys.argv[1:]:
    x = np.fromfile(name,"<c8").astype(complex)
    if len(x)<length or x.std()==0:
        raise ValueError(name)
    x = (x-x.mean())/x.std()
    background = detect(x)[2]
    results = []
    for idx,u in enumerate(roots):
        start = (len(x)-length)*idx//2
        z = x.copy()
        k = np.arange(63)
        symbols = np.exp(-1j*np.pi*u*k*(k+1)/63)
        wave = np.delete(symbols,31) @ osc.T / np.sqrt(62)
        z[start:start+length] += 2j * wave
        root,pos,score = detect(z)
        if root!=idx or abs(pos-start)>10 or score<=max(.25, background):
            raise ValueError((name,idx,start,root,pos,score))
        results.append((int(pos-start),round(float(score),3)))
    print(Path(name).name, "background", round(float(background),4), "offset_error_score", results)

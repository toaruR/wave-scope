"""Analyze wavepi tap 0x11 captures. Units are inferred, not calibrated."""
import base64
import csv
from pathlib import Path
import sys
import numpy as np

RATE = 40.0  # MS/s inferred from 5 MHz receiver shifts
NFFT = 512
FREQ = np.fft.fftfreq(NFFT) * RATE
PATTERN = np.array([0, 1, 0, 2, 0, 3, 0, 0])


def decode(raw, polls):
    x = np.frombuffer(base64.b64decode(raw, validate=True), '<u4')
    if x.size != 96:
        raise ValueError("wrong sample count")
    if polls in (3, 4):
        lanes = [x[j::3] for j in range(3)]
        # Use only word diversity, never expected channel or power.
        counts = [len(set(a)) for a in lanes]
        index = int(np.argmax(counts))
        if sorted(counts)[-2] >= counts[index]:
            raise ValueError("ambiguous lane")
        x = lanes[index]
    elif polls in (11, 12):
        index = -1
    else:
        raise ValueError(f"unclassified timing: {polls}")
    flags = x >> 30
    if not flags.any():
        sign = -1
    elif any(np.array_equal(flags,np.resize(np.roll(PATTERN,j),len(x))) for j in range(8)):
        sign = 1
    else:
        raise ValueError("unknown tag sequence")
    if not np.array_equal(x & 1023, (x >> 20) & 1023):
        raise ValueError("not the expected repeated field")
    def field(k):
        return (((x >> k) & 1023).astype(float)+512)%1024-512
    return index, sign, field(0)+1j*sign*field(10)


def analyze(path):
    channel, block, count = 6, 0, 0
    rows = []
    for line in path.read_text().splitlines():
        if line.startswith("tune "):
            channel = int(line.split()[1])
            block += 1
        if not line.startswith("sample "):
            continue
        _, cmd, _, _, ts, polls, data = line.split()
        count += 1
        if count <= 6 or cmd != '616':
            continue
        try:
            lane, sign, z = decode(data,int(polls))
        except ValueError as exc:
            if str(exc) != "unknown tag sequence":
                raise
            continue
        z -= z.mean()
        # Squaring suppresses BPSK sign changes. Ambiguity modulo 20 MHz.
        peak = FREQ[np.argmax(abs(np.fft.fft(z*z,NFFT)))]/2
        psd = abs(np.fft.fft(z*np.hanning(len(z)),NFFT))**2
        rows.append([block,channel,(count-7)%2,ts,polls,lane,sign,len(z),z.std(),
                     peak*sign,peak,psd[abs(FREQ)<=11].sum()/psd.sum(),
                     abs(np.mean(z*z))/np.mean(abs(z)**2)])
    if count not in (198,246) or not any(l.startswith('done ') for l in path.read_text().splitlines()):
        raise ValueError("incomplete run")
    with path.with_suffix('.csv').open('w',newline='') as out:
        writer=csv.writer(out)
        writer.writerow('block channel control tsf_us polls lane q_sign words rms raw_MHz corrected_MHz inband bpsk'.split())
        writer.writerows(rows)
    for group in sorted(set(r[0] for r in rows)):
        a=np.array([r for r in rows if r[0]==group],float)
        on,off=a[a[:,2]==0],a[a[:,2]==1]
        expected=5*(6-on[0,1])
        print(path.stem,group,int(on[0,1]),int(on[0,7]),'flips',sum(on[:,6]<0),
              'MHz',np.median(on[:,10]),'within0.5',sum(abs(on[:,10]-expected)<=.5),
              'rms',round(np.median(on[:,8]),1),round(np.median(off[:,8]),1))
    return rows


if __name__=='__main__':
    for name in sys.argv[1:]:
        analyze(Path(name))

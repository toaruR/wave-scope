from pathlib import Path
import numpy as np
from iq_spectrum import decode, FREQ, NFFT

def render(path):
    groups = {}
    channel = None
    for line in path.read_text().splitlines():
        if line.startswith("tune "):
            channel = int(line.split()[1])
            index = 0
        elif line.startswith("sample ") and channel is not None:
            *_,polls,data=line.split()
            _,_,z=decode(data,int(polls))
            z-=z.mean()
            psd=abs(np.fft.fft(z*np.hanning(len(z)),NFFT))**2
            groups.setdefault((channel,index%2),[]).append(psd)
            index+=1
    y={k:10*np.log10(np.maximum(np.mean(v,axis=0),1e-10)) for k,v in groups.items()}
    peak=max(np.max(v) for v in y.values())
    svg=['<svg xmlns="http://www.w3.org/2000/svg" width="940" height="610" font-family="sans-serif" fill="#19314b"><rect width="100%" height="100%" fill="white"/>']
    def label(x,y,s,size=15):
        svg.append(f'<text x="{x}" y="{y}" font-size="{size}">{s}</text>')
    label(32,37,"airDK 6ch   |   Pi 4 の受信スペクトル",23)
    label(32,67,"青  ビーコン予測窓      灰  37 ms 後の対照窓      共通ピーク基準の相対電力（dB）")
    for ch,top in zip((5,6,7),(103,262,421)):
        label(18,top+64,f'{ch}ch',19)
        for db in (0,20,40):
            h=top+db*3
            label(66,h+5,str(-db))
            svg.append(f'<path d="M100 {h}h810" stroke="#dae1eb"/>')
        for f in range(-20,21,5):
            x=505+f*20.25
            svg.append(f'<path d="M{x} {top}v120" stroke="#dae1eb"/>')
            if ch==7: label(x-10,565,str(f))
        for tag,color in [(1,"#8a97a6"),(0,"#006daa")]:
            points=" ".join(f"{505+20.25*FREQ[i]:.1f},{top+min(120,3*(peak-y[ch,tag][i])):.1f}" for i in np.argsort(FREQ))
            svg.append(f'<polyline fill="none" stroke="{color}" stroke-width="2" points="{points}"/>')
    label(335,596,"受信中心からの周波数（MHz、40 MS/s 換算）")
    path.with_suffix(".svg").write_text("".join(svg)+"</svg>",encoding="utf8")

if __name__=="__main__":
    render(Path("outputs/iq-shift7.log"))

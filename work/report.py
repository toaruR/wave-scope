import numpy as np,datetime as dt,csv
globals().update(dict(np.load('work/analysis.npz')))
def clock(i):return (dt.datetime(2026,12,22,1,13,11,358000)+dt.timedelta(seconds=float(i))).strftime('%H:%M:%S')
def wave(i,n):
 z=y[i*300:(i+n)*300];z=z-z.mean(0);return z@np.linalg.eigh(z.T@z)[1][:,-1]
import json
z=[];t=[]
for l in open('outputs/airDK-20261222-011306-32e926.jsonl'):
 f=json.loads(l);i=f['t']-4.76635
 if 254*60<=i<259*60:t.append(i-254*60);z.append(f['db'])
z=np.array(z);z-=z.mean(1,keepdims=True);z-=z.mean(0)
for j in range(5):
 mask=(np.array(t)//60==j)
 h=np.exp(2j*np.pi*np.arange(8,31)[:,None]*np.array(t)[mask]/60)@z[mask]
 print([8+np.argmax((abs(hh)**2).sum(1)) for hh in np.hsplit(h,2)])
with open('outputs/night.csv','w',encoding='utf-8-sig',newline='') as out:
 w=csv.writer(out);w.writerow(['開始 JST','ピーク 回/分','前半26本','後半26本','集中度','周期明瞭','帯域RMS dB','最大1秒変化 dB'])
 for i in range(len(k)):w.writerow([clock(i*60),k[i],a[i],c[i],round(q[i],4),int(ok[i]),round(b[i],4),round(v[i],4)])
s="""<!doctype html><meta charset=utf-8><meta name=viewport content="width=device-width"><title>WaveScope Night | 12.22</title><style>body{background:#0c1725;color:#e9f4fc;font:16px/1.7 'Yu Gothic UI',sans-serif;max-width:1080px;margin:4% auto;padding:0 3%}small,b{color:#5de2c7}svg{background:#13273b;width:100%;border-radius:9px}text{fill:#acc4d8;font-size:14px}p{color:#bbccda}h2{margin-bottom:6px}</style><small>WAVESCOPE NIGHT　 /　 airDK　 /　 2026.12.22 JST</small><h1>6時間16分の電波記録</h1>01:13:11 – 07:29:34　｜　220,426 件　｜　最長受信間隔 0.304 秒<p>緑は周期が明瞭な1分間。376区間のうち36区間で、24区間が毎分13〜14回。灰色は判定条件に届かなかった区間。呼吸の停止を意味しません。</p>"""
def chart(title,arr,limit,labels,color,center=False):
 global s
 s+='<h2>'+title+'</h2><svg viewBox="0 0 1060 176">'
 for x,label in labels:
  X=44+975*x/len(arr)
  s+=f'<path stroke="#29445d" d="M{X} 10v132"/><text x="{X}" y="162" text-anchor="middle">{label}</text>'
 if center:
  pts=' '.join(f'{44+975*i/len(arr):.1f},{75-62*j/limit:.1f}' for i,j in enumerate(arr))
  s+=f'<polyline points="{pts}" fill="none" stroke="{color}" stroke-width="1.6"/>'
 else:
  for i,j in enumerate(arr):
   H=125*j/limit
   s+=f'<rect x="{44+975*i/len(arr)}" y="{140-H}" width="2.35" height="{H}" fill="{color or ("#54e0bb" if ok[i] else "#627c95")}"><title>{clock(i*60)}　{j:.2f}　ピーク {k[i]} 回/分</title></rect>'
  s+=f'<text x="8" y="22">{limit}</text><text x="15" y="140">0</text>'
 s+='</svg>'
labels=[(i,clock(60*i)[:5]) for i in [0,47,107,167,227,287,347,376]]
chart('周期の集中度',q,1,labels,'')
chart('1秒間の電波の変化量　各分の最大値（dB）',v,10,labels,'#f2b76a')
s+='<p>棒にマウスを重ねると時刻と値を表示。変化量は52本の差の二乗平均平方根。体動のほか、周囲の動きや電波環境の変化でも上がります。</p>'
for i in [254,118,195]:
 w=wave(i,1)
 chart(clock(i*60)+'　主成分1　／　ピーク毎分 '+str(k[i])+' 回　集中度 '+format(q[i],'.2f'),w,max(abs(w)),[(5*j,str(j)+'s') for j in range(0,61,10)],'#55dfc6',True)
s+='<p>各波形は1分ごとに縦軸を自動調整。高さの直接比較はできません。特定の周期を残すフィルターは使用していません。</p><h2>解析条件</h2><p>各時点の52本の平均を引き、5 Hzに線形補間。先頭から60秒ずつ、末尾23秒は分集計外。ハン窓FFTで毎分8〜30回の最大ピークを探索。毎分4〜60回の電力のうちピーク±1回/分に50%超が集まり、前後26本ずつのピーク差が毎分1回以内なら緑。探索用の条件であり、呼吸や睡眠の医学的判定には使えません。</p>'
open('outputs/night.html','w',encoding='utf8').write(s)

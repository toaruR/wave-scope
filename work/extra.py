import numpy as np,datetime as dt,csv
globals().update(dict(np.load('work/analysis.npz')))
def clock(i):return (dt.datetime(2026,12,22,1,13,11,358000)+dt.timedelta(seconds=float(i))).strftime('%H:%M:%S')
def wave(i,n):
 z=y[i*300:(i+n)*300];z=z-z.mean(0);return z@np.linalg.eigh(z.T@z)[1][:,-1]
n=len(ok)
m=np.linalg.norm(y[5:]-y[:-5],axis=1)/np.sqrt(52)
mov=np.median(np.pad(m,(0,5)).reshape(-1,5),1)>1.5
motion=mov.reshape(n,60).sum(1)
z=y.reshape(n,2,150,52).copy()
# split at movement, mask transient, re-center each stationary run
for i,h in np.ndindex(n,2):
 mask=np.repeat(mov.reshape(n,2,30)[i,h],5)
 u=z[i,h]
 for seg in np.split(np.arange(150),np.where(np.diff(mask))[0]+1):
  u[seg]-=u[seg].mean(0)
  if mask[seg[0]] or len(seg)<25:u[seg]=0
F=np.fft.rfft(z*np.hanning(150)[None,None,:,None],axis=2)[:,:,2:31]
def peaks(p):
 ix=p[:,2:14].argmax(1)+2
 return ix,np.take_along_axis(p,ix[:,None]+np.arange(-1,2),axis=1).sum(1)/(1e-20+p.sum(1))
T=F[:,0,:,:26];V=F[:,1,:,:26];B=peaks((abs(F[:,1,:,26:])**2).sum(2))
P=abs(T)**2
freq,score=peaks(P.transpose(0,2,1).reshape(-1,29))
ids=np.argsort(score.reshape(n,26),axis=1)[:,-6:]
W=np.eye(26)[ids].transpose(0,2,1)
def calc(W):
 return [peaks((abs(G@W)**2).sum(2)) for G in [T,V]]
sel=calc(W)
U=z[:,0,:,:26]
pc=np.linalg.eigh(U.transpose(0,2,1)@U)[1][:,:,-1:]
pca=calc(pc)
ref=calc(np.eye(26))
def check(method,idx,th):
 (f,r),(g,s)=method
 return (r>=th)&(s[idx]>=th)&(B[1][idx]>=th)&(abs(f-g[idx])<=1)&(abs(f-B[0][idx])<=1)&(abs(g[idx]-B[0][idx])<=1)&(motion<=3)&(motion[idx]<=3)
I=np.arange(n)
# refit first PC within stationary segments
raw=y.reshape(n,300,52)
axiswave=np.zeros((n,300))
for i in I:
 mask=np.repeat(mov.reshape(n,60)[i],5)
 for seg in np.split(np.arange(300),np.where(np.diff(mask))[0]+1):
  if mask[seg[0]] or len(seg)<50:continue
  u=raw[i,seg,:26];u=u-u.mean(0)
  axiswave[i,seg]=u@np.linalg.eigh(u.T@u)[1][:,-1]
def power(x):
 return abs(np.fft.rfft((x-x.mean(1,keepdims=True))*np.hanning(300)[None,:,None],axis=1)[:,4:61])**2
def peak(p):
 j=p[:,4:27].argmax(1)+4
 return j+4,np.take_along_axis(p,j[:,None]+np.arange(-1,2),axis=1).sum(1)/(1e-20+p.sum(1))
A=power(raw)
ctrl=peak(A[:,:,26:].sum(2))
chan=peak(A[:,:,:26].transpose(0,2,1).reshape(-1,57))[1].reshape(n,26)
top=chan.argsort(1)[:,-6:]
adaptive=peak(np.take_along_axis(A,top[:,None,:],axis=2).sum(2))
local=peak(power(axiswave[:,:,None])[:,:,0])
def choose(M,ix,th=.5):
 return (M[1]>.5)&(abs(M[0]-ctrl[0][ix])<=1)&(ctrl[1][ix]>th)&(motion<=3)&(motion[ix]<=3)
X=choose(adaptive,I);Y=choose(local,I)
H=np.any([check(M,I,.5) for M in [ref,sel,pca]],axis=0)
L=np.any([check(M,I,.4) for M in [ref,sel,pca]],axis=0)
res=ok|X|Y|H
for j in [ok,X,Y,X|Y,ok|X|Y,H,res,res|L,res&H]:
 print(int(j.sum()),int(sum(j[:150])),int(sum(j&ok)))
print('runs')
def runs(hit):
 return np.where(np.diff(np.r_[0,hit,0]))[0].reshape(-1,2)
print([(clock(i*60),j-i) for i,j in runs(res) if j-i>=3])
print('motion',sum(mov),sum(motion>3),[(clock(i),j-i) for i,j in runs(mov) if j-i>=8])
rng=np.random.default_rng(43)
null=[]
for rep in range(500):
 ix=np.concatenate([np.roll(I[j:j+30],rng.integers(2,len(I[j:j+30])-1)) for j in range(0,n,30)])
 null.append([sum(np.any([check(M,ix,th) for M in [ref,sel,pca]],axis=0)) for th in [.5,.4]])
print(np.percentile(null,[5,50,95],axis=0))
print('distribution',np.bincount(np.where(ok,k,np.where(X|Y,ctrl[0],B[0]*2+4))[res]))
# 10 s RMS, local linear trend removed, same axis within 60s
def dips(signal):
 w=np.lib.stride_tricks.sliding_window_view(signal,50)[::5]
 t0=np.arange(50)-24.5
 return np.sqrt(np.mean((w-w.mean(1)[:,None]-((w@t0)/(t0@t0))[:,None]*t0)**2,axis=1))
D=[]
for i in I[res|L]:
 u=raw[i]-raw[i].mean(0)
 w=u@np.linalg.eigh(u.T@u)[1][:,-1]
 amp=dips(w)
 for j in range(10,41):
  if mov[i*60+j-10:i*60+j+20].any():continue
  ratio=amp[j]/max(1e-9,min(amp[j-10],amp[j+10]))
  if ratio<.7:D.append((float(ratio),int(i*60+j),int(i),amp[[j-10,j,j+10]]))
events=[]
for row in sorted(D):
 if all(abs(row[1]-e[1])>=30 for e in events):events.append(row)
print('drops',len(events),[(clock(j),round(r,2),bool(res[i]),amp.round(2)) for r,j,i,amp in events[:8]])
print('strict',sum(r<.5 and res[i] for r,j,i,_ in events),'loose',sum(res[i] for r,j,i,_ in events))
print('H only sel pca',[(sum(check(M,I,.5)),sum(check(M,I,.5)&~(ok|X))) for M in (ref,sel,pca)])
print(sum(res& (motion>3)),sum(L&~res))
freq=np.where(ok,k,np.where(X|Y,ctrl[0],B[0]*2+4))
with open('outputs/night2.csv','w',encoding='utf-8-sig',newline='') as file:
 out=csv.writer(file);out.writerow(['開始JST','区分','ピーク毎分','旧','自動選択','軸再学習','前後照合50','前後照合40','大変化秒','選択番号(1始まり)','低下開始と振幅比'])
 for i in I:
  out.writerow([clock(i*60),'従来' if ok[i] else '追加' if res[i] else '参考' if L[i] else '保留',freq[i] if res[i] or L[i] else '',*[int(h[i]) for h in (ok,X,Y,H,L)],motion[i],' '.join(map(str,top[i]+1)),' '.join(clock(j)+' '+str(round(r,3)) for r,j,p,_ in events if p==i)])
s="""<!doctype html><html lang=ja><meta charset=utf-8><meta name=viewport content="width=device-width"><title>WaveScope | 夜間再解析</title><style>body{background:#0a1420;color:#e4eef9;font:16px/1.8 'Yu Gothic UI',sans-serif;max-width:1090px;margin:3% auto;padding:0 3%}small,b{color:#5de2c7}svg{background:#122439;width:100%;border-radius:10px}text{fill:#c1d3e2;font-size:14px}p{color:#bed1df}h2{margin-bottom:6px;font-size:20px}strong{font-size:35px}details{padding:15px;background:#162739}</style><small>WAVESCOPE　 /　 airDK　 /　 2026.12.22 JST</small><h1>一晩の周期と電波の変動</h1><strong>36 → 60 分</strong>　全376分の16.0%　｜　感度を上げた参考値 80 分<p>1分単位で呼吸に似た周期が見えた区間の合計。呼吸が確認できた秒数や睡眠時間を示すものではありません。</p><h2>周期のピーク　回 / 分</h2><b>● 前回 36</b>　<span style="color:#80afff">● 追加 24</span>　<span style="color:#b89bd7">● 感度を上げた場合のみ 20</span>　空白は判定保留"""
for h in range(2):
 if h:s+='<h2>体動などによる大きな電波変化　秒 / 分</h2>'
 s+='<svg viewBox="0 0 1060 195">'
 for i in [0,47,107,167,227,287,347,376]:
  x=45+i*2.57;s+=f'<path stroke="#30465b" d="M{x} 12v145"/><text x="{x}" y="181" text-anchor="middle">{clock(60*i)[:5]}</text>'
 for l in ([0,15,30,45] if h else [8,12,16,20,24]):
  yy=155-(l*3 if h else (l-8)*8)
  s+=f'<text x="12" y="{yy+5}">{l}</text><path stroke="#294158" d="M45 {yy}h967"/>'
 for i in I:
  x=45+i*2.57
  if h:s+=f'<rect x="{x}" y="{155-motion[i]*3}" width="2.35" height="{motion[i]*3}" fill="#feb778"><title>{clock(i*60)}　{motion[i]}秒</title></rect>'
  elif res[i] or L[i]:
   color='#59ebc4' if ok[i] else '#80afff' if res[i] else '#b89bd7'
   s+=f'<circle cx="{x}" cy="{155-(freq[i]-8)*8}" r="3.6" fill="{color}"><title>{clock(i*60)}　毎分{freq[i]}回</title></circle>'
 s+='</svg>'
s+='<h2>連続した候補（3分以上）</h2>'+'　 /　 '.join(clock(i*60)[:5]+'〜'+clock(j*60)[:5]+'（'+str(j-i)+'分）' for i,j in runs(res) if j-i>=3)
s+='<h2>振幅が弱まり、再び大きくなった例</h2><p>前後各10秒と比べ、中央10秒の振幅が両方の半分未満だった2例。各10秒の直線傾向を除いた主成分1を表示。前後の突発変動でもこの条件を満たします。無呼吸の判定には使えません。</p>'
for r,j,i,amps in events:
 if r>=.5 or not res[i]:continue
 u=raw[i]-raw[i].mean(0);w=(u@np.linalg.eigh(u.T@u)[1][:,-1])[(j%60-10)*5:][:150].reshape(3,50)
 t0=np.arange(50)-24.5;w=w-w.mean(1)[:,None]-((w@t0)/(t0@t0))[:,None]*t0
 s+=f'<b>{clock(j)} から10秒　振幅比 {r:.0%}</b><svg viewBox="0 0 1060 160"><rect x="367" y="5" width="322" height="120" fill="#384459"/>'
 for h in range(3):
  pts=' '.join(f'{45+322*h+6.44*p:.1f},{65-57*val/abs(w).max():.1f}' for p,val in enumerate(w[h]))
  s+=f'<polyline stroke="#6ee6d4" stroke-width="1.7" fill="none" points="{pts}"/><text x="{45+h*322}" y="148">{clock(j-10+10*h)}　RMS {amps[h]:.2f}</text>'
 s+='</svg>'
s+="""<details open><summary>条件と限界</summary><p>先頭から60秒ごと、末尾23秒は除外。各時点で52本の平均を引き5Hzに補間。ハン窓で毎分8〜30回のピークと隣接ビンの電力を毎分4〜60回の電力で割った集中度を使用。前回は全体で50%超かつ前後26本のピーク差が毎分1回以内。</p><p>追加方法では1秒差の52本のRMSの秒内中央値が1.5 dB超なら大変化とし、4秒以上ある分を除外。前26本の集中度上位6本、または大変化の前後で再計算した第1主成分（10秒未満は除外）と後26本が双方50%超、ピーク差が毎分1回以内なら採用。36→43分。軸再学習単独の22分は自動選択31分にすべて含まれた。</p><p>さらに前半30秒の前26本で全体・上位6本・第1主成分の3方式を試し、同じ設定の後半30秒と後半の残り26本でも集中度50%以上、3者のピーク差が毎分2回以内なら採用。大変化と5秒未満の断片はマスク。該当40分中17分が新規。30秒窓は周波数刻みが倍で、60秒窓より緩い面があります。40%まで下げた参考値は累計80分。</p><p>30分ブロック内で後半を別の分にずらす500回の比較で、30秒照合の一致は中央値28分（5〜95%点 23〜33分）、40%設定では46分（39〜51分）。周期の持続も影響し、誤検出率には換算できません。サブキャリアは相関があり、別の呼吸センサーによる検証はありません。振幅低下は1分内に収まる大変化のない30秒のみ探索し、近接候補は低下の大きい方を表示。</p></details>"""
open('outputs/night2.html','w',encoding='utf8').write(s)
print('max',motion.max(),freq[res|L].max(),len(s))

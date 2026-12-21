import numpy as np,json,datetime as dt,csv
t=[];x=[];r=[]
for line in open('outputs/airDK-20261222-011306-32e926.jsonl'):
 f=json.loads(line);t.append(f['t']);x.append(f['db']);r.append(f['rssi'])
 if len(t)==1:start=dt.datetime.fromisoformat(f['at'])
t=np.array(t)-t[0];x=np.array(x);d=np.diff(t)
print(start,f['at'],x.shape,t[-1],np.percentile(d,[0,50,99,100]),sum(d>.2),np.isfinite(x).all(),np.percentile(r,[0,50,100]))
def clock(i):return (start+dt.timedelta(seconds=float(i))).strftime('%H:%M:%S')
x-=x.mean(1,keepdims=True)
u=np.arange(int(t[-1])*5)/5
y=np.array([np.interp(u,t,v) for v in x.T]).T
def spec(a):
 a=a.reshape(-1,300,a.shape[-1]);a=a-a.mean(1,keepdims=True)
 p=(abs(np.fft.rfft(a*np.hanning(300)[None,:,None],axis=1))**2).mean(2)
 k=p[:,8:31].argmax(1)+8
 q=sum(p[np.arange(len(k)),k+j] for j in (-1,0,1))/p[:,4:61].sum(1)
 return k,q,np.sqrt(p[:,8:31].sum(1)/16875)
y=y[:len(y)//300*300];k,q,b=spec(y)
a=spec(y[:,:26])[0];c=spec(y[:,26:])[0]
m=np.sqrt(np.mean((y[5:]-y[:-5])**2,axis=1))
v=np.pad(m,(0,5)).reshape(-1,300).max(1)
ok=(q>.5)&(abs(a-c)<=1)
print(len(k),sum(ok),np.percentile(v,[25,50,90,95,99]),np.percentile(q,[10,50,90]),np.bincount(k[ok],minlength=31))
for i in range(0,len(k),30):
 s=slice(i,i+30);print(clock(i*60),sum(ok[s]),round(np.median(b[s]),3),round(v[s].max(),2),''.join(chr(65+j) if z else '-' for j,z in zip(k[s],ok[s])))
print([(clock(i*60),round(v[i],2)) for i in v.argsort()[-10:]])
np.savez('work/analysis.npz',y=y,k=k,q=q,b=b,v=v,ok=ok,a=a,c=c)

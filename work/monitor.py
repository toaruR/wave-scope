#!/usr/bin/env python3
"""WaveScope Pi: a local monitor for one SSID. No packet or address logging."""
import argparse,math,re,struct,statistics as st,subprocess,time,sys,json
from collections import defaultdict,deque

def csi(payload):
    # BCM43455c0 interleaved signed I/Q, Nexmon CSI headers.
    size=len(payload)
    header=next((h for h in (18,16) if size-h in (256,512,1024)),None)
    if header is None or payload[:2]!=b'\x11\x11':
        raise ValueError('invalid Nexmon payload')
    return [complex(i,q) for i,q in struct.iter_unpack('<hh',payload[header:])]

def parse(raw,ssid):
    out={}
    for block in re.split(r'(?m)^BSS ',raw)[1:]:
        def field(name):
            m=re.search(r'(?m)^\s*'+name+r': (.*)$',block)
            return m[1] if m else ''
        if field('SSID')!=ssid:continue
        try:
            freq=int(float(field('freq').split()[0]))
            db=float(field('signal').split()[0])
            age=field('last seen')
            if 'ms ago' in age and float(age.split()[0])>550:continue
            if freq in (2437,5220) and -120<db<0:
                out[(freq,block[:17])]=db
        except (IndexError,ValueError):pass
    return out

def once(ssid):
    p=subprocess.run(['sudo','-n','/usr/sbin/iw','dev','wlan0','scan','freq','2437','5220','passive'],capture_output=True,timeout=6)
    if p.returncode:raise RuntimeError(p.stderr.decode(errors='replace').strip())
    return parse(p.stdout.decode(errors='replace'),ssid)

def read(ssid):
    for attempt in range(11):
        try:return once(ssid)
        except RuntimeError as e:
            if '(-16)' not in str(e) or attempt==10:raise
            time.sleep(.28)

def movement(hist):
    a=[x for x in hist if x is not None]
    if len(a)<6 or hist[-1] is None:return None
    m=st.median(a)
    return max(abs(st.median(a[:3])-st.median(a[-3:])),1.5*st.median(abs(x-m) for x in a))

def test():
    for h in (16,18):
        for n in (64,128,256):
            a=csi(b'\x11\x11'+bytes(h-2)+struct.pack('<hh',-3,4)*n)
            assert len(a)==n and abs(a[0])==5 and a[-1].real==-3
    try:csi(bytes(274))
    except ValueError:pass
    else:raise AssertionError()
    a='BSS 00:00:00:00:00:00\n\tfreq: 2437.0\n\tsignal: -42.00 dBm\n\tSSID: airDK\n'
    assert len(parse(a+a.replace('airDK','other'),'airDK'))==1
    assert not parse(a+'\tlast seen: 800 ms ago\n','airDK')
    assert movement([-40]*8)==0 and movement([-40]*4+[-52]*4)==12 and movement([None]*8)==None
    print('PASS: SSID, freshness, change, missing data, synthetic CSI 20/40/80 MHz')

def main():
    p=argparse.ArgumentParser()
    p.add_argument('--test',action='store_true')
    p.add_argument('--seconds',type=int,default=0)
    p.add_argument('--ssid',default='airDK')
    p.add_argument('--json',action='store_true')
    o=p.parse_args()
    if o.test:return test()
    start=time.monotonic()
    series=defaultdict(lambda:deque(maxlen=60));ids={};stats=defaultdict(list)
    scans=errors=0
    while not o.seconds or time.monotonic()-start<o.seconds:
        t=time.monotonic();error=''
        try:found=read(o.ssid)
        except (RuntimeError,subprocess.TimeoutExpired) as e:
            errors+=1;found={};error=str(e)
        scans+=1
        for k in sorted(found):
            if k not in ids:ids[k]=len(ids)+1
            if o.seconds:stats[k].append(found[k])
        rows=[];hits=valid=0
        for k,i in ids.items():
            v=found.get(k);hist=series[k];hist.append(v)
            change=movement(list(hist)[-8:])
            if change is not None:
                valid+=1;hits+=change>=4
            rows.append([i,k[0],v,change])
        if error and o.seconds:print(error,file=sys.stderr)
        if o.json:
            print(json.dumps(dict(seconds=round(t-start,1),rows=rows,error=error)),flush=True)
        elif not o.seconds:
            print('\033[H\033[JWaveScope Pi | RSSI |',o.ssid,'| %ds | Ctrl+C to stop'%(t-start))
            print(' ID   MHz    dBm   delta      60 samples (-90 to -30 dBm)')
            for i,f,v,d in rows:
                k=next(k for k in ids if ids[k]==i)
                graph=''.join(' ' if x is None else ' .:-=+*#%@'[min(9,max(0,int((x+96)/7)))] for x in series[k])
                print('%3d  %4d  %5s   %5s   |%60s|'%(i,f,'--' if v is None else int(v),'--' if d is None else round(d,1),graph))
            print(error or ('Change >=4 dB: %d / %d   (not an occupancy estimate)'%(hits,valid)),flush=True)
        time.sleep(max(0,1-time.monotonic()+t))
    if not o.json:
        print('scans',scans,'errors',errors)
        for k,a in stats.items():print(ids[k],k[0],len(a),min(a),st.median(a),max(a))
        if not stats:sys.exit(2)
if __name__=='__main__':
    try:main()
    except KeyboardInterrupt:pass

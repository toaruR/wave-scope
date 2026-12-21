import os,sys,time,json,signal,selectors,shutil,pwd,uuid
import subprocess as sp
from pathlib import Path
from datetime import datetime
root=Path('/var/lib/wavescope-night')
unit='wavescope-night.service'
now=time.monotonic
def stamp():
    return datetime.now().astimezone().isoformat(timespec='milliseconds')
def active():
    return sp.getoutput('systemctl show -p ActiveState --value wavescope-night.service') in ('active','activating','deactivating')
stop=False
def halt(*args):
    global stop
    stop=True
def record(seconds):
    signal.signal(signal.SIGTERM,halt)
    signal.signal(signal.SIGINT,halt)
    os.umask(0o027)
    root.mkdir(exist_ok=True)
    os.chown(root,0,pwd.getpwnam('toaru').pw_gid)
    root.chmod(0o2750)
    folder=root/(time.strftime('%Y%m%d-%H%M%S-')+uuid.uuid4().hex[:6])
    folder.mkdir()
    start=now()
    end=start+seconds
    info=dict(session=folder.name,started=stamp(),frames=0,retries=0,gaps=0,state='checking')
    with (folder/'frames.jsonl').open('x') as out:
        def save(state):
            out.flush()
            info.update(state=state,remaining=max(0,int(end-now())),updated=stamp())
            tmp=folder/'tmp'
            tmp.write_text(json.dumps(info))
            tmp.replace(folder/'status.json')
        save('checking')
        sync=last=report=0
        state='checking'
        while not stop and now()<end:
            if shutil.disk_usage(root).free<1073741824:
                save('disk')
                return
            child=sp.Popen(['/usr/bin/python3','-I','/opt/wavescope-csi/csi.py','--live'],stdin=sp.PIPE,stdout=sp.PIPE)
            seen=now()
            buf=b''
            restored=False
            try:
                with selectors.DefaultSelector() as sel:
                    sel.register(child.stdout,selectors.EVENT_READ)
                    while not stop and now()<end and now()-seen<45:
                        if now()-report>=1:
                            report=now()
                            if shutil.disk_usage(root).free<1073741824:
                                state='disk'
                                break
                            save('waiting' if state=='recording' and now()-seen>3 else state)
                            if now()-sync>15:
                                os.fsync(out.fileno())
                                sync=now()
                        if not sel.select(.5):continue
                        block=os.read(child.stdout.fileno(),65536)
                        if not block:break
                        *lines,buf=(buf+block).split(b'\n')
                        for line in lines:
                            f=json.loads(line)
                            if 'status' in f:
                                if f['status']=='restored':restored=True
                                elif f['status']!='waiting':state=f['status']
                                continue
                            if len(f.get('db',[]))!=52 or f.get('fc')!=128:continue
                            seen=now()
                            if last and seen-last>1:info['gaps']+=1
                            last=seen
                            f.update(t=round(seen-start,5),at=stamp())
                            out.write(json.dumps(f,separators=(',',':'))+'\n')
                            info['frames']+=1
                            info['last']=f['at']
                            state='recording'
            finally:
                save('closing')
                try:
                    tail=child.communicate(timeout=30)[0]
                    restored=restored or b'restored' in tail
                except sp.TimeoutExpired:
                    child.terminate()
                    child.wait(timeout=10)
                info['restored']=restored
                os.fsync(out.fileno())
            if state in ('disk','busy'):save(state);return
            if stop or now()>=end:break
            info['retries']+=1
            save('retry')
            until=min(end,now()+30)
            while not stop and now()<until:time.sleep(.25)
            state='checking'
        save('stopped' if stop else 'finished')
def watch():
    pos=0
    current=None
    with selectors.SelectSelector() as sel:
        sel.register(sys.stdin,selectors.EVENT_READ)
        while True:
            files=sorted(root.glob('*/status.json'))
            s={'state':'idle'}
            if files:
                path=files[-1]
                s=json.loads(path.read_text())
                if current!=path:
                    current=path
                    pos=0
                with (path.parent/'frames.jsonl').open('rb') as f:
                    if not pos and os.fstat(f.fileno()).st_size>260000:
                        f.seek(-260000,2)
                        f.readline()
                        pos=f.tell()
                    f.seek(pos)
                    for line in f:
                        if not line.endswith(b'\n'):break
                        print(line.decode().strip())
                        pos+=len(line)
            s.update(status='night',active=active())
            print(json.dumps(s),flush=True)
            if sel.select(1):return
cmd=sys.argv[1]
if cmd=='run':record(int(sys.argv[2]))
elif cmd=='watch':watch()
elif cmd in ('start','trial'):
    if active() or shutil.disk_usage('/var/lib').free<1500000000:sys.exit(2)
    sp.run(['systemd-run','--collect','--unit='+unit,'-p','KillMode=mixed','-p','TimeoutStopSec=60','-p','RuntimeMaxSec=43300','/usr/bin/python3','-I','/opt/wavescope-csi/night.py','run','43200' if cmd=='start' else '90'],check=True)
elif cmd=='stop':sp.run(['systemctl','stop',unit],check=True)

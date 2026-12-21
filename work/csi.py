#!/usr/bin/python3
import select,sys,time,signal,os,subprocess as sp,struct,math,fcntl,json,ctypes as C,statistics
from pathlib import Path
base=Path('/opt/wavescope-csi')
path=Path('/sys/module/firmware_class/parameters/path')
ap=(base/'ap.txt').read_text(encoding='ascii').strip()
os.environ['PATH']='/usr/sbin:/usr/bin:/sbin:/bin'
def cmd(*args):
    return sp.check_output(args,timeout=14,text=True).strip()
def notice(msg):
    print(json.dumps({'status':msg}),flush=True)
def load(csi):
    cmd('modprobe','-r','brcmfmac_cyw')
    try:
        if csi:path.write_text(str(base/'fw'))
        cmd('modprobe','brcmfmac_cyw')
        for i in range(50):
            if Path('/sys/class/net/wlan0').exists():break
            time.sleep(.1)
        time.sleep(.6)
    finally:
        if csi:path.write_text('\n')
    ver=cmd('dmesg').split('Firmware: BCM4345/6')[-1].splitlines()[0]
    print(ver,file=sys.stderr,flush=True)
    if not csi and '7.45.265' not in ver:raise RuntimeError('restore failed')
    if csi and '7.45.189' not in ver:raise RuntimeError('CSI firmware not active')
def samples(seconds):
    lib=C.CDLL('libpcap.so.0.8')
    lib.pcap_open_live.restype=C.c_void_p
    err=C.create_string_buffer(256)
    pc=C.c_void_p(lib.pcap_open_live(b'wlan0',512,0,150,err))
    if not pc:raise RuntimeError(err.value)
    try:
        filt=C.create_string_buffer(32)
        if lib.pcap_compile(pc,filt,b'udp dst port 5500 and src host 10.10.10.10',1,0xffffffff) or lib.pcap_setfilter(pc,filt):raise RuntimeError('filter')
        lib.pcap_freecode(filt)
        lib.pcap_setnonblock(pc,1,err)
        head=C.c_void_p();data=C.c_void_p()
        t0=last=time.monotonic();count=bad=0
        while not seconds or time.monotonic()-t0<seconds:
            if '--live' in sys.argv and select.select([sys.stdin],[],[],0)[0]:
                break
            rc=lib.pcap_next_ex(pc,C.byref(head),C.byref(data))
            if rc<0:raise RuntimeError('capture stopped')
            if rc==0:
                if time.monotonic()-last>2:notice('waiting');last=time.monotonic()
                time.sleep(.015);continue
            n=C.c_uint.from_address(head.value+16).value
            raw=C.string_at(data,n);p=raw[42:]
            if len(p)!=274 or p[:2]!=b'\x11\x11' or p[4:10]!=bytes.fromhex(ap.replace(':','')) or p[14]!=44 or p[3]!=128:
                if bad<2:print('unexpected CSI length/channel',n,p[:4].hex(),p[14:18].hex(),file=sys.stderr)
                bad+=1;continue
            iq=[complex(i,q) for i,q in struct.iter_unpack('<hh',p[18:])]
            if not any(iq):bad+=1;continue
            a=[round(20*math.log10(max(1,abs(z))),2) for z in iq[32:]+iq[:32]]
            # Retain only the 52 occupied OFDM tones, excluding DC and guard bins.
            a=a[6:32]+a[33:59]
            count+=1;last=time.monotonic()
            print(json.dumps(dict(t=round(last-t0,3),seq=int.from_bytes(p[10:12],'little'),rssi=struct.unpack('b',p[2:3])[0],fc=p[3],db=a)),flush=True)
        print('valid',count,'rejected',bad,file=sys.stderr)
    finally:lib.pcap_close(pc)
def main():
    lock=open('/run/wavescope-csi.lock','w')
    try:fcntl.flock(lock,fcntl.LOCK_EX|fcntl.LOCK_NB)
    except BlockingIOError:notice('busy');return
    if path.read_text().strip() or not cmd('iw','dev','wlan0','link').startswith('Not connected'):raise RuntimeError('wlan0 is busy')
    if not Path('/sys/class/net/eth0/carrier').read_text().strip()=='1':raise RuntimeError('wired LAN required')
    if 'country JP:' not in cmd('iw','reg','get'):raise RuntimeError('expected JP')
    notice('checking')
    network=cmd('nmcli','-t','-e','no','-f','SSID,BSSID,CHAN','dev','wifi','list','ifname','wlan0','--rescan','yes')
    if 'airDK:'+ap.upper()+':44' not in network.splitlines():
        notice('missing');return
    def stop(*args):raise SystemExit()
    for sig in (1,2,15):signal.signal(sig,stop)
    notice('loading')
    try:
        cmd('nmcli','dev','set','wlan0','managed','no')
        load(True)
        cmd('nmcli','dev','set','wlan0','managed','no')
        cmd('ip','link','set','wlan0','up')
        cmd('iw','dev','wlan0','set','power_save','off')
        nx=str(base/'nexutil')
        cmd(nx,'-s86','-i','-v0')
        params=cmd(str(base/'params'),'-c','44/20','-C','1','-N','1','-m',ap,'-b','0x80')
        cmd(nx,'-s500','-b','-l34','-v'+params)
        cmd(nx,'-m1')
        if '0xd02c' not in cmd(nx,'-k'):raise RuntimeError('chanspec')
        samples(10 if '--test' in sys.argv else 0)
    finally:
        for sig in (1,2,15):signal.signal(sig,signal.SIG_IGN)
        try:load(False)
        finally:cmd('nmcli','dev','set','wlan0','managed','yes')
    notice('restored')
if __name__=='__main__':
    try:main()
    except BrokenPipeError:pass
    except Exception:
        notice('error');raise

"""Passive timing for airDK beacons. Never persist addresses or payloads."""
import base64, socket, statistics, struct, subprocess, time, sys

def now():
    return time.monotonic_ns() // 1000

s = socket.socket(socket.AF_PACKET, socket.SOCK_RAW, socket.htons(3))
s.bind(("wlan0", 0))
s.setblocking(False)
aps = {}
beacons = []
def drain():
    for _ in range(1000):
        try:
            d = s.recv(110)
        except BlockingIOError:
            break
        if d[64:66]!=b"\x80\x00" or d[100:107]!=b"\x00\x05airDK":
            continue
        k=aps.setdefault(d[80:86],len(aps))
        rate=struct.unpack_from("<H",d,10)[0]
        length,ts,_,power=struct.unpack_from("<IIIi",d,18)
        period=struct.unpack_from("<H",d,96)[0]*1024
        beacons.append((k,ts,power,period,rate,length,d[8]))
        print("beacon",*beacons[-1])

def capture(cmd):
    t=now()
    b=subprocess.check_output(["./nexutil",f"-g{cmd}","-l800","-r"],timeout=2)
    end=now()
    h=struct.unpack("<200I",b)
    if h[0]!=0x31425149 or h[1:3]!=(96,0) or h[6]!=0xafff or h[7]>=2048 or any(h[104:]):
        raise ValueError(h[:8])
    print("sample",cmd,t,end,h[4],h[7],base64.b64encode(b[32:416]).decode())
    return t,h[4]

start=now()
while now()-start<600000:
    drain()
    time.sleep(.005)
target=max(beacons,key=lambda b:b[2])[0]
offsets=[]
for i in range(6):
    t,ts=capture(616)
    offsets.append(t-ts)
shift = "--shift" in sys.argv
for i in range(120 if shift else 96):
    if shift and i%20==0:
        channel=[6,5,6,7,6,5][i//20]
        subprocess.run(["./nexutil",f"-k{channel}/20"],check=True,timeout=2)
        print("tune",channel,subprocess.check_output(["./nexutil","-k"],timeout=2).decode().strip())
        time.sleep(.03)
    drain()
    _,ts,_,period,*_=next(b for b in reversed(beacons) if b[0]==target)
    offset=statistics.median(offsets[-10:])
    due=ts+period+1300+offset
    while due<now()+2000:
        due+=period
    cmd=616 if shift else 616+(i%4)
    for delta in (0,37000):
        time.sleep(max(0,(due+delta-now())/1e6))
        t,x=capture(cmd)
        offsets.append(t-x)
        drain()
print("done",target)

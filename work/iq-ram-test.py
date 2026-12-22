"""wavepi only. Digital template memory test, no playback commands."""
import base64
import cmath
import hashlib
import math
import struct
import subprocess


def vector(kind, index):
    if kind == "NR":
        x = [0, 1, 1, 0, 1, 1, 1]
        for n in range(120):
            x.append(x[n] ^ x[n+4])
        bins = [(n-63, 1-2*x[(n+43*index)%127]) for n in range(127)]
    else:
        u = (25,29,34)[index]
        bins = [(n-31, cmath.exp(-1j*math.pi*u*n*(n+1)/63))
                for n in range(63) if n!=31]
    wave = [sum(v*cmath.exp(2j*math.pi*k*t*15000/40000000) for k,v in bins)
            for t in range(2667)]
    scale = 16000/max(map(abs,wave))
    # Nexmon SDR packs real in the high half, imaginary in the low half.
    return b"".join(struct.pack("<hh",round(z.imag*scale),round(z.real*scale))
                    for z in wave).ljust(2688*4,b"\0")


def request(cmd, pos, payload=b""):
    args = ["./nexutil",f"-g{cmd}","-l816","-r"]
    if cmd in (650,651):
        msg = struct.pack("<12I",0x514d4152,pos,*([0]*10))+payload
        args.extend(["-b","-v"+base64.b64encode(msg).decode()])
    raw = subprocess.check_output(args,timeout=3)
    if len(raw)!=816:
        raise ValueError("short response")
    return struct.unpack("<12I",raw[:48]),raw[48:]


def test(kind, idx):
    ref=vector(kind,idx)
    for pos in range(0,2688,192):
        h,_=request(650,pos,ref[pos*4:pos*4+768])
        if h[:2]!=(0x52414d31,pos+192):
            raise ValueError(("stage",h[:2]))
    h,_=request(651,2688)
    if h[0]!=0x52414d32 or h[2:7]!=(0,2688,0,0,0):
        raise ValueError(("memory or restore failure",h))
    result=bytearray()
    for pos in range(0,2688,192):
        page,block=request(637,pos)
        if page[:5]!=(0x31575149,h[1],0,2688,pos):
            raise ValueError("invalid page")
        result.extend(block)
    if result!=ref:
        raise ValueError("readback mismatch")
    print("memory",kind,idx,len(result),*h[4:7],hashlib.sha256(result).hexdigest(),flush=True)


if __name__=="__main__":
    for kind in ("LTE","NR"):
        for idx in range(3):
            test(kind,idx)

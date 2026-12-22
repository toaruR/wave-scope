"""Reads one frozen buffer at a time. Run only with the window firmware."""
import base64
import struct
import subprocess
import time
import socket
import sys
import re


def get(cmd):
    b = subprocess.check_output(["./nexutil", f"-g{cmd}", "-l816", "-r"], timeout=3)
    h = struct.unpack("<12I", b[:48])
    if len(b) != 816 or h[0] != 0x31575149:
        raise ValueError("firmware mismatch")
    return h, b[48:]


def capture(cmd):
    h, extra = get(cmd)
    if cmd>=641:
        state=struct.unpack_from("<9I", extra)
        print("pll",h[1],cmd,*state,flush=True)
        if state[0]!=cmd or state[-1]!=1 or h[2]==10:
            raise RuntimeError("PLL guard or restore failed")
        if h[2]==4 and state[-2] and not h[10]:
            print("calibration_failed",cmd,flush=True)
            return False
    print("header", *h, flush=True)
    if h[2] in (1, 2):
        return False
    expected = 9024 if cmd>=641 else (768,3072,6144,9024,11520)[cmd-630]
    if h[2] or h[3] != expected or h[8:11] != (h[3],0,0):
        raise ValueError("capture or restore check failed")
    start = time.monotonic_ns()
    for offset in range(0, h[3], 192):
        sub, raw = get(637)
        if sub[:5] != (*h[:4], offset):
            raise ValueError("page identity mismatch")
        print("sample", h[1], offset, base64.b64encode(raw).decode())
    print("read_us", h[1], (time.monotonic_ns()-start)//1000, flush=True)
    return True


def band46(channels, repeats, preflight=False):
    for ch in channels:
        subprocess.run(["./nexutil", f"-k{ch}/20"], timeout=3, check=True)
        time.sleep(.08)
        tuned = subprocess.check_output(["./nexutil", "-k"], timeout=3).decode().strip()
        print("tune", ch, tuned, flush=True)
        if not re.search(rf"0x{0xd000+ch:04x}\b",tuned.lower()):
            print("skip", ch)
            continue
        # Count beacons on this channel only. No frame contents are recorded.
        total = known = 0
        with socket.socket(socket.AF_PACKET, socket.SOCK_RAW, socket.htons(3)) as s:
            s.bind(("wlan0",0))
            s.settimeout(.05)
            end = time.monotonic()+.45
            while time.monotonic()<end:
                try:
                    d = s.recv(110)
                except TimeoutError:
                    continue
                if d[64:66]==b"\x80\x00" and d[8]==ch:
                    total += 1
                    known += d[100:107]==b"\x00\x05airDK"
        print("beacons",ch,total,known,flush=True)
        if preflight:
            h, _ = get(632)
            get(638)
            if h[2] or ((h[5]-h[4]) % 2**32) < 70:
                print("unsuitable timing", h[2], h[5]-h[4])
                return
            preflight=False
        for _ in range(repeats):
            if not capture(634) and not capture(633):
                raise RuntimeError("insufficient capture memory")


if sys.argv[1:]==["--pll-control"]:
    for _ in range(8):
        for cmd in (633,641,642):
            if not capture(cmd):
                raise RuntimeError("control failed")
elif sys.argv[1:]==["--pll-check"]:
    for cmd in range(643,650):
        capture(cmd)
elif sys.argv[1:]==["--band46"]:
    band46([44,36,40,48],16)
elif sys.argv[1:]==["--band46-wide"]:
    band46([44,36,40,48,52,56,60,64,100,104,108,112,116,120,124,128,132,136,140],6)
elif sys.argv[1:]==["--band46-repeat"]:
    band46([36,44,40,52,48,60,100,108,116,124,44,48,40,60,52,124,100,116,108],6,True)
elif not sys.argv[1:]:
    last = None
    for cmd in range(630,635):
        if not capture(cmd):
            break
        last = cmd
    if last is not None:
        for _ in range(3):
            if not capture(last):
                break
else:
    raise SystemExit("unknown test")
get(638)

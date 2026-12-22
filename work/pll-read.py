import struct
import subprocess
import time

for ch in (1,6,13,6):
    subprocess.run(["./nexutil",f"-k{ch}/20"],check=True,timeout=2)
    time.sleep(.08)
    for _ in range(2):
        data=subprocess.check_output(["./nexutil","-g640","-l48","-r"],timeout=3)
        print(ch,*(f"{v:04x}" for v in struct.unpack("<24H",data)),flush=True)

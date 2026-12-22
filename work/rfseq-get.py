"""Single GET_VAR probe for candidate RFSEQ table 7 on wavepi. Never bring wlan0 up."""
from pathlib import Path
import base64
import struct
import sys
import subprocess

state = Path("/sys/class/net/wlan0/operstate")
tool = Path.home() / "wavescope/csi/nx/utilities/nexutil"


def get(payload):
    result = subprocess.run(["sudo", "-n", "timeout", "3", "./nexutil", "-g262",
                             "-l128", "-b", "-v" + base64.b64encode(payload).decode(), "-r"],
                            cwd=tool, stdout=subprocess.PIPE)
    print(payload.split(b"\0")[0], result.returncode, len(result.stdout))
    return result.stdout if result.returncode == 0 else b""


if state.read_text().strip() != "down":
    sys.exit("Expected wlan0 down")
if b"7.45.265" not in get(b"ver\0"):
    sys.exit("Control failed")
reply = get(b"phytable\0" + struct.pack("<III", 7, 0, 16))
if reply:
    print("Unverified reply prefix", reply[:16].hex())
else:
    print(get(b"bcmerrorstr\0").split(b"\0")[0])
print("wlan0", state.read_text().strip())

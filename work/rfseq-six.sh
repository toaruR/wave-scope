#!/bin/bash
set -euo pipefail
export PATH=$PATH:/usr/sbin LC_ALL=C
cd /opt/wavescope-csi
fw=${1:?}
file="$fw/brcm/brcmfmac43455-sdio.raspberrypi,4-model-b.bin"
test -f "$file"
sha256sum "$file"
path=/sys/module/firmware_class/parameters/path
test -z "$(cat "$path")"
version() { timeout 3 ./nexutil -V | sed -n 1p; }
check() { test "$(cat /sys/class/net/wlan0/operstate)" = down && nmcli -t -f DEVICE,STATE device | grep -qx wlan0:unmanaged; }
check || exit 1
[[ $(version) == *7.45.265* ]]
conf=/run/NetworkManager/conf.d/99-wavepi-rfseq.conf
test ! -e "$conf"
restore() {
    trap '' HUP INT TERM
    set +e
    echo > "$path"
    sleep 5
    if [[ $(version) == *7.45.189* ]]; then
        ip link set wlan0 down || exit 1
        modprobe -r brcmfmac_cyw || exit 1
        modprobe brcmfmac_cyw || exit 1
        sleep 3
    fi
    nmcli device set wlan0 managed no
    rm -f "$conf"
    nmcli general reload conf
    nmcli device set wlan0 managed no
    ip link set wlan0 down
    version
    nmcli device status
    check && [[ $(version) == *7.45.265* ]] || exit 1
}
trap restore EXIT
trap 'exit 1' HUP INT TERM
printf '[device-wavepi-rfseq]\nmatch-device=interface-name:wlan0\nmanaged=0\n' > "$conf"
nmcli general reload conf
modprobe -r brcmfmac_cyw
echo "$fw" > "$path"
modprobe brcmfmac_cyw
sleep 2
echo > "$path"
check || exit 1
version
[[ $(version) == *7.45.189* ]]
ip link set wlan0 up
iw dev wlan0 set power_save off
sleep 1
for i in 1 2 3; do
    for cmd in 636 631 632 633 634 635; do
    for attempt in 1 2 3; do
    if timeout 2 ./nexutil -g"$cmd" -l48 -r | python3 -c 'import sys,struct,base64
b=sys.stdin.buffer.read()
if len(b)!=48 or struct.unpack_from("<8H",b)!=(0x5253,1,7,16,0x30b,20,16,(0,16,32,112,128,144)[int(sys.argv[1])-631]): sys.exit("invalid snapshot "+sys.argv[1]+" "+b.hex())
print("snapshot",base64.b64encode(b).decode())' "$cmd"
    then break; fi
    [[ $(version) == *7.45.189* && $attempt != 3 ]] || exit 1
    done
    done
done
cat /sys/class/net/wlan0/statistics/tx_packets

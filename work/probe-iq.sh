#!/bin/bash
# wavepi only. Run as root over Ethernet with wlan0 disconnected.
set -eu
export LC_ALL=C
cd /opt/wavescope-csi
path=/sys/module/firmware_class/parameters/path
test -z "$(cat "$path")"
test "$(nmcli -g GENERAL.STATE device show wlan0 | cut -d' ' -f1)" = 30
test -f fw/brcm/brcmfmac43455-sdio.raspberrypi,4-model-b.bin
fw="$PWD/fw"
if [[ ${1:-} == --status || ${1:-} == --burst ]]; then
    fw=${2:?absolute path to diagnostic fw directory}
    [[ $fw == /* && -f "$fw/brcm/brcmfmac43455-sdio.raspberrypi,4-model-b.bin" ]]
fi
version() { timeout 3 ./nexutil -V | sed -n '1p'; }
probe() {
    version
    for key in ver sample_collect sample_data; do
        echo "$key"
        rc=0
        timeout 3 ./nexutil -g262 -l1024 -v"$key" -r > "$tmp" || rc=$?
        echo "status=$rc bytes=$(wc -c < "$tmp")"
        if [ "$key" = ver ]; then
            test -s "$tmp"
        elif [ -s "$tmp" ]; then
            cp "$tmp" "$tmp.$key"
            echo "unverified response: $tmp.$key"
        else
            timeout 3 ./nexutil -g262 -l64 -vbcmerrorstr -r | cut -d '' -f1
            echo
        fi
    done
}
tmp=$(mktemp)
trap 'rm -f "$tmp"' EXIT
[[ $(version) == *7.45.265* ]]
if [[ $fw == "$PWD/fw" ]]; then probe; fi
restore() {
    trap '' HUP INT TERM
    set +e
    echo > "$path"
    modprobe -r brcmfmac_cyw
    modprobe brcmfmac_cyw
    sleep 2
    nmcli device set wlan0 managed yes
    version
    nmcli device status
    rm -f "$tmp"
    [[ $(version) == *7.45.265* ]] || exit 1
}
trap restore EXIT
trap 'exit 1' HUP INT TERM
nmcli device set wlan0 managed no
modprobe -r brcmfmac_cyw
echo "$fw" > "$path"
modprobe brcmfmac_cyw
sleep 2
echo > "$path"
nmcli device set wlan0 managed no
ip link set wlan0 up
[[ $(version) == *7.45.189* ]]
if [[ ${1:-} == --burst ]]; then
    /usr/sbin/iw dev wlan0 set power_save off
    timeout 3 ./nexutil -s86 -i -v0
    if [[ ${3:-} == --band46 ]]; then
        timeout 3 ./nexutil -k44/20
    else
        timeout 3 ./nexutil -k6/20
    fi
    timeout 3 ./nexutil -m1
    timeout 3 ./nexutil -k
    if [[ ${3:-} == --beacons || ${3:-} == --band46 ]]; then
        timeout 55 python3 -I "$4" "${@:5}"
        exit
    fi
    timeout 3 ./nexutil -g611 -l16
    for tap in 612 613 614 615; do
    timeout 3 ./nexutil -g"$tap" -l800 -r > "$tmp"
    python3 -c 'import struct,sys,base64
b=open(sys.argv[1],"rb").read()
h=struct.unpack("<200I",b)
if h[0]!=0x31425149 or any(h[104:]): raise SystemExit("bad capture header or scratch")
print("header",*[hex(v) for v in h[:8]])
if h[1:3]!=(96,0) or h[6]!=0xafff or h[7]>=2048: raise SystemExit("capture or restore failed")
print("burst",base64.b64encode(b[32:416]).decode())' "$tmp"
    done
    timeout 3 ./nexutil -g611 -l16
elif [[ ${1:-} == --status ]]; then
    for n in 1 2 3; do
        timeout 3 ./nexutil -g611 -l16 -r > "$tmp"
        python3 -c 'import struct,sys
magic,version,*regs = struct.unpack("<8H",open(sys.argv[1],"rb").read())
if (magic,version) != (0x5149,1): raise SystemExit("unexpected status header")
print("ctrl start stop cur high cur_high", *(hex(v) for v in regs))' "$tmp"
        sleep 0.2
    done
else
    probe
fi

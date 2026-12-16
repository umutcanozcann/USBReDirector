#!/bin/sh
D=$(dirname "$0"); OUT=$D/mon; mkdir -p $OUT
for x in "$@"; do f=${x%@*}; r=${x#*@}; n=$(echo ${f}_${r}fps | tr ':' '_')
  timeout 7 cat /sys/kernel/debug/usb/usbmon/1u > /tmp/mon_$n.txt &
  sleep 0.5; FPS=$r python3 -I $D/v4l2_tara.py /dev/video0 $D/kareler4 5 $f | tail -1; wait
  cp /tmp/mon_$n.txt $OUT/; python3 -I $D/mon_ozet.py /tmp/mon_$n.txt | head -2
done

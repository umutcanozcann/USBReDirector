#!/bin/sh
# her bicim icin: usbmon 1u kaydi + 4 sn V4L2 cekim
D=$(dirname "$0"); OUT=$D/mon; mkdir -p $OUT
for f in "$@"; do
  n=$(echo $f | tr ':' '_')
  timeout 7 cat /sys/kernel/debug/usb/usbmon/1u > /tmp/mon_$n.txt &
  sleep 0.5
  python3 -I $D/v4l2_tara.py /dev/video0 $D/kareler3 4 $f | tail -1
  wait
  cp /tmp/mon_$n.txt $OUT/
  python3 -I $D/mon_ozet.py /tmp/mon_$n.txt
done

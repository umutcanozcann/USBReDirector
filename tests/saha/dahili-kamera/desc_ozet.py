# sysfs descriptors dosyasindan arayuz/alt ayar ve uc nokta wMaxPacketSize (mult bitleri dahil) dokumu
import sys
d = open(sys.argv[1], "rb").read()
i = 18; ifc = alt = None
while i < len(d):
    ln, typ = d[i], d[i + 1]
    if ln == 0: break
    if typ == 4: ifc, alt = d[i + 2], d[i + 3]
    if typ == 5:
        ep = d[i + 2]; attr = d[i + 3]; mps = d[i + 4] | d[i + 5] << 8; iv = d[i + 6]
        print(f"arayuz {ifc} alt {alt} ep 0x{ep:02x} attr 0x{attr:02x} wMaxPacketSize 0x{mps:04x} = {(mps >> 11 & 3) + 1} x {mps & 0x7ff} bInterval {iv}")
    i += ln

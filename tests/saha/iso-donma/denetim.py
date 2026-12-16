# Kayıttaki denetim (ep 0) isteklerinin kurulum paketini ve yanıt verisini çözer
import struct, sys
sys.argv = ["usbip_coz.py", sys.argv[1]] + sys.argv[2:]
src = open("usbip_coz.py", encoding="utf-8").read()
src = src.replace('olaylar.append((a.t, "submit", dict(seq=seq, ep=ep, dir=dirn, npk=npk if iso else 0, blen=blen, sframe=sframe, flags=flags)))',
                  'olaylar.append((a.t, "submit", dict(seq=seq, ep=ep, dir=dirn, npk=npk if iso else 0, blen=blen, sframe=sframe, flags=flags, setup=h[40:48])))')
src = src.replace('data = b.oku(alen) if (dirn == 1 and alen) else b""', 'data = b.oku(alen) if (dirn == 1 and alen) else b""\n        _veri[seq] = data')
src = src.split("olaylar.sort(")[0]
g = {"_veri": {}}
import io, contextlib
exec(compile(src, "coz", "exec"), g)
olaylar, veri = g["olaylar"], g["_veri"]; olaylar.sort(key=lambda e: e[0]); t0 = olaylar[0][0]
alt, ust = float(sys.argv[2]), float(sys.argv[3])
ISTEK = {0x01: "SET_CUR", 0x81: "GET_CUR", 0x82: "GET_MIN", 0x83: "GET_MAX", 0x84: "GET_RES", 0x86: "GET_INFO", 0x87: "GET_DEF", 0x0B: "SET_INTERFACE", 0x06: "GET_DESCRIPTOR", 0x09: "SET_CONFIGURATION", 0x00: "GET_STATUS", 0x01+0x100: "?"}
for ts, tur, d in olaylar:
    if tur == "submit" and not d["npk"] and d["ep"] == 0 and alt <= ts - t0 <= ust:
        bm, br, wv, wi, wl = struct.unpack("<BBHHH", d["setup"])
        ad = ISTEK.get(br, hex(br))
        if bm & 0x60 == 0 and br == 0x0B: ad = "SET_INTERFACE"
        hedef = {0: "aygit", 1: "arayuz", 2: "uc nokta"}.get(bm & 0x1F, "?")
        cs, birim, arayuz = wv >> 8, wi >> 8, wi & 0xFF
        v = veri.get(d["seq"], b"")
        print(f"{ts-t0:8.3f} {ad:14s} bm={bm:#04x} {hedef:7s} wValue={wv:#06x} (CS {cs}) wIndex={wi:#06x} (birim {birim}, arayuz {arayuz}) len={wl}  yanit={v.hex()}")

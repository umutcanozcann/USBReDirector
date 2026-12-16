# usbip_tap.py kaydını çözer: USB/IP iletilerini ayrıştırır, saniye saniye ISO istatistiği basar.
#   python -I usbip_coz.py kayit.bin [ozet.json]
# Yön 0: alıcı (usbip-win2) -> gönderen (usbipd-win): OP_REQ_IMPORT, CMD_SUBMIT, CMD_UNLINK
# Yön 1: gönderen -> alıcı: OP_REP_IMPORT, RET_SUBMIT, RET_UNLINK
import json, struct, sys
from collections import Counter, defaultdict

kayit = sys.argv[1]
parcalar = [[], []]  # yön başına (zaman, bayt)
with open(kayit, "rb") as f:
    while True:
        h = f.read(13)
        if len(h) < 13:
            break
        ts, yon, n = struct.unpack("<dBI", h)
        parcalar[yon].append((ts, f.read(n)))
# Vekile sonradan açılan kısa bağlantıların (ör. ikinci OP_REQ_IMPORT denemesi ve yanıtı) parçaları ana akışa karışır;
# ilk parça dışındaki OP_ (0x0111 ile başlayan) iletileri ayıkla.
for yon in (0, 1):
    parcalar[yon] = parcalar[yon][:1] + [p for p in parcalar[yon][1:] if not (p[1][:2] == b"\x01\x11" and len(p[1]) in (8, 40, 320))]


class Akis:
    """Bir yönün baytlarını sırayla verir; her baytın geldiği zamanı izler."""
    def __init__(self, ps):
        self.ps, self.i, self.o, self.t = ps, 0, 0, 0.0

    def oku(self, n):
        out = bytearray()
        while len(out) < n:
            if self.i >= len(self.ps):
                return None
            ts, b = self.ps[self.i]
            al = b[self.o:self.o + n - len(out)]
            out += al; self.o += len(al); self.t = ts
            if self.o >= len(b):
                self.i += 1; self.o = 0
        return bytes(out)


SUBMIT, UNLINK, RSUBMIT, RUNLINK = 1, 2, 3, 4
istek = {}            # seqnum -> (zaman, yön, ep, paket sayısı, uzunluk)
olaylar = []          # (zaman, tür, bilgi)

# Yön 0
a = Akis(parcalar[0])
op = a.oku(40)  # OP_REQ_IMPORT
while True:
    h = a.oku(48)
    if h is None:
        break
    cmd, seq, devid, dirn, ep = struct.unpack(">IIIII", h[:20])
    if cmd == SUBMIT:
        flags, blen, sframe, npk, interval = struct.unpack(">IIiII", h[20:40])
        if dirn == 0 and blen:
            a.oku(blen)
        iso = npk not in (0, 0xFFFFFFFF)
        if iso:
            a.oku(npk * 16)
        istek[seq] = (a.t, dirn, ep, npk if iso else 0, blen)
        olaylar.append((a.t, "submit", dict(seq=seq, ep=ep, dir=dirn, npk=npk if iso else 0, blen=blen, sframe=sframe, flags=flags)))
    elif cmd == UNLINK:
        (useq,) = struct.unpack(">I", h[20:24])
        olaylar.append((a.t, "unlink", dict(seq=seq, hedef=useq)))
    else:
        olaylar.append((a.t, "bilinmeyen0", dict(cmd=cmd))); break

# Yön 1
b = Akis(parcalar[1])
rep = b.oku(8)
if rep and struct.unpack(">HHI", rep)[2] == 0:
    b.oku(312)
while True:
    h = b.oku(48)
    if h is None:
        break
    cmd, seq = struct.unpack(">II", h[:8])
    if cmd == RSUBMIT:
        status, alen, sframe, npk, errc = struct.unpack(">iIiIi", h[20:40])
        q = istek.get(seq)
        dirn = q[1] if q else 1
        data = b.oku(alen) if (dirn == 1 and alen) else b""
        iso = npk not in (0, 0xFFFFFFFF) and q is not None and q[3] > 0
        pk = []
        if iso:
            d = b.oku(npk * 16)
            off = 0
            for i in range(npk):
                o, ln, al, st = struct.unpack(">IIIi", d[i * 16:i * 16 + 16])
                p = data[off:off + al]; off += al
                pk.append((st, al, p[0] if al else None, p[1] if al > 1 else None))
        olaylar.append((b.t, "ret", dict(seq=seq, status=status, alen=alen, npk=npk if iso else 0, errc=errc, sframe=sframe,
                                         ep=q[2] if q else None, gecikme=(b.t - q[0]) if q else None, pk=pk)))
    elif cmd == RUNLINK:
        (st,) = struct.unpack(">i", h[20:24])
        olaylar.append((b.t, "ret_unlink", dict(seq=seq, status=st)))
    else:
        olaylar.append((b.t, "bilinmeyen1", dict(cmd=cmd))); break

olaylar.sort(key=lambda e: e[0])
if not olaylar:
    print("ileti yok"); sys.exit()
t0 = olaylar[0][0]
sn = defaultdict(lambda: dict(sub=0, ret=0, unl=0, rul=0, gec=[], urb_st=Counter(), pk_st=Counter(), veri=0, bos=0, basl=0, err=0, eof=0, fid=set(), diger=0))
acik = 0; acik_son = {}
for ts, tur, d in olaylar:
    s = sn[int(ts - t0)]
    if tur == "submit":
        if d["npk"]:
            s["sub"] += 1; acik += 1
        else:
            s["diger"] += 1
    elif tur == "unlink":
        s["unl"] += 1
    elif tur == "ret_unlink":
        s["rul"] += 1
    elif tur == "ret" and d["npk"]:
        s["ret"] += 1; acik -= 1
        if d["gecikme"] is not None:
            s["gec"].append(d["gecikme"] * 1000)
        s["urb_st"][d["status"]] += 1
        for st, al, hl, fl in d["pk"]:
            s["pk_st"][st] += 1
            if al == 0:
                s["bos"] += 1
            elif hl is not None and al <= hl:
                s["basl"] += 1
            else:
                s["veri"] += al - (hl or 0)
            if fl is not None:
                if fl & 0x40: s["err"] += 1
                if fl & 0x02: s["eof"] += 1
                s["fid"].add(fl & 1)
    elif tur == "ret":
        pass
    acik_son[int(ts - t0)] = acik

print("sn  sub  ret acik gecikme_ms(med/max)  urb_durum           paket_durum         bos  baslik  veri_KB  ERR  EOF unl/rul")
ozet = []
for k in sorted(sn):
    s = sn[k]; g = sorted(s["gec"])
    med = g[len(g) // 2] if g else 0; mx = g[-1] if g else 0
    print(f"{k:3d} {s['sub']:4d} {s['ret']:4d} {acik_son.get(k, 0):4d} {med:7.1f}/{mx:7.1f}  {dict(s['urb_st'])!s:18.18} {dict(s['pk_st'])!s:18.18} {s['bos']:5d} {s['basl']:6d} {s['veri']/1024:8.1f} {s['err']:4d} {s['eof']:4d} {s['unl']}/{s['rul']}")
    ozet.append(dict(sn=k, sub=s["sub"], ret=s["ret"], acik=acik_son.get(k, 0), gec_med=round(med, 1), gec_max=round(mx, 1),
                     urb_st={str(a): b for a, b in s["urb_st"].items()}, pk_st={str(a): b for a, b in s["pk_st"].items()},
                     bos=s["bos"], baslik=s["basl"], veri_kb=round(s["veri"] / 1024, 1), err=s["err"], eof=s["eof"], unl=s["unl"], rul=s["rul"]))
if len(sys.argv) > 2:
    json.dump(ozet, open(sys.argv[2], "w", encoding="utf-8"), ensure_ascii=False, indent=0)
# Bir ISO isteğinin ayrıntısı (ilk ve son)
isos = [d for t, tur, d in olaylar if tur == "submit" and d["npk"]]
if isos:
    print("ilk ISO submit:", {k: v for k, v in isos[0].items()}, " son:", {k: v for k, v in isos[-1].items()})

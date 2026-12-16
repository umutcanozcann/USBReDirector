# Kayıttaki alıcıya giden ISO yanıtlarından saniye saniye tam / yarım kare ve FID hatası sayar
# (yalnız başlıklı dolgu paketleri yok sayılır; IsoBuffer testindeki denetleyiciyle aynı kural)
import runpy, sys, io, contextlib, struct
from collections import defaultdict
sys.argv = ["usbip_coz.py", sys.argv[1]]
code = open("usbip_coz.py", encoding="utf-8").read().split("olaylar.sort(")[0]
code = code.replace('olaylar.append((b.t, "ret", dict(', '_ham.append((b.t, iso, data, d if iso else b"", npk)) if True else None\n        olaylar.append((b.t, "ret", dict(')
g = {"_ham": []}
with contextlib.redirect_stdout(io.StringIO()):
    exec(compile(code, "coz", "exec"), g)
ham = sorted([h for h in g["_ham"] if h[1]], key=lambda h: h[0])
t0 = ham[0][0]
sn = defaultdict(lambda: [0, 0, 0])
icinde = False; temiz = True; fid = -1; son = -1
for ts, iso, data, desc, npk in ham:
    k = int(ts - t0); pos = 0
    for i in range(npk):
        a = struct.unpack(">I", desc[i*16+8:i*16+12])[0]
        if a >= 2:
            hl, fl = data[pos], data[pos+1]; fi = fl & 1; eof = fl & 2
            if a > hl or eof:
                if not icinde:
                    if fi == son: sn[k][2] += 1
                    icinde = True; fid = fi
                elif fi != fid: sn[k][1] += 1; temiz = False; fid = fi
                if eof:
                    sn[k][0 if temiz else 1] += 1; icinde = False; temiz = True; son = fi
        pos += a
tam = sum(v[0] for v in sn.values()); yarim = sum(v[1] for v in sn.values()); fh = sum(v[2] for v in sn.values())
print(f"tam kare {tam}, yarim/bozuk {yarim}, FID hatasi {fh}, sure {len(sn)} sn")
print("saniye basina tam kare:", " ".join(str(sn[k][0]) for k in sorted(sn)))

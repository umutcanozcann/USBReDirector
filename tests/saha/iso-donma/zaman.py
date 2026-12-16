# Alıcıya giden ISO yanıtlarında start_frame dizisi, varış aralıkları ve UVC PTS/SCR'yi özetler
import sys, io, contextlib, struct, statistics
sys.argv = ["usbip_coz.py", sys.argv[1]]
code = open("usbip_coz.py", encoding="utf-8").read().split("olaylar.sort(")[0]
code = code.replace('olaylar.append((b.t, "ret", dict(', '_ham.append((b.t, iso, data, d if iso else b"", npk, sframe, status)) if True else None\n        olaylar.append((b.t, "ret", dict(')
g = {"_ham": []}
with contextlib.redirect_stdout(io.StringIO()):
    exec(compile(code, "coz", "exec"), g)
ham = sorted([h for h in g["_ham"] if h[1]], key=lambda h: h[0])
sf = [h[5] for h in ham]
d = [b - a for a, b in zip(sf, sf[1:])]
from collections import Counter
print("RET sayisi", len(ham), "| start_frame ilk 5:", sf[:5])
print("start_frame farklari (en sik 6):", Counter(d).most_common(6))
gel = [ (b[0]-a[0])*1000 for a, b in zip(ham, ham[1:])]
print("varis araligi ms: medyan %.1f, p90 %.1f, max %.0f" % (statistics.median(gel), sorted(gel)[int(len(gel)*.9)], max(gel)))
# UVC PTS (başlık bit 0x04 varsa bayt 2..5) ve SCR (0x08: 6..11): ilk veri paketlerinden örnek
pts = []
for ts, iso, data, desc, npk, sfr, st in ham[:400]:
    pos = 0
    for i in range(npk):
        a = struct.unpack(">I", desc[i*16+8:i*16+12])[0]
        if a >= 12 and data[pos] >= 12 and data[pos+1] & 0x04:
            pts.append((ts, struct.unpack("<I", data[pos+2:pos+6])[0], data[pos+1]))
            break
        pos += a
print("PTS ornekleri (zaman, pts, bayrak):", [(round(t - ham[0][0], 3), p, hex(f)) for t, p, f in pts[:6]])

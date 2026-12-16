# Veri taşıyan ilk paketlerden kare başına PTS ve SCR (STC + SOF) değerlerini ve varış zamanını listeler
import sys, io, contextlib, struct
sys.argv = ["usbip_coz.py", sys.argv[1]]
code = open("usbip_coz.py", encoding="utf-8").read().split("olaylar.sort(")[0]
code = code.replace('olaylar.append((b.t, "ret", dict(', '_ham.append((b.t, iso, data, d if iso else b"", npk)) if True else None\n        olaylar.append((b.t, "ret", dict(')
g = {"_ham": []}
with contextlib.redirect_stdout(io.StringIO()):
    exec(compile(code, "coz", "exec"), g)
ham = sorted([h for h in g["_ham"] if h[1]], key=lambda h: h[0])
t0 = ham[0][0]; son_fid = None; satir = []
for ts, iso, data, desc, npk in ham:
    pos = 0
    for i in range(npk):
        a = struct.unpack(">I", desc[i*16+8:i*16+12])[0]
        if a > 12 and data[pos] == 12:
            fl = data[pos+1]; fid = fl & 1
            if fid != son_fid:
                pts = struct.unpack("<I", data[pos+2:pos+6])[0]; stc = struct.unpack("<I", data[pos+6:pos+10])[0]; sof = struct.unpack("<H", data[pos+10:pos+12])[0] & 0x7FF
                satir.append((ts - t0, pts, stc, sof)); son_fid = fid
        pos += a
print("kare basi (varis sn, PTS, STC, SOF) ilk 8:")
for s in satir[:8]: print("  %.3f  %10d  %10d  %4d" % s)
if len(satir) > 2:
    import statistics
    dp = [b[1]-a[1] for a, b in zip(satir, satir[1:])]; dt = [(b[0]-a[0])*1000 for a, b in zip(satir, satir[1:])]
    print("PTS farki medyan", statistics.median(dp), "| varis farki ms medyan %.1f max %.0f" % (statistics.median(dt), max(dt)))
    # PTS'den hesaplanan zaman ile varış zamanı arasındaki kayma (ilk kareye göre), PTS saat hızı = PTS farkı / 33.3 ms
    hz = statistics.median(dp) / (1/30)
    kay = [ (s[0] - satir[0][0]) - (s[1] - satir[0][1]) / hz for s in satir ]
    print("PTS saati ~%.0f Hz | varis - PTS kaymasi: min %.2f sn, max %.2f sn, son %.2f sn" % (hz, min(kay), max(kay), kay[-1]))

# usbmon 1u: ISO IN 0x81 tamamlanmalari - aralik, paket durum ve uzunluk dagilimi
import sys, collections, statistics
tot = []; C = []; pst = collections.Counter(); plen = collections.Counter(); npk = collections.Counter(); hdr = collections.Counter()
for line in open(sys.argv[1], errors="replace"):
    f = line.split()
    if len(f) < 6 or f[2] != "C" or not f[3].startswith("Zi:") or not f[3].endswith(":1"): continue
    C.append(int(f[1])); n = int(f[5]); npk[n] += 1; tot.append(int([t for t in f[6:] if ":" not in t][0]))
    for tok in f[6:6 + n]:
        a = tok.split(":")
        if len(a) != 3: break
        pst[int(a[0])] += 1; plen[int(a[2])] += 1
    tl = [t for t in f[6:] if ":" not in t][:1]
    if tl: plen["URB_toplam_" + tl[0]] += 0
    if "=" in f:
        h = f[f.index("=") + 1]; hdr[h[:4]] += 1
gaps = [(b - a) / 1000 for a, b in zip(C, C[1:])]
print(f"  URB tamamlanan {len(C)}, paket/URB {dict(npk)}, ardisik tamamlanma araligi ms medyan {statistics.median(gaps):.2f} min {min(gaps):.2f} max {max(gaps):.2f}" if gaps else "  URB yok")
print(f"  URB basina gelen bayt ort {sum(tot)/max(1,len(tot)):.0f} max {max(tot) if tot else 0}; ilk 5 paket:")
print("  paket durum", dict(pst)); print("  paket uzunluk", plen.most_common(8)); print("  ilk paket baslik bayt", hdr.most_common(5))

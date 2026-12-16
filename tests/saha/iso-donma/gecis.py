# usbip_coz.py ile aynı ayrıştırma; ERR'nin başladığı ana yakın her ISO yanıtını ve ISO dışı istekleri listeler
import runpy, sys
sys.argv = ["usbip_coz.py", sys.argv[1]]
import io, contextlib
buf = io.StringIO()
with contextlib.redirect_stdout(buf):
    g = runpy.run_path("usbip_coz.py", run_name="__main__")
olaylar = g["olaylar"]; t0 = olaylar[0][0]
ilk_err = None
for ts, tur, d in olaylar:
    if tur == "ret" and d["npk"] and any(fl is not None and fl & 0x40 for st, al, hl, fl in d["pk"]):
        ilk_err = ts; break
print("ilk ERR:", round(ilk_err - t0, 3))
print("--- ISO disi istekler (tum kayit)")
for ts, tur, d in olaylar:
    if tur == "submit" and not d["npk"]:
        print(f"{ts-t0:8.3f} submit ep={d['ep']} dir={d['dir']} blen={d['blen']}")
    elif tur in ("unlink", "ret_unlink"):
        print(f"{ts-t0:8.3f} {tur} {d}")
print("--- ilk ERR'den 1,5 sn once ile 0,5 sn sonrasi, ISO yanitlari")
print(" zaman    seq  gecikme  sframe  veri_paket  ERR  EOF  bayt")
for ts, tur, d in olaylar:
    if tur == "ret" and d["npk"] and ilk_err - 1.5 <= ts <= ilk_err + 0.5:
        veri = sum(1 for st, al, hl, fl in d["pk"] if hl is not None and al > hl)
        err = sum(1 for st, al, hl, fl in d["pk"] if fl is not None and fl & 0x40)
        eof = sum(1 for st, al, hl, fl in d["pk"] if fl is not None and fl & 0x02)
        print(f"{ts-t0:8.3f} {d['seq']:5d} {d['gecikme']*1000:7.1f} {d['sframe']:7d} {veri:6d} {err:9d} {eof:4d} {d['alen']:6d}")
print("--- son 5 ISO yaniti")
r = [(ts, d) for ts, tur, d in olaylar if tur == "ret" and d["npk"]]
for ts, d in r[-5:]:
    err = sum(1 for st, al, hl, fl in d["pk"] if fl is not None and fl & 0x40)
    print(f"{ts-t0:8.3f} seq={d['seq']} ERR={err}/{d['npk']} bayt={d['alen']}")
s = [d for ts, tur, d in olaylar if tur == "submit" and d["npk"]]
print("--- ISO submit flags/sframe ornekleri:", [(x["flags"], x["sframe"], x["npk"], x["blen"]) for x in s[:3]], "...", [(x["flags"], x["sframe"]) for x in s[-2:]])

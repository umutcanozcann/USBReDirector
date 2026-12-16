# Saha (mobil hat) kamera testi: MSMF ya da DSHOW (2. arguman "dshow") ile 640x480 ve 1920x1080 MJPG, her biri 15 sn; fps, ilk kare suresi, ornek kare
import cv2, time, sys, io, json, os
sys.stdout = io.TextIOWrapper(sys.stdout.buffer, encoding='utf-8')
out = sys.argv[1]; res = []
BACKEND = cv2.CAP_DSHOW if (len(sys.argv) > 2 and sys.argv[2] == "dshow") else cv2.CAP_MSMF
for (w, h, fcc) in [(640, 480, None), (1920, 1080, "MJPG")]:
    t0 = time.time(); cap = cv2.VideoCapture(0, BACKEND)
    if not cap.isOpened(): print(w, h, "ACILAMADI"); res.append(dict(istenen=f"{w}x{h}", acildi=False)); continue
    if fcc: cap.set(cv2.CAP_PROP_FOURCC, cv2.VideoWriter_fourcc(*fcc))
    cap.set(cv2.CAP_PROP_FRAME_WIDTH, w); cap.set(cv2.CAP_PROP_FRAME_HEIGHT, h)
    ok, fr = cap.read(); ilk = time.time() - t0
    n = bos = 0; last = None; t1 = time.time(); gaps = []; tp = t1
    while time.time() - t1 < 15:
        ok, fr = cap.read()
        if not ok or fr is None: bos += 1; continue
        now = time.time(); gaps.append(now - tp); tp = now; n += 1; last = fr
    dt = time.time() - t1
    r = dict(istenen=f"{w}x{h}{'/'+fcc if fcc else ''}", ilk_kare_sn=round(ilk, 1), kare=n, basarisiz=bos, fps=round(n/dt, 1),
             en_uzun_bosluk_ms=round(max(gaps)*1000) if gaps else None)
    if last is not None:
        r["gercek"] = f"{last.shape[1]}x{last.shape[0]}"; p = os.path.join(out, f"saha_{w}x{h}.jpg"); cv2.imwrite(p, last); r["kare_dosya"] = p
    cap.release(); res.append(r); print(json.dumps(r, ensure_ascii=False))
json.dump(res, open(os.path.join(out, "kamera_saha.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)

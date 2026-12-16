# OpenCV DirectShow tarama: MJPG/YUY2 x boyut, her biri N sn; fps, parlaklik (gri ortalama), kare dosyasi
import cv2, time, sys, io, json, os
sys.stdout = io.TextIOWrapper(sys.stdout.buffer, encoding='utf-8')
out = sys.argv[1]; SURE = float(sys.argv[2]) if len(sys.argv) > 2 else 6; idx = int(sys.argv[3]) if len(sys.argv) > 3 else 0
os.makedirs(out, exist_ok=True); res = []
BOY = [(160,120),(176,144),(320,240),(352,288),(640,360),(640,480),(1280,720)]
for fcc in ("MJPG", "YUY2"):
    for (w, h) in BOY:
        cap = cv2.VideoCapture(idx, cv2.CAP_DSHOW)
        if not cap.isOpened(): print(fcc, w, h, "ACILAMADI", flush=True); continue
        cap.set(cv2.CAP_PROP_FRAME_WIDTH, w); cap.set(cv2.CAP_PROP_FRAME_HEIGHT, h); cap.set(cv2.CAP_PROP_FOURCC, cv2.VideoWriter_fourcc(*fcc))  # sira onemli: once boyut
        t0 = time.time(); n = bos = 0; last = None; ilk = None
        while time.time() - t0 < SURE:
            ok, fr = cap.read()
            if not ok or fr is None: bos += 1; continue
            if ilk is None: ilk = time.time() - t0
            n += 1; last = fr
        dt = time.time() - t0
        g = int(cap.get(cv2.CAP_PROP_FOURCC)); gf = "".join(chr((g >> 8*i) & 255) for i in range(4))
        r = dict(bicim=fcc, istenen=f"{w}x{h}", gercek_bicim=gf, kare=n, basarisiz=bos, fps=round(n/dt, 1), ilk_kare_sn=round(ilk, 1) if ilk else None)
        if last is not None:
            r["gercek"] = f"{last.shape[1]}x{last.shape[0]}"; r["parlaklik"] = round(float(cv2.cvtColor(last, cv2.COLOR_BGR2GRAY).mean()), 1)
            p = os.path.join(out, f"{fcc}_{w}x{h}.jpg"); cv2.imwrite(p, last); r["dosya"] = p
        cap.release(); res.append(r); print(json.dumps(r, ensure_ascii=False), flush=True)
json.dump(res, open(os.path.join(out, "sonuc.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)

# Uzak C920'den kare yakalama testi: her backend/cozunurluk icin N kare, fps, ortalama parlaklik, ornek kare kaydi
import cv2, time, sys, io, json, os
sys.stdout = io.TextIOWrapper(sys.stdout.buffer, encoding='utf-8')
out_dir = sys.argv[1]
results = []
for be_name, be in [("MSMF", cv2.CAP_MSMF), ("DSHOW", cv2.CAP_DSHOW)]:
    for (w, h, fourcc) in [(640, 480, None), (1280, 720, "MJPG"), (1920, 1080, "MJPG")]:
        t0 = time.time()
        cap = cv2.VideoCapture(0, be)
        if not cap.isOpened():
            results.append(dict(backend=be_name, istenen=f"{w}x{h}", acildi=False)); print(be_name, w, h, "ACILAMADI"); continue
        if fourcc: cap.set(cv2.CAP_PROP_FOURCC, cv2.VideoWriter_fourcc(*fourcc))
        cap.set(cv2.CAP_PROP_FRAME_WIDTH, w); cap.set(cv2.CAP_PROP_FRAME_HEIGHT, h)
        ok, frame = cap.read(); ilk = time.time() - t0
        n, bos, t1 = 0, 0, time.time()
        last = None
        while time.time() - t1 < 6:
            ok, frame = cap.read()
            if not ok or frame is None: bos += 1; continue
            n += 1; last = frame
        dt = time.time() - t1
        r = dict(backend=be_name, istenen=f"{w}x{h}{'/'+fourcc if fourcc else ''}", acildi=True, ilk_kare_sn=round(ilk, 2),
                 kare=n, basarisiz_okuma=bos, fps=round(n/dt, 1))
        if last is not None:
            r["gercek"] = f"{last.shape[1]}x{last.shape[0]}"; r["ort_parlaklik"] = round(float(last.mean()), 1)
            p = os.path.join(out_dir, f"kare_{be_name}_{w}x{h}.jpg"); cv2.imwrite(p, last); r["kare_dosya"] = p
        cap.release(); results.append(r); print(json.dumps(r, ensure_ascii=False))
json.dump(results, open(os.path.join(out_dir, "kamera_sonuc.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)

# Saf Python V4L2 mmap tarama: her bicim/boyutta N sn kare, fps, parlaklik (YUYV), kare dosyasi, bAlternateSetting
import fcntl, mmap, os, struct, sys, time, json, glob, select
dev, out, SURE = sys.argv[1], sys.argv[2], float(sys.argv[3]) if len(sys.argv) > 3 else 8
os.makedirs(out, exist_ok=True)
def IOC(d, nr, size): return (d << 30) | (size << 16) | (ord('V') << 8) | nr
RW = 3; W = 1
S_FMT = IOC(RW, 5, 208); REQBUFS = IOC(RW, 8, 20); QUERYBUF = IOC(RW, 9, 88)
QBUF = IOC(RW, 15, 88); DQBUF = IOC(RW, 17, 88); STREAMON = IOC(W, 18, 4); STREAMOFF = IOC(W, 19, 4)
ENUM_FMT = IOC(RW, 2, 64); S_PARM = IOC(RW, 22, 204); ENUM_FS = IOC(RW, 74, 44)
CAP = 1; MMAP = 1
def fourcc(s): return struct.unpack("<I", s.encode())[0]
def alt_setting():
    r = {}
    for p in glob.glob("/sys/bus/usb/devices/*:1.*/bAlternateSetting"):
        ifc = os.path.dirname(p)
        try:
            if open(ifc + "/bInterfaceClass").read().strip() == "0e" and open(ifc + "/bInterfaceSubClass").read().strip() == "02":
                r[os.path.basename(ifc)] = open(p).read().strip()
        except OSError: pass
    return r
fd = os.open(dev, os.O_RDWR)
sizes = []
for fmt in ("MJPG", "YUYV"):
    i = 0
    while True:
        b = bytearray(struct.pack("<III", i, fourcc(fmt), 0) + b"\0" * 32)
        try: fcntl.ioctl(fd, ENUM_FS, b)
        except OSError: break
        _, _, typ, w, h = struct.unpack("<IIIII", b[:20])
        if typ == 1: sizes.append((fmt, w, h))
        i += 1
if len(sys.argv) > 4: sizes = [z for z in sizes if f"{z[0]}:{z[1]}x{z[2]}" in sys.argv[4].split(",")]
print("boyutlar", sizes, flush=True)
res = []
for fmt, w, h in sizes:
    f = bytearray(208); struct.pack_into("<I", f, 0, CAP); struct.pack_into("<IIII", f, 8, w, h, fourcc(fmt), 1)
    fcntl.ioctl(fd, S_FMT, f)
    FPS = int(os.environ.get("FPS", "0")); gfps = None
    if FPS:
        pr = bytearray(204); struct.pack_into("<I", pr, 0, CAP); struct.pack_into("<II", pr, 12, 1, FPS)
        fcntl.ioctl(fd, S_PARM, pr); n_, d_ = struct.unpack_from("<II", pr, 12); gfps = round(d_ / n_, 2)
    gw, gh, gpf = struct.unpack_from("<III", f, 8); sizeimage = struct.unpack_from("<I", f, 28)[0]
    rq = bytearray(struct.pack("<IIII", 4, CAP, MMAP, 0) + b"\0" * 4); fcntl.ioctl(fd, REQBUFS, rq)
    n = struct.unpack_from("<I", rq, 0)[0]; maps = []
    for i in range(n):
        bb = bytearray(88); struct.pack_into("<II", bb, 0, i, CAP); struct.pack_into("<I", bb, 60, MMAP)
        fcntl.ioctl(fd, QUERYBUF, bb)
        off = struct.unpack_from("<I", bb, 64)[0]; ln = struct.unpack_from("<I", bb, 72)[0]
        maps.append(mmap.mmap(fd, ln, mmap.MAP_SHARED, mmap.PROT_READ | mmap.PROT_WRITE, offset=off))
        fcntl.ioctl(fd, QBUF, bb)
    fcntl.ioctl(fd, STREAMON, struct.pack("<I", CAP))
    t0 = time.time(); ilk = None; kare = hata = 0; son = None; parl = []; boyut = []; alt = None; tp = None; bosluk = 0
    while time.time() - t0 < SURE:
        r, _, _ = select.select([fd], [], [], 2)
        if not r: continue
        bb = bytearray(88); struct.pack_into("<I", bb, 4, CAP); struct.pack_into("<I", bb, 60, MMAP)
        fcntl.ioctl(fd, DQBUF, bb)
        idx, _, used, flags = struct.unpack_from("<IIII", bb, 0)
        now = time.time()
        if ilk is None: ilk = now - t0
        if tp is not None: bosluk = max(bosluk, now - tp)
        tp = now
        if flags & 0x40: hata += 1
        else:
            kare += 1; data = maps[idx][:used]; son = data; boyut.append(used)
            if gpf == fourcc("YUYV"): parl.append(sum(data[0::32]) / max(1, len(data[0::32])))
        if alt is None: alt = alt_setting()
        fcntl.ioctl(fd, QBUF, bb)
    dt = time.time() - t0
    fcntl.ioctl(fd, STREAMOFF, struct.pack("<I", CAP))
    for m in maps: m.close()
    fcntl.ioctl(fd, REQBUFS, bytearray(struct.pack("<IIII", 0, CAP, MMAP, 0) + b"\0" * 4))
    ad = f"{fmt}_{gw}x{gh}" + (f"_{FPS}fps" if FPS else "")
    r = dict(istenen_fps=FPS or None, verilen_fps=gfps, bicim=fmt, istenen=f"{w}x{h}", gercek=f"{gw}x{gh}", kare=kare, hatali=hata, fps=round(kare / dt, 1),
             ilk_kare_sn=round(ilk, 2) if ilk is not None else None, en_uzun_bosluk_ms=round(bosluk * 1000),
             ort_bayt=round(sum(boyut) / len(boyut)) if boyut else 0, sizeimage=sizeimage, alt=alt)
    if parl: r["parlaklik_Y"] = round(sum(parl[-5:]) / len(parl[-5:]), 1)
    if son is not None:
        p = os.path.join(out, ad + (".jpg" if fmt == "MJPG" else ".yuyv")); open(p, "wb").write(son); r["dosya"] = p
    res.append(r); print(json.dumps(r, ensure_ascii=False), flush=True)
json.dump(res, open(os.path.join(out, "sonuc.json"), "w"), ensure_ascii=False, indent=1)

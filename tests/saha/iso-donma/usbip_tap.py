# USB/IP kayıt vekili: usbip-win2 (127.0.0.1:DINLE) <-> tünelin yerel ucu (127.0.0.1:HEDEF)
# arasındaki ham baytları zaman damgasıyla dosyaya yazar. Çözümleme ayrı: usbip_coz.py
#   python -I usbip_tap.py 3241 3240 kayit.bin [sure_sn] [bekletme]
# bekletme: "40:500,80:500" = vekil başladıktan 40. ve 80. saniyede alıcı->gönderen yönünü 500 ms bekletir
#   (gönderene yeni ISO isteği gitmez; kameranın tamponu taşar). Deney içindir.
# Kayıt biçimi: her parça için <d (zaman) B (yön: 0 = alıcı->gönderen, 1 = gönderen->alıcı) I (uzunluk)> + veri
import asyncio, struct, sys, time

DINLE, HEDEF, DOSYA = int(sys.argv[1]), int(sys.argv[2]), sys.argv[3]
SURE = float(sys.argv[4]) if len(sys.argv) > 4 else 0
BEKLETME = [tuple(float(x) for x in p.split(":")) for p in sys.argv[5].split(",")] if len(sys.argv) > 5 else []
BASLA = time.time()


async def bekletme_gerekirse(yon):
    if yon != 0:
        return
    for an, ms in BEKLETME:
        gecen = time.time() - BASLA
        if an <= gecen < an + ms / 1000:
            await asyncio.sleep(an + ms / 1000 - gecen)
out = open(DOSYA, "wb")
toplam = [0, 0]


async def pipe(r, w, yon):
    try:
        while True:
            b = await r.read(262144)
            if not b:
                break
            await bekletme_gerekirse(yon)
            out.write(struct.pack("<dBI", time.time(), yon, len(b)) + b)
            toplam[yon] += len(b)
            w.write(b)
            await w.drain()
    except (ConnectionError, OSError):
        pass
    finally:
        try:
            w.close()
        except Exception:
            pass


async def handle(cr, cw):
    sr, sw = await asyncio.open_connection("127.0.0.1", HEDEF)
    print(f"{time.strftime('%H:%M:%S')} baglanti", flush=True)
    await asyncio.gather(pipe(cr, sw, 0), pipe(sr, cw, 1))
    print(f"{time.strftime('%H:%M:%S')} baglanti kapandi", flush=True)


async def main():
    srv = await asyncio.start_server(handle, "127.0.0.1", DINLE)
    print(f"dinleniyor 127.0.0.1:{DINLE} -> {HEDEF}", flush=True)
    t0 = BASLA; son = 0
    while not SURE or time.time() - t0 < SURE:
        await asyncio.sleep(1)
        out.flush()
        if int(time.time() - t0) // 10 != son:
            son = int(time.time() - t0) // 10
            print(f"{int(time.time() - t0):4d} sn  alici->gonderen {toplam[0]:,} B  gonderen->alici {toplam[1]:,} B", flush=True)
    srv.close(); out.close()

asyncio.run(main())

# usbip_tap.py'nin ileti çözen sürümü: aynı kayıt biçimi, ek olarak alıcıya giden ISO yanıtlarında UVC başlığını değiştirebilir.
#   python -I usbip_tap2.py 3241 3240 kayit.bin sure_sn [--pts-sil] [--gecikme MS] [--patlama PERIYOT_MS:TUTMA_MS]
# --pts-sil: her paketin UVC başlığında PTS (0x04) ve SCR (0x08) bitlerini siler (başlık uzunluğu aynı kalır).
#            Alıcı (Windows usbvideo) kareyi kameranın saatine göre değil varış anına göre zamanlar.
# --gecikme MS: alıcıya giden her yanıtı MS kadar geciktirir (sıra korunur; sabit gecikmeli hat).
# --patlama P:T: her P ms'lik dönemin ilk T ms'inde alıcıya hiçbir şey göndermez, biriken yanıtları sonra topluca gönderir
#            (patlamalı hat; toplam bant genişliği aynı).
import asyncio, struct, sys, time

DINLE, HEDEF, DOSYA, SURE = int(sys.argv[1]), int(sys.argv[2]), sys.argv[3], float(sys.argv[4])
PTS_SIL = "--pts-sil" in sys.argv
GECIKME = float(sys.argv[sys.argv.index("--gecikme") + 1]) / 1000 if "--gecikme" in sys.argv else 0.0
PATLAMA = tuple(float(x) / 1000 for x in sys.argv[sys.argv.index("--patlama") + 1].split(":")) if "--patlama" in sys.argv else None
kuyruk = None  # alıcıya gidecek (vade, ileti)
# --sof-duzelt: UVC SCR'deki SOF sayacını, karenin fazladan ağ gecikmesi kadar ileri alır (alıcı kareyi "taze" görür).
#   Gecikme = (varış zamanı - PTS/saat) - son 10 sn'deki en küçük değer. Saat: kameranın dwClockFrequency'si (15 MHz).
SOF_DUZELT = "--sof-duzelt" in sys.argv
# --sof-ekle K: SOF'a ayrıca sabit K ms ekler (deney: Windows'un SOF'u neyle kıyasladığını sınamak için)
SAAT = 15_000_000  # kameranın dwClockFrequency'si
# --zaman-ekle MS: PTS ve SCR.STC'ye MS ms (kamera saatiyle) ekler: kare, olduğundan MS ms sonra yakalanmış görünür
ZAMAN_EKLE = int(float(sys.argv[sys.argv.index("--zaman-ekle") + 1]) * SAAT / 1000) if "--zaman-ekle" in sys.argv else 0
SOF_EKLE = int(sys.argv[sys.argv.index("--sof-ekle") + 1]) if "--sof-ekle" in sys.argv else 0
SAAT = 15_000_000
sof = {"pts_onceki": None, "pts_tur": 0, "orn": [], "gec_ms": 0, "duzeltilen": 0, "gec_max": 0}


def sof_duzelt(m):
    """RET ISO IN iletisinde SCR'li paketlerin SOF alanına güncel fazladan gecikmeyi (ms) ekler."""
    alen, npk = struct.unpack(">I", m[24:28])[0], struct.unpack(">I", m[32:36])[0]
    if npk in (0, 0xFFFFFFFF): return m
    now = time.time(); d = 48 + alen; pos = 48; m = bytearray(m)
    for i in range(npk):
        a = struct.unpack(">I", m[d + i * 16 + 8:d + i * 16 + 12])[0]
        if a >= 12 and m[pos] == 12:
            fl = m[pos + 1]
            if fl & 0x04 and a > 12:  # veri taşıyan pakette PTS: gecikme ölçümü
                pts = struct.unpack("<I", m[pos + 2:pos + 6])[0]
                if sof["pts_onceki"] is not None and pts < sof["pts_onceki"] - 2**31: sof["pts_tur"] += 1
                sof["pts_onceki"] = pts
                ofs = now - (pts + sof["pts_tur"] * 2**32) / SAAT
                sof["orn"].append((now, ofs))
                while sof["orn"] and now - sof["orn"][0][0] > 10: sof["orn"].pop(0)
                taban = min(o for _, o in sof["orn"])
                sof["gec_ms"] = int(round((ofs - taban) * 1000)); sof["gec_max"] = max(sof["gec_max"], sof["gec_ms"])
            if ZAMAN_EKLE:
                if fl & 0x04: m[pos + 2:pos + 6] = struct.pack("<I", (struct.unpack("<I", m[pos + 2:pos + 6])[0] + ZAMAN_EKLE) & 0xFFFFFFFF)
                if fl & 0x08: m[pos + 6:pos + 10] = struct.pack("<I", (struct.unpack("<I", m[pos + 6:pos + 10])[0] + ZAMAN_EKLE) & 0xFFFFFFFF)
            ek = (sof["gec_ms"] if SOF_DUZELT else 0) + SOF_EKLE
            if fl & 0x08 and ek:
                s = struct.unpack("<H", m[pos + 10:pos + 12])[0]
                s = (s & 0xF800) | (((s & 0x7FF) + ek) & 0x7FF)
                m[pos + 10:pos + 12] = struct.pack("<H", s); sof["duzeltilen"] += 1
        pos += a
    return bytes(m)


def alıciya_yaz(cw, m):
    if (SOF_DUZELT or SOF_EKLE or ZAMAN_EKLE) and len(m) > 48 and struct.unpack(">I", m[:4])[0] == 3: m = sof_duzelt(m)
    yaz(1, m); cw.write(m)
out = open(DOSYA, "wb")
toplam = [0, 0]; silinen = [0]
yon = {}  # seq -> (in, iso)
BASLA = time.time()


def yaz(d, b):
    out.write(struct.pack("<dBI", time.time(), d, len(b)) + b)
    toplam[d] += len(b)


async def oku(r, n):
    try:
        return await r.readexactly(n)
    except asyncio.IncompleteReadError:
        return None


async def alici_to_gonderen(cr, sw):
    op = await oku(cr, 40)
    if op is None: return
    yaz(0, op); sw.write(op); await sw.drain()
    while True:
        h = await oku(cr, 48)
        if h is None: break
        cmd, seq, devid, dirn, ep = struct.unpack(">IIIII", h[:20])
        govde = b""
        if cmd == 1:
            blen, npk = struct.unpack(">I", h[24:28])[0], struct.unpack(">I", h[32:36])[0]
            iso = npk not in (0, 0xFFFFFFFF)
            n = (blen if dirn == 0 else 0) + (npk * 16 if iso else 0)
            if n: govde = await oku(cr, n)
            yon[seq] = (dirn == 1, iso)
        m = h + (govde or b"")
        yaz(0, m); sw.write(m); await sw.drain()


async def gonderen_to_alici(sr, cw):
    rep = await oku(sr, 8)
    if rep is None: return
    if struct.unpack(">HHI", rep)[2] == 0: rep += await oku(sr, 312)
    yaz(1, rep); cw.write(rep); await cw.drain()
    while True:
        h = await oku(sr, 48)
        if h is None: break
        cmd, seq = struct.unpack(">II", h[:8])
        m = bytearray(h)
        if cmd == 3:
            alen, npk = struct.unpack(">I", h[24:28])[0], struct.unpack(">I", h[32:36])[0]
            iso = npk not in (0, 0xFFFFFFFF)
            dirin = yon.pop(seq, (alen > 0, iso))[0]
            n = (alen if dirin else 0) + (npk * 16 if iso else 0)
            if n: m += await oku(sr, n)
            if PTS_SIL and iso and dirin:
                # Başlığı 2 bayta kısalt: PTS/SCR baytlarını çıkar, bitleri sil, paket ve toplam uzunlukları güncelle
                d = 48 + alen; pos = 48; yeni = bytearray(); desc = bytearray(m[d:d + npk * 16])
                for i in range(npk):
                    a = struct.unpack(">I", desc[i * 16 + 8:i * 16 + 12])[0]
                    p = m[pos:pos + a]
                    if a >= 2 and 2 < p[0] <= a and p[1] & 0x0C:
                        p = bytes([2, p[1] & ~0x0C & 0xFF]) + p[p[0]:]
                        desc[i * 16 + 8:i * 16 + 12] = struct.pack(">I", len(p)); silinen[0] += 1
                    yeni += p; pos += a
                m = bytearray(m[:48]) + yeni + desc
                m[24:28] = struct.pack(">I", len(yeni))
        if GECIKME or PATLAMA: await kuyruk.put((time.time() + GECIKME, bytes(m)))
        else: alıciya_yaz(cw, bytes(m)); await cw.drain()


async def teslim(cw):
    """Gecikme / patlama: yanıtları vadesinde ve patlama penceresi dışında alıcıya yazar."""
    while True:
        vade, m = await kuyruk.get()
        while True:
            now = time.time()
            if vade > now: await asyncio.sleep(vade - now); continue
            if PATLAMA:
                faz = (now - BASLA) % PATLAMA[0]
                if faz < PATLAMA[1]: await asyncio.sleep(PATLAMA[1] - faz); continue
            break
        alıciya_yaz(cw, m); await cw.drain()


async def handle(cr, cw):
    global kuyruk
    kuyruk = asyncio.Queue()
    sr, sw = await asyncio.open_connection("127.0.0.1", HEDEF)
    print(f"{time.strftime('%H:%M:%S')} baglanti (pts-sil={PTS_SIL}, gecikme={GECIKME}, patlama={PATLAMA})", flush=True)
    t = [asyncio.create_task(alici_to_gonderen(cr, sw)), asyncio.create_task(gonderen_to_alici(sr, cw))]
    if GECIKME or PATLAMA: t.append(asyncio.create_task(teslim(cw)))
    await asyncio.wait(t, return_when=asyncio.FIRST_COMPLETED)
    for x in t: x.cancel()
    for w in (cw, sw):
        try: w.close()
        except Exception: pass
    print(f"{time.strftime('%H:%M:%S')} baglanti kapandi", flush=True)


async def main():
    srv = await asyncio.start_server(handle, "127.0.0.1", DINLE)
    print(f"dinleniyor 127.0.0.1:{DINLE} -> {HEDEF}", flush=True)
    son = 0
    while time.time() - BASLA < SURE:
        await asyncio.sleep(1); out.flush()
        if int(time.time() - BASLA) // 10 != son:
            son = int(time.time() - BASLA) // 10
            print(f"{int(time.time() - BASLA):4d} sn  alici->gonderen {toplam[0]:,} B  gonderen->alici {toplam[1]:,} B  pts silinen paket {silinen[0]:,}  sof duzeltilen {sof['duzeltilen']:,} (gecikme son {sof['gec_ms']} ms, en cok {sof['gec_max']} ms)", flush=True)
    srv.close(); out.close()

asyncio.run(main())

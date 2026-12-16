# mTLS ters tünel — LAN testi ve yapay gecikme taraması (2026-10-17)

**Yerleşim (gerçek senaryonun aynısı, yalnız aynı ev ağında):**
- **Sunucu (HopeBK, Torbalı rolü):** `tunel sunucu`, `0.0.0.0:47240` adresinde dinliyor; yerel `127.0.0.1:3240` adresi `usbip.exe` için açık.
- **İstemci (HopeNB laptop, Milas rolü):** `tunel istemci`, `192.0.2.173:47240` adresine dışarı doğru bağlanıyor; hedefi yerel usbipd (`127.0.0.1:3240`).
- **Bağlantı:** TLS 1.3, `TLS_AES_256_GCM_SHA384`; iki tarafın sertifika parmak izi sabitlenmiş (karşılıklı pin).
- **Cihaz:** Teclast CoolFlash, BOT. Okuma testi `tests/adim0/torbali_okuma.ps1` ile yapıldı: önbelleksiz, 1 MB blok, SHA-256 doğrulamalı.
- **Yapay gecikme:** istemcide `--ek-rtt-ms N` (her yönde N/2 ms). Gerçekleşen ortalama sapma **0,04 ms** (telemetri `gecikme_sapma_ms_ort`).

## Tünelin kendi maliyeti (gecikme eklenmeden)
| Yol | Okuma 128 MB | SHA-256 |
|---|---|---|
| Doğrudan USB/IP (tünelsiz) | 4,48 MB/s | eşit |
| mTLS tünel (iki uç HopeBK'de, istemci laptop usbipd'sine LAN üzerinden bağlı) | 4,17 MB/s | eşit |
| mTLS tünel, istemci laptop'ta (32 MB) | 4,24 MB/s | eşit |

→ Tünel + TLS maliyeti yaklaşık **%5–7**.

## Gecikme taraması (32 MB, zero-copy)
| Ek RTT | Toplam RTT (taban ~2,5 ms) | Okuma | Diskin görünmesi | Hız × RTT | SHA-256 |
|---|---|---|---|---|---|
| 0 ms | ~2,5 ms | 4,24 MB/s | 1,9 sn | — | eşit |
| +20 ms | ~22,5 ms | 0,76 MB/s | 9,8 sn | ≈17 KB | eşit |
| +50 ms | ~52,5 ms | 0,34 MB/s | 23,6 sn | ≈18 KB | eşit |
| +100 ms | ~102,5 ms | 0,17 MB/s | 51,2 sn | ≈17 KB | eşit |

Kaynaklar: `gecikme-20261017-205040.json`, `gecikme-20261017-210227.json`, `tests/adim0/okuma-*.json`.

**Sonuç [Ölçüldü]:** USB bellek (BOT) okuma hızı RTT ile **ters orantılı**: her gidiş-dönüşte yaklaşık **17–18 KB** taşınıyor. Bant genişliği belirleyici değil. Enumerasyon (diskin görünmesi) de RTT ile doğrusal uzuyor (100 ms'de 51 sn).

**Yorum [Varsayım — URB düzeyinde ölçülmedi]:** BOT protokolü komutları sırayla işler: CBW gönder → veri al → CSW al. Windows her adımın tamamlanmasını beklerse, 64 KB'lık bir komut yaklaşık 3 RTT sürer; bu da RTT başına ~21 KB eder ve ölçülen 17–18 KB'a yakındır.

**Milas için çıkarım:** Milas↔Torbalı RTT'si henüz ölçülmedi **[Ölçülecek]**. Bu bellekle beklenen okuma hızı ≈ 17,5 KB ÷ RTT:
- 20 ms → ~0,9 MB/s
- 40 ms → ~0,45 MB/s

Bu, belgeler ve küçük dosyalar için yeterli, büyük dosyalar için yavaş.

**İyileştirme fikirleri (r2, denenmedi):**
- Tünelde USB yığınını taklit eden "BOT farkında" hızlandırma: CBW tamamlanmasını yerelden yanıtlama, ileri okuma (read-ahead). Riskli, çünkü depolama tutarlılığını etkileyebilir.
- Komut kuyruğu (UASP) destekleyen USB 3 disklerle davranışın ölçülmesi.
- Büyük dosya aktarımı için USB yerine dosya düzeyinde ayrı bir kanal.

## Görülen sorunlar
- **Bellek bırakıldıktan sonra yeniden tanınamama:** "Device Descriptor Request Failed" (VID_0000:PID_0002) bugün 2 kez görüldü. Biri ilk `unbind`'da, biri 20 ms turunda istemci cihazı bıraktıktan sonra. Her ikisinde fiziksel çıkar-tak gerekti. C920 kamerada hiç görülmedi.
  - usbipd'nin port politikası (AutoBind 4-2) **arızalı cihazı da otomatik paylaştı** (olay günlüğü EventId 5, `USB\VID_0000&PID_0002`). Kural porta bağlı olduğu için ne takılırsa onu alıyor.
  - Sonraki denemelerde `Device in error state` hatası alındı.
  - → Milas ajanı bu durumu algılamalı (VID_0000 / hata durumu) ve kullanıcıya "belleği çıkarıp takın" demeli ya da kurtarmayı denemeli. Kurtarma yolu henüz bulunmadı: `pnputil /restart-device` cihazı tamamen düşürdü.
- Aynı cihazı ayırdıktan hemen sonra (3 sn) yeniden bağlamak `Device not found by bus id` verdi; bekleme 10 sn'ye çıkarıldı.
- Gecikmesiz ilk taramada `low-latency` turunda sürücü harfi geldi ama dosya 60 sn içinde görünmedi. Sebebi ayrılmadı; ikinci taramada bu mod denenmedi.
- GlassWire iki tarafta da `tunel.exe`'yi ilk çalıştırmada engelledi (Windows hata 10013); kullanıcı izin verdi.

## Durum (test sonunda)
- HopeBK'de `tunel sunucu` çalışıyor (gizli pencere; log: `tests/tunel/sunucu.log`).
- Laptop'ta `tunel istemci` gecikmesiz çalışıyor (`C:\Users\hopeh\usbredirector\tunel\`, `Win32_Process.Create` ile başlatıldı, SSH kapansa da sürer).
- UPnP eşlemesi **açılmadı**. Gerçek internet testi için önerilen yol: laptop telefon hotspot'una bağlanır, HopeBK'de `--upnp-dis-port` ile eşleme açılır (kullanıcı onayıyla), istemci public IP'ye bağlanır.

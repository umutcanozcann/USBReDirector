# USBReDirector — Başlangıç / Bilgi Devri

**Amaç:** İnternet üzerinden herhangi bir USB cihazını bir makineden diğerine route etmek (USB-over-IP).
**Kaynak:** `D:\CODE\ChatGPT\UfedWiFiPorter` projesinde kanıtlanan USB/IP + sentetik USB bilgisi.
**Tarih:** 2026-10-17. **Durum:** yeni proje başlangıcı; aşağıdaki "kanıtlanan" ve "yeni gerekecek" kısımları ayrıdır.

> Not: Bu döküman devir amaçlıdır. "Kanıtlandı" dediği şeyler UfedWiFiPorter'da fiilen ölçüldü (kaynak dosya verilir). "Varsayım / test edilmedi" dediği şeyler henüz doğrulanmadı — uydurma değil, açık biçimde işaretli.

---

## 1. İki ayrı yön — bunu baştan netleştir

USB-over-IP iki ayrı problemdir; UfedWiFiPorter yalnız birini çözdü:

| | Ne yapar | UfedWiFiPorter | Genel USBReDirector |
|---|---|---|---|
| **IMPORT (tüketici taraf)** | Uzak USB cihazını yerel makinede **sanal USB aygıtı** olarak gösterir | ✅ Kanıtlandı (UDE ile) | ✅ Aynı altyapı kullanılır |
| **EXPORT (sunucu taraf)** | Gerçek fiziksel USB cihazını yakalayıp (stub) ağa açar | ❌ Yok — backend **gerçek USB değil, ADB/ağ** | ⬅ **YENİ: asıl eklenecek kısım** |

UfedWiFiPorter'da "cihaz" **yazılımla sentezlenir** (telefon WiFi-ADB üzerinden; arka uçta fiziksel USB yok). Genel redirector'da ise **A makinesindeki gerçek bir USB cihazı** B makinesinde belirir → EXPORT/stub tarafı gerekir.

Ortak olan: **USB/IP protokolü** + **Windows IMPORT (UDE/VHCI) tarafı**. UfedWiFiPorter bu ortak çekirdeği çalışır halde kanıtladı.

---

## 2. Kanıtlanan çekirdek — USB/IP + UDE (IMPORT tarafı)

Kaynak: `UfedWiFiPorter/USBIP-FEASIBILITY.md`, `USB-ARCHITECTURE.md`.

### 2.1 Sürücü — usbip-win2 (Microsoft imzalı, hazır kullan)
- **Proje:** `vadimgrn/usbip-win2`, incelenen sürüm **v0.9.8.0** (07.09.2026), x64 `USBip-0.9.8.0-x64.exe`.
- Sürücüler: **`usbip2_ude`** (UDE = USB Device Emulation, sanal cihazı yaratır) + **`usbip2_filter`** (USB hub filtresi).
- **Kernel SYS ve CAT imzaları ayrı ayrı "Microsoft Windows Hardware Compatibility Publisher"** — yani **Secure Boot + HVCI AÇIKKEN, TESTSIGNING KAPALIYKEN** çalışır. (Bu PC'de ölçüldü: SecureBoot=true, HVCI=true, TESTSIGNING=false, her iki sürücü Running.)
- Kurulum INF'leri: `usbip2_ude.inf` → oem90 (controller `ROOT\USB\0000`), `usbip2_filter.inf` → oem89. **Filtre kurulumu 3010 / reboot gerektirir.**
- ⚠ Bilinen hata: `stop_attach_attempts(location)` → PoC `usbip --once` kullandı, kalıcı attach kaydı oluşturmadı.
- Alternatif (Windows export tarafı için): **`dorssel/usbipd-win`** (Microsoft'un desteklediği, Windows'tan cihaz EXPORT eden açık kaynak). Genel redirector için ciddi değerlendirilmeli (aşağıda §5).

### 2.2 İstemci ikilileri
`UfedWiFiPorter/app/usbip/client/`: **`usbip.exe` + `libusbip.dll` + `resources.dll`** (usbip-win2'den). `usbip.exe list / attach` ile cihaz içe aktarılır.

### 2.3 USB/IP protokolü (kablonun üstündeki)
Kaynak: <https://docs.kernel.org/usb/usbip_protocol.html>. UfedWiFiPorter PoC'sinde fiilen konuşuldu:
- TCP; PoC `127.0.0.1:3241` dinledi (standart usbip portu **3240**).
- **Yönetim başlığı 8 bayt, URB başlığı 48 bayt, ağ alanları big-endian, USB SETUP/descriptor little-endian.**
- Mesajlar: `OP_REQ/REP_DEVLIST`, `OP_REQ/REP_IMPORT`, `CMD/RET_SUBMIT` (URB gönder/yanıt), `CMD/RET_UNLINK` (iptal).
- Sınırlar (bu sürücüde ölçülen): transfer ≤ **1 MiB**, bekleyen IN ≤ **32**, **ISO desteklenmez**.
- UNLINK: bekleyen IN iptalinde -104, tamamlanmış/bilinmeyende 0; başarılı unlink sonrası aynı isteğe RET_SUBMIT gönderilmez.

### 2.4 Sanal cihazın kimliği (descriptor) — WinUSB otomatik binding
UfedWiFiPorter'ın sentetik aygıtı:
- USB 2.0 high-speed, EP0=64, tek config/arayüz **FF/42/01**, IN `0x81` + OUT `0x02`, bulk 512.
- VID/PID lab fixture `FFFF:0002` (gerçek değil; üretimde klonlanır).
- **Kritik numara:** MS OS 1.0 `0xEE` string + **WINUSB compatible ID** + Android ADB arayüz GUID `F72FE0D4-CBCB-407D-8814-9ED673D0DD6B` sayesinde **ayrı imzasız INF gerekmeden inbox WinUSB yüklendi** ve standart `adb.exe` aygıtı keşfetti.
- Genel cihazda: hedef cihazın gerçek descriptor'ları (VID/PID/bcdDevice/strings/endpoints) aynen taşınır; Windows onları gerçek cihaz sanır.

### 2.5 Port/slot (tuzak)
Sürücü **ilk boş portu** seçer; attach API hedef port almaz (`CanChoosePort=false`). İlk bağlantı + 3 detach/attach aynı Port 1'de kaldı ama **reboot/çoklu import garantisi yok**. Kalıcı mantıksal slot istiyorsan uygulama katmanında eşle; `LocationPaths` null döndü (tam topology path garantisi verilemez).

---

## 3. UfedWiFiPorter'ın köprü mimarisi (referans olarak)

```
UFED / Windows USB yığını
  ↕ (UDE sanal aygıt — usbip2_ude)
usbip.exe attach  ⇄  USB/IP TCP (127.0.0.1:3240/3241)
  ↕
BulkLink (Python, usbip IN/OUT kuyruğu)  →  AdbEndpoint (C# adapter, 127.0.0.1:3242)
  ↕
ADB protokol proxy  ⇄  telefon (WiFi ADB, 5038)
```

Dosyalar (`UfedWiFiPorter/app/usbip/` ve `poc/usbip/`):
- `mtp_lifecycle.py` — yaşam döngüsü: usbip attach, adapter başlat, yeniden bağlanma, hint portu.
- `bulk_link.py` — USB/IP IN/OUT kuyruğu; `complete()` ile USB host'a yazar; AdbEndpoint(3242)'ye bağlanır.
- `AdbEndpoint` (C#, `poc/usbip/AdbEndpoint/`) — ADB protokol adapteri + **telemetri** (bkz. §4).
- `phone_mtp.py` / `usbip_phone_mtp_server.py` — MTP cihazı sunumu (dosya tarayıcı yolu).
- `server.py` — `Journal` (JSONL log) ve yardımcılar.
- C# tarafı: `Porter.Bridge` (ADB oturum/soket), `Porter.Transport`, `Porter.Diagnostics` (IEventLog/NullEventLog/JsonEventLog).

**Çıkarılan ilke:** kontrol istekleri (descriptor/config) USB/IP backend'inde, bulk veri akışı ise ayrı proxy'de işlenir. Ham TCP kopyası YETMEZ (ADB'de AUTH/TLS/framing/ZLP vardı) — genel cihazda da kontrol/bulk/interrupt/iso ayrımı korunmalı.

---

## 4. Bu oturumda eklenen/öğrenilen şeyler (2026-10-17 oturumu)

Bunlar genel redirector'da da birebir geçerli:

1. **Telemetriyi log'dan AYIR.** Panelde anlık hız/toplam bayt göstermek için ayrıntılı paket log'u okumak felakettir: 100 GB akışta milyonlarca satır + satır başına flush → disk dolar, hız düşer. **Çözüm:** baytı veri yolundaki stream'de say, **küçük tek-satırlık `telemetry-*.json`**'u periyodik (≥500 ms) ÜZERİNE yaz; panel onu okur, hızı ardışık okuma deltasından hesaplar. (`AdbEndpoint/TelemetryStream.cs` = `ByteMeter` + `CountingStream`; `UsbTelemetryPanel.cs` = `telemetry-*.json` okuyucu.) Sayım noktası: **UFED'e giden stream** (= tüm arayüz trafiği buradan geçer).
2. **Ayrıntılı diske log opsiyonel + varsayılan KAPALI** (env `PORTER_DISK_LOG`, UI kutusu). Debug için açılır.
3. **Windows ADB görünürlüğü:** arayüz jenerik `winusb.inf`'e bağlanıp `DeviceInterfaceGUIDs` kaydı yoksa `adb devices` boş döner. Registry'de (admin) `...\Device Parameters\DeviceInterfaceGUIDs = {F72FE0D4-...}` + `pnputil /restart-device` ile çözülür. (Genel WinUSB cihazlarında da aynı mekanizma.)
4. **Performans tavanı = fiziksel link.** Kablosuz backend'de AR9271 2.4GHz hosted-network ~2.6 MB/s tavan verdi. USB-over-IP'de de darboğaz genelde **ağ bandı/gecikmesi**, köprü kodu değil.
5. **Enumerasyon vs içerik:** dizin/metadata taraması latency-bound (düşük "hız"), büyük dosya içeriği bandwidth-bound. İkisini karıştırma.
6. **Build/deploy:** .NET 9 + Python + usbip ikilileri. `dotnet publish src/Porter.App -o app` + `AdbEndpoint -o app/usbip/adapter` + python dosyalarını `app/usbip`'e kopyala. Uygulama çalışırken `app/` kilitli — kapatmadan deploy edilemez.

---

## 5. Genel USBReDirector tasarım taslağı (YENİ — internet üzerinden gerçek cihaz)

### 5.1 Topoloji
```
[A makinesi: cihaz sahibi]                         [B makinesi: tüketici]
Fiziksel USB cihazı
  ↕ stub/EXPORT sürücüsü (URB yakalama)
USB/IP sunucu  ──────  GÜVENLİ TÜNEL (internet)  ──────  USB/IP istemci (usbip attach)
                        TLS / WireGuard / SSH                ↕
                                                        UDE (usbip2_ude) → cihaz B'de belirir
```

### 5.2 Hazır bileşenlerle başla (sıfırdan yazma)
- **Linux ↔ Linux:** çekirdek `usbip` (hem stub hem vhci) — en olgun.
- **Windows EXPORT:** **`dorssel/usbipd-win`** (Microsoft destekli; `usbipd bind/attach`). Windows'tan cihaz paylaşmanın standart yolu.
- **Windows IMPORT:** `vadimgrn/usbip-win2` (UfedWiFiPorter'da kanıtlanan UDE) **veya** usbipd-win'in WSL/usbip istemcisi.
- **Ticari kıyas (mimari fikir için):** VirtualHere, USB Network Gate — internet üzerinden çalışır, şifreli, "any device"; kapalı kaynak ama referans davranış.
- **Öneri:** r1 için **usbipd-win (export) + usbip-win2/UDE (import)** üstüne **güvenli tünel** sarmalayıcı yaz. Çekirdek USB/IP'yi yeniden yazma; sen **keşif + auth + tünel + reconnect + UI** katmanını ekle.

### 5.3 İnternet için kritik farklar (USB/IP LAN için tasarlandı)
- ⚠ **Şifreleme/auth YOK:** USB/IP düz TCP. İnternete asla çıplak açma. **TLS (stunnel/kendi), WireGuard veya SSH tüneli** zorunlu; cihaz başına yetki.
- ⚠ **Gecikme hassasiyeti (test edilmeli):** USB kontrol/interrupt transferleri RTT'ye duyarlı; yüksek gecikmede birçok cihaz timeout verir. **Bulk/depolama** gecikmeye toleranslı; **isochronous (webcam/mikrofon)** ve **interrupt (HID)** RTT'ye çok duyarlı. → İlk hedef: **depolama/flash, seri (CDC), yazıcı** gibi bulk-ağırlıklı cihazlar. Webcam/ses/HID ikinci faz.
- ⚠ **ISO desteklenmiyor** (usbip-win2 sınırı) → webcam/ses doğrudan çalışmayabilir.
- ⚠ **Kopma/yeniden bağlanma:** internet linki düşer; attach'ı canlı tutup oturumu yeniden kurmak gerekir (UfedWiFiPorter'ın "hint port / reconnect" mantığı referans).
- ⚠ **NAT/firewall:** iki uç da NAT arkasındaysa aracı/relay sunucu veya hole-punching (WireGuard bunu kolaylaştırır).

### 5.4 Önerilen r1 kapsamı (küçük tut)
1. **Transport:** WireGuard tüneli (şifreleme+NAT'ı çözer) üzerinden usbipd-win ↔ usbip-win2.
2. **Hedef cihaz sınıfı:** önce **USB flash / depolama** (bulk, gecikme toleranslı) ile uçtan uca kanıtla.
3. **Telemetri/log:** UfedWiFiPorter modelini kopyala (§4 — telemetriyi log'dan ayır, varsayılan log kapalı).
4. **Keşif/UI:** A'daki cihazları listele, seç, B'ye bağla; bağlantı durumu + anlık hız paneli.
5. **Ölç:** RTT vs çalışan cihaz sınıfı matrisi (hangi cihaz hangi gecikmeye kadar çalışıyor) — uydurma değil, ölç.

---

## 6. Açık sorular / sıradaki kararlar
- usbipd-win (export) + usbip-win2 (import) ikisi aynı anda aynı PC'de mi, yoksa iki ayrı PC mi? (İki ayrı PC gerçek senaryo.)
- Tünel: WireGuard mı, kendi TLS mi? (WireGuard öneri: NAT+şifreleme tek çözüm.)
- Hedef cihaz önceliği (depolama → seri → yazıcı → HID → webcam).
- Lisans/dağıtım: usbip-win2 ve usbipd-win lisansları (GPL/benzeri) üretim dağıtımında incelenmeli.
- Secure Boot/HVCI açık kalsın (usbip-win2 imzalı olduğu için gerek yok TESTSIGNING).

## 7. Doğrudan referans dosyalar (UfedWiFiPorter)
- `USBIP-FEASIBILITY.md` — protokol, sürücü, descriptor, imza, port (en önemli).
- `USB-ARCHITECTURE.md` — katmanlı mimari, UDE aday, filtre.
- `USBIP-LIVE-ADB.md`, `BRIDGE-CONTRACT.md`, `PORT-AND-LOG-DESIGN.md` — köprü sözleşmesi, port/log tasarımı.
- `poc/usbip/bulk_link.py`, `poc/usbip/AdbEndpoint/` — USB/IP IN-OUT kuyruğu ve adapter örneği.
- `driver/` (`Porter.Ude`, `README.md`, `TEST-RUNBOOK.md`) — custom UDE denemesi (usbip-win2 yerine kendi sürücünü yazma seçeneği; daha zor, imza/HVCI sorunu).

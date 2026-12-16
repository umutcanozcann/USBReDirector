# Saha testi — gerçek internet, UPnP, mobil hat (2026-10-18)

**Yerleşim:**
- **Sunucu — HopeBK (Torbalı rolü):** ev fiberi, Huawei EchoLife.
  - İki `tunel sunucu` çalıştı: `0.0.0.0:47240` → yerel `127.0.0.1:3240` (USB/IP) ve `0.0.0.0:47241` → yerel `127.0.0.1:2222` (laptop SSH).
  - İkisi de `--upnp-dis-port` ile router'da kendi portunu açtı.
- **İstemci — HopeNB laptop (Milas rolü):** iPhone kişisel erişim noktası ("Hope_iPhone"), **mobil veri**.
  - İki `tunel istemci` çalıştı: `milas-usb` → `203.0.113.10:47240`, hedef usbipd; `milas-ssh` → `203.0.113.10:47241`, hedef `127.0.0.1:22`.
- **Kimlik doğrulama:** iki bağlantı da TLS 1.3 (`TLS_AES_256_GCM_SHA384`), karşılıklı sertifika pini.

## Kanıtlananlar [Ölçüldü]
1. **UPnP eşlemesi** `PortMapKeeper` ile açıldı: `203.0.113.10:47240/47241 → 192.0.2.173` (kira 3600 sn). `upnp probe` iki eşlemeyi de listeledi.
2. **Hairpin NAT çalışıyor.** Laptop henüz ev Wi-Fi'sindeyken public IP'ye bağlandı; sunucu bağlantıyı `203.0.113.10` kaynağından gördü.
3. **Ağ değişiminde kendiliğinden yeniden bağlanma.** Laptop hotspot'a geçince iki istemci de yeniden bağlandı (06:52:36). Sunucu bu sefer kaynağı **198.51.100.75** (mobil operatör) olarak gördü. Kimse müdahale etmedi.
4. **Tünel USB dışındaki TCP servislerini de taşıyor.** Laptop'un SSH'si `127.0.0.1:2222` üzerinden yönetildi; ağ profili ve Wi-Fi bilgisi bu yoldan okundu (SSID Hope_iPhone, sinyal %91).
5. **USB bellek mobil internet üzerinden:**
   - `usbip list -r 127.0.0.1` 4-2'yi listeledi.
   - Disk **22,8 sn**'de H: olarak açıldı.
   - 32 MB önbelleksiz okuma **0,20 MB/s** (162,9 sn), **SHA-256 eşit** (`tests/adim0/okuma-20261018-065742.json`).
6. **Kontrol kanalı RTT'si** (sunucu PING→PONG, 5 sn'de bir; TLS ve uygulama katmanı dahil):
   - Boşta alınan örnekler: 42–191 ms, çoğu 50–105 ms.
   - Okuma süresince ortalama ~92 ms; en yüksek değer **963 ms**. Yük altında gecikme sıçrıyor; mobil hatlarda tampon şişmesi (bufferbloat) bunun olası sebebi **[Varsayım]**.
7. **Hız × RTT ≈ 0,20 MB/s × ~90 ms ≈ 18 KB** → yapay gecikme taramasında bulunan "gidiş-dönüş başına ~17–18 KB" kuralı (`tests/tunel/TUNEL-TEST.md`) gerçek hatta da tuttu.

## Milas için anlamı
- Mimari uçtan uca çalışıyor:
  - Torbalı'da UPnP ile dinleyen mTLS sunucusu var;
  - Milas dışarı doğru bağlanıyor, port açmaya ya da router ayarına gerek yok;
  - ağ değişince kendiliğinden yeniden bağlanıyor.
- USB bellek hızı RTT'ye bağlı. Milas ev hattının RTT'si **[Ölçülecek]**; sabit hatta bu testteki mobil hattan düşük olması beklenir **[Varsayım]**.
- Mobil hatta **yük altında RTT sıçraması** okuma hızını doğrudan düşürüyor.

8. **Kamera (Logitech C920, isochronous) mobil internet üzerinden** (`kamera_saha.py`, `kamera_saha-20261018.json`):
   - `attach` 2,8 sn; Camera aygıtı 7,2 sn'de OK oldu.
   - Ancak mikrofon uç noktası gelmeden yapılan ilk açma denemesi hemen başarısız oldu. Tanıma tamamlanınca açıldı.

   | Çözünürlük (MSMF) | İlk kare | FPS (15 sn) | En uzun kare boşluğu |
   |---|---|---|---|
   | 640×480 | 28,5 sn | 6,5 | 1,7 sn |
   | 1920×1080 MJPG | 39,3 sn | 14,2 | 4,0 sn |

   - 1080p kare temiz ve gerçek görüntü (göz ile doğrulandı).
   - 1080p FPS, LAN ölçümüyle (14,6) aynı: **isochronous akış RTT'den bellek kadar etkilenmiyor**. Kuyruğa alınmış (pipelined) ISO istekleri buna olası açıklama **[Varsayım]**.
   - Kare boşlukları ise mobil hattaki RTT sıçramalarıyla uyumlu (yük altında RTT en yüksek **3,4 sn**).
   - 640×480'in 6,5 FPS'te kalmasının sebebi ayrılmadı.

## Kapanış (2026-10-18 07:03–07:04)
- HopeBK'de kamera ayrıldı (`detach --all`).
- Laptop istemcileri tünel SSH'si üzerinden durduruldu.
  - SSH oturumundan `Start-Process` ile başlatılan zamanlanmış komut oturum kapanınca öldü; işe yaramadı.
  - `Win32_Process.Create` ile başlatılan komut çalıştı. Sunucu iki istemcinin de ayrıldığını 07:03:26'da kaydetti.
- HopeBK sunucuları `Stop-Process -Force` ile kapatıldı. Bu yol `finally` bloğunu atladığı için eşlemeler `upnp unmap` ile elle silindi.
- **Bulunan hata:** Huawei EchoLife `DeletePortMapping` yanıtında ad alanı bildirilmemiş `u:` öneki döndürüyor; `XDocument.Parse` bu yüzden çöktü. Silme işlemi router'da yine de gerçekleşti.
  - Düzeltme: `UpnpGateway.SoapAsync` bozuk XML'de düz metinden (regex) ayrıştırıyor.
  - Var olmayan eşleme hatası (714) artık doğru okunuyor; `upnp unmap` bu durumda "böyle bir eşleme yok" diyor.
- Son `upnp probe`: yalnız Syncthing'in UDP eşlemesi kaldı; **bizim TCP 47240/47241 eşlemelerimiz silindi**.
- Hizmet olarak çalışacak sürümde düzgün kapanış (Ctrl+C / hizmet durdurma) gerekli; zorla öldürülürse eşleme kira süresi (3600 sn) dolana kadar router'da kalır.

---

# Saha testi 2 — USBReDirector arayüzü, UPnP açık, mobil hat (2026-10-18 07:20–07:26)

**Yerleşim:**
- **HopeBK:** `USBReDirector.exe`, sunucu rolü. UPnP 47240'ı arayüz kendisi açtı; otomatik bağla AÇIK.
- **Laptop:** `USBReDirector.exe`, istemci rolü. Bağlandığı adres `203.0.113.10:47240`.
- **Yönetim:** laptop'a erişim için ayrıca CLI tüneli kullanıldı (47241 → SSH).
- **Laptop ağı:** önce ev Wi-Fi'si (hairpin), sonra iPhone hotspot.

**Sonuçlar [Ölçüldü; ekran görüntüleri pencere_yakala.ps1 ile alındı]:**
1. Arayüz açılışta UPnP eşlemesini açtı. Bilgi satırında: "UPnP: açık — 203.0.113.10:47240 → bu PC:47240 (kira 3600 sn, son yenileme 07:20:37)".
2. Laptop hotspot'a geçince istemci arayüzü mobil hattan **kendiliğinden yeniden bağlandı**; sunucu başlığında "Milas bağlı — milas-laptop, 198.51.100.75:6201" görüldü.
3. **Eski oturum gecikmeli kapandı.** Ağ değişiminden önce bağlanmış kamera oturumu (hairpin, `203.0.113.10:4026`) sunucuda **150 sn** açık kaldı. TCP keepalive ile düştü (07:23:34); otomatik bağla kamerayı **3 sn** sonra mobil hattan yeniden bağladı (07:23:37).
   - Geçiş sırasında bir veri bağlantısı zaman aşımına uğradı (07:22:31). Otomatik bağlanın 30 sn bekleme süresi bunu tolere etti.
   - → **İyileştirme (r2):** aynı ad ile yeni `CTRL` geldiğinde sunucu eski veri oturumlarını hemen kapatmalı; böylece ~2,5 dk'lık kesinti olmaz.
4. Milas penceresi kamera bağlıyken "USB Torbalı'da kullanılıyor — çıkarmayın" gösterdi. Sunucu penceresi RTT'yi 168 ms (ortalama 53) olarak gösterdi.
5. **Kamera arayüzün tüneliyle, mobil hatta** (`kamera_gui_saha-20261018.json`). Kareler bu sefer gözle açılıp bakılmadı; yalnız sayılar ve çözünürlük alındı.

   | Çözünürlük (MSMF) | İlk kare | Kare / FPS (15 sn) | En uzun boşluk | Başarısız |
   |---|---|---|---|---|
   | 640×480 | 29,1 sn | 97 / 6,5 | 5,8 sn | 0 |
   | 1920×1080 MJPG | 40,8 sn | 163 / 10,8 | 4,2 sn | 0 |

   - Yük altında kontrol kanalı RTT'si **3.265 ms**'ye çıktı; mobil hat tampon şişmesi buna olası açıklama **[Varsayım]**.
6. **Düzgün kapanış:**
   - Laptop arayüzü `--kapat` ile kapandı.
   - Sunucu arayüzü `--kapat` ile kapandı ve **47240 eşlemesini kendisi sildi**. Sonraki `upnp probe` çıktısında 47240 yok.
   - 47241 yönetim eşlemesi `upnp unmap` ile silindi.
   - Router'da yalnız Syncthing ve laptop Tailscale'inin kendi UDP eşlemeleri kaldı.

---

# Saha testi 3 — ağ değişiminde eski oturum düzeltmesi (2026-10-18 07:29–07:33)

**Sorun (Saha testi 2):** Laptop ağ değiştirince eski adresten açılmış veri oturumu sunucuda **150 sn** açık kaldı; usbip cihazı bağlı sandığı için yeni yoldan yeniden bağlanma o kadar gecikti.

**Düzeltme (`Redirector.Core`):**
1. **Sunucu (`TunnelServer.CloseSessionsNotFrom`):** her veri oturumu geldiği Milas adresiyle kaydedilir. Yeni `CTRL` başka bir adresten gelince eski adresin oturumları hemen kapatılır. Adres aynıysa (yalnız kontrol kanalı yeniden kurulduysa) sağlam oturumlara dokunulmaz.
2. **Sunucu (`FailPendingExcept`):** eski kontrol kanalına gönderilmiş, yanıt bekleyen `OPEN` istekleri kanal değişince ya da koptuğunda 15 sn zaman aşımını beklemeden hemen başarısız sayılır.
3. **İstemci (`TunnelClient`):** kontrol kanalı farklı bir **yerel** adresten yeniden kurulursa eski arayüzden açılmış veri oturumları kapatılır.
4. **Arayüz:** otomatik bağlanın başarısızlık sonrası beklemesi 30 sn'den **10 sn**'ye indi.

**Ölçüm [Ölçüldü; sunucu izleyicisi 2 sn aralıkla + arayüz günlüğü]:**

| Geçiş | Sürüm | Yeni kontrol bağlantısı | Eski oturum kapandı | Kamera yeniden bağlandı | Toplam |
|---|---|---|---|---|---|
| Ev Wi-Fi → hotspot (test 2) | eski | 07:22:30 | 07:23:34 (keepalive) | 07:23:37 | **~150 sn** (ağ kopuşundan) |
| Ev Wi-Fi → hotspot | düzeltme 1–3 | 07:30:04 | **07:30:04** (aynı saniye) | 07:30:24 | ~20 sn (15 sn'si eski kanala giden `OPEN`'ın zaman aşımı) |
| Hotspot → ev Wi-Fi | düzeltme 1–4 | 07:32:29 | **07:32:29** | **07:32:33** | **~4 sn** |

Son satırın arayüz günlüğü:
- 07:32:29 "ağ değişti: oturum 2 kapatılıyor (eski adres 198.51.100.75, yeni 203.0.113.10)"
- 07:32:29 "oturum 20: Milas veri bağlantısı açılamadı (kontrol kanalı değişti)"
- 07:32:31 otomatik bağlanıyor
- 07:32:33 "4-2 bağlandı (port 1)"

**Kapanış:**
- İki arayüz de `--kapat` ile kapandı; sunucu arayüzü 47240 eşlemesini sildi.
- 47241 yönetim eşlemesi `upnp unmap` ile silindi.
- Router'da bizim TCP eşlemelerimizden hiçbiri kalmadı.

---

# Telefon denemesi — iPhone (05ac:12a8), arayüz v0.4 (2026-10-18 08:06–08:10)

- **Takılma:** laptop'un paylaşıma açık portuna (4-2) iPhone takıldı. usbipd onu "Apple Mobile Device USB Composite Device" adıyla listeledi; port politikası nedeniyle durumu `Shared`.
- **Sunucu haritası:** usbip listesi "Apple, Inc. : iPhone 5/5C/5S/6/SE/7/8/X/XR"; görünen tek arayüz PTP (06/01/01). Harita **telefon simgesiyle** ve "Bağlanabilir" durumunda gösterdi.
- **İstemci haritası:** usbipd'nin verdiği ad "… USB Composite Device" olduğu için ilk sürüm iPhone'u USB bellek simgesiyle gösterdi.
  - Düzeltme (`DeviceTypes.cs`): "Mobile Device" anahtar sözcüğü eklendi; telefon üreticisi VID'i + "Composite/Mobile" kuralı eklendi.
  - Düzeltme sonrası iPhone artık takılı değildi; istemci tarafındaki simge **doğrulanmadı**.
- **Aktarım başarısız.** usbipd olay günlüğünde: `CM_Query_And_Remove_SubTree returned CR_REMOVE_VETOED: PNP_VetoOutstandingOpen, USB\VID_05AC&PID_12A8`.
  - Laptop'ta bir süreç iPhone'u açık tuttuğu için usbipd cihazı Windows'tan devralamıyor.
  - Laptop'ta o sırada çalışan ve cihazı tutabilecek süreçler: **AppleMobileDeviceService**, **cellebrite_ufed_iman**, **cellebrite_ufed_openvino**, **PhoneExperienceHost** (Telefon Bağlantısı). Hangisinin tuttuğu ayrılmadı.
  - Ayrıca bir kez `The device does not recognize the command` ve bir kez `Device busy (already exported)` görüldü.
- Denemelerden sonra iPhone laptop'un USB listesinden düştü (çıkarıldı ya da bağlantısı koptu; ayrılmadı). Kalıcı paylaşım kaydı (`98e6f7c1…`) duruyor.
- **Arayüz düzeltmesi:** otomatik bağla, art arda 3 başarısızlıktan sonra o cihazı 5 dk bekletiyor. Haritada ve listede "Bağlanamadı (n deneme) — istemcide başka program kullanıyor olabilir" durumu gösteriliyor.

### iPhone çözümü — zorla bağlama (`usbipd bind --force`), 08:12–08:16

- **Tutan süreç kanıtla bulundu:** laptop System günlüğü, Kernel-PnP **olay 225**:
  > `AppleMobileDeviceService.exe` (PID 4964) … stopped the removal … `USB\VID_05AC&PID_12A8&MI_01`
  - Engelleyen MI_01, yani Apple Mobile Device USB Device (WinUSB, usbmux kanalı).
  - Her bağlama denemesinde aynı satır düştü. Cellebrite süreçleri ve Telefon Bağlantısı günlükte geçmedi.
- **Kök neden:** usbipd paylaşılan cihazı varsayılan olarak önce laptop'un Windows'una bırakıyor. usbipd yardım metni: "Unless the '--force' option is used, shared devices remain available to the host until they are attached". Bağlama anında cihaz yerel sürücülerden geri alınmaya çalışılıyor; açık tutan uygulama varsa Windows bunu reddediyor (`CR_REMOVE_VETOED`).
- **Zorla bağlama:**
  - İlk deneme `SetupDiEnumDriverInfo: ERROR_NO_MORE_ITEMS` hatasıyla çöktü. Cihaz o anda sunucunun bağlama denemesi nedeniyle `Attached` durumundaydı.
  - İkinci deneme başarılı oldu: durum `Shared (forced)`, uyarı "A reboot may be required".
  - Ana aygıtın sürücüsü VBoxUSB'ye ("USBIP Shared Device") geçti, ama Apple alt arayüzleri servis tarafından açık tutulduğu için eski hallerinde kaldı.
- **iPhone çıkarılıp takılınca** laptop'ta yalnız `USBIP Shared Device | VBoxUSB` göründü; Apple sürücüleri hiç yüklenmedi, servis araya giremedi.
  - Sunucu otomatik bağla ile iPhone'u bağladı: port 1, High Speed.
  - HopeBK'de `Apple iPhone` (WPD) ve `Apple Mobile Device USB Composite Device` aygıtları OK.
  - Haritada yeşil telefon simgesiyle "Bu bilgisayarda" gösterildi.
- **Sonuç:** gerçek "port aktarımı" davranışı, gönderen tarafta zorla bağlamayla elde ediliyor; cihaz gönderen bilgisayarda hiç kullanılamaz, uygulamalar araya giremez.
  - Zorla bağlama cihaz kaydına bağlıdır (usbipd bind; VID:PID ya da o porttaki cihaz). AutoBind port politikasında `--force` seçeneği yok.
  - Annenin bilgisayarında kullanılacak her cihaz türü için bir kez zorla bağlama yapılması gerekir **[Ölçülecek: aynı porta takılan farklı bir cihaz zorla bağlı mı geliyor]**.
- **Laptop'ta bırakılan durum:** iPhone zorla paylaşımda. Geri alma: `usbipd unbind --busid 4-2` (ya da `--guid`). Ardından iPhone çıkarılıp takılınca laptop'ta yeniden normal kullanılabilir. Apple Mobile Device Service hiç durdurulmadı.

### Zorla paylaşım: port mu, cihaz mı? (08:19–08:21) [Ölçüldü]

| Deneme | Port | Cihaz | usbipd durumu | `IsForced` | Laptop'ta yüklenen sürücü | PnP engeli (olay 225) |
|---|---|---|---|---|---|---|
| Aynı port, farklı cihaz | 4-2 | C920 | Attached (sunucu aldı, 08:19:29) | **False** | VBoxUSB (port politikasıyla normal paylaşım) | — |
| Aynı cihaz, farklı port | **4-1** | iPhone | **Shared (forced)** | **True** | yalnız VBoxUSB ("USBIP Shared Device"); Apple sürücüleri yüklenmedi | 0 (son 3 dk) |

- **Sonuç:** zorla paylaşım **cihaza bağlı** (usbipd kalıcı kaydı `98e6f7c1…`, cihazın seri numarası/örnek kimliği üzerinden). Cihaz hangi porta takılırsa takılsın zorla paylaşılıyor. Aynı porta takılan başka bir cihaz bundan etkilenmiyor.
- **Annenin bilgisayarı için çıkarım:**
  - Port politikası ("Bu portu paylaş"), o porta takılan her cihazın paylaşılmasını sağlıyor.
  - Bilgisayarda o cihazı açık tutan bir program varsa (iPhone + Apple servisi gibi), o cihaz için bir kez "Zorla paylaş" gerekiyor; bu kayıt cihazla birlikte her porta taşınıyor.
- **Arayüz (v0.4+):**
  - İstemci penceresine "Zorla paylaş" düğmesi eklendi: onay iletişimi açılıyor, işlem yönetici izniyle `usbipd bind --force` çalıştırıyor, gerekirse "çıkarıp yeniden takın" uyarısı gösteriliyor.
  - Liste ve haritada "Zorla paylaşımda" durumu görünüyor; "Paylaşımı kaldır" zorla paylaşımı da geri alıyor (`unbind`).
  - İstemci haritası iPhone'u artık **telefon simgesiyle** gösteriyor; sınıflandırıcı düzeltmesi doğrulandı.
- **Laptop'ta bırakılan durum:** iPhone zorla paylaşımda (4-1). C920'nin ve belleğin kalıcı paylaşım kayıtları duruyor. Port 4-2'nin AutoBind politikası duruyor.
- **Geri alındı (08:2x):** `usbipd unbind --guid 98e6f7c1…` çalıştırıldı. iPhone 4-1'de `Not shared` durumuna geçti ve Apple sürücüleri çıkar-tak gerekmeden geri yüklendi: `Apple iPhone` (WPD), `Apple Mobile Device USB Device` (WinUSB), `Apple Mobile Device Ethernet`, `usbccgp`. Not: 4-2'nin AutoBind politikası duruyor; iPhone 4-2'ye takılırsa yeniden (zorla olmayan) paylaşıma girer.

---

# Dahili kamera (Chicony 04f2:b711, "HD Webcam") — görüntü gelmiyor (2026-10-18 08:49–09:10)

- **Belirti:**
  - Kamera sunucuda hatasız tanınıyor: Camera ve DFU aygıtları `CM_PROB_NONE`.
  - MSMF ile kare gelmiyor. DirectShow ile saniyede ~1 kare geliyor, kareler **siyah** (parlaklık ≈ 0).
- **Yerel denetim:** aynı kamera laptop'ta Windows Kamera uygulamasında net görüntü verdi. Sorun aktarımda.
- **Kameranın tanımları** (USBView `/saveall`, laptop):
  - Görüntü akışı arayüzü 1, IN uç noktası 0x81, isochronous.
  - Alternatif ayarlar: 1 → 128 B, 2 → 512 B, 3 → 1020 B (mikroçerçevede **1** işlem); 4 → 2×768, 5 → 2×1020 (**2** işlem); 6 → 3×896, 7 → 3×1020 (**3** işlem, yüksek bant genişliği).
  - Biçimler: MJPG ve YUY2; her biri 160×120'den 1280×720'ye.
- **Biçim/çözünürlük taraması** (sunucuda, DirectShow, tünel + ev ağı):

  | Biçim | Sonuç |
  |---|---|
  | MJPG 160×120 | 23,8 fps, görüntü var |
  | MJPG 176×144 | 19,5 fps, görüntü var |
  | MJPG 320×240 | 4,2 fps, görüntü var |
  | MJPG 352×288 | 1,2 fps |
  | MJPG 640×360 / 640×480 / 1280×720 | siyah, ~1 fps |
  | YUY2, her boyut (160×120 dahil) | siyah, ~1 fps |

- **Yorum [Varsayım — hangi tarafta olduğu ayrılmadı]:**
  - Akış, kameranın mikroçerçevede 2–3 işlemli (yüksek bant genişlikli) isochronous ayarlarına geçtiğinde kesiliyor.
  - Ham veri hızı tek başına açıklamıyor: C920 aynı yoldan 1080p MJPG'de 10–14 fps taşıdı.
  - Olası sorumlular: gönderen taraftaki usbipd-win/VBoxUSB ya da alan taraftaki usbip-win2'nin yüksek bant genişlikli isochronous paket işleyişi.
  - Web'de usbipd-win veya usbip-win2'ye özgü bir kayıt bulunamadı.
- **Ayırt etmek için sonraki deneme [Ölçülecek]:** aynı kamerayı Linux usbip-host ile (ör. Raspberry Pi ya da Linux makine) paylaşıp usbip-win2 ile almak. Akış gelirse sorun usbipd-win/VBoxUSB'de, gelmezse usbip-win2'dedir.
- **Kapanış:** kamera sunucudan ayrıldı, laptop'ta paylaşımı kaldırıldı (`Not shared`). Laptop'ta açılan Kamera uygulaması kapatıldı.
- **Güncelleme (09:12–09:35):** sorumlu taraf ayrıldı → aşağıdaki "Dahili kamera — sorumlu taraf" bölümü. Yukarıdaki yorum ve "kayıt bulunamadı" notu o bölümle düzeltildi.

---

# Dahili kamera — sorumlu taraf: gönderen (usbipd-win 5.3.0 + VBoxUSB) (2026-10-18 09:12–09:35)

**Sonuç:** Kusur **gönderen taraftadır (usbipd-win 5.3.0 / VBoxUSB 7.2.x)**. Gönderen, kameranın isochronous uç noktasını gereken hızın **1/8'iyle** sürüyor: mikroçerçevede (125 µs) bir paket yerine **milisaniyede bir paket**. Kameranın tamponu taşıyor, kamera her paket başlığına hata bitini basıyor, kareler bozuk/siyah geliyor. Aynı kusur iki farklı alıcıda (Linux vhci-hcd ve usbip-win2) birebir aynı eşikte görüldü; usbip-win2'ye ayrıca bir kusur yüklemeyi gerektiren bir bulgu yok.

**Yöntemden sapma:** Görevdeki ileri yön (Linux usbip-host → usbip-win2) yapılamadı, ters yön yapıldı. Gerekçe aşağıda "İleri yön neden yapılmadı".

## Düzenek [Ölçüldü]
- **Gönderen:** laptop HopeNB, usbipd-win 5.3.0, kamera 2-5 `usbipd bind` (zorla değil). Laptop'ta yalnız bu paylaşım yapıldı.
- **Alıcı 1 — Linux:** HopeBK'deki mevcut WSL2 Ubuntu (çekirdek 6.18.33.2-microsoft-standard-WSL2; `vhci-hcd`, `uvcvideo`, `usbmon` modülleri çekirdekte hazır). **Hiçbir paket kurulmadı:**
  - `usbip` aracı yerine OP_REQ_IMPORT + `/sys/devices/platform/vhci_hcd.0/attach` yapan küçük betik kullanıldı (`dahili-kamera/vhci_attach.py`).
  - OpenCV yerine saf Python V4L2 mmap çekimi kullanıldı (`v4l2_tara.py`): her biçim/boyutta kare sayısı, hatalı kare (`V4L2_BUF_FLAG_ERROR`), fps, YUYV parlaklığı, son kare ve o anki `bAlternateSetting`.
  - Paket düzeyi kayıt `usbmon` (1u) ile alındı (`usbmon/`, özet `usbmon/OZET.txt`).
- **Alıcı 2 — Windows:** HopeBK usbip-win2 0.9.8.0, `usbip attach -r 192.168.1.108 -b 2-5`, OpenCV 5.0.0 DirectShow taraması (`dshow_tara.py`).
- **Ağ:** iki alıcı da **doğrudan ev LAN'ı** (192.168.1.108:3240); tünel yok. Böylece karşılaştırma alıcıya karşı alıcıdır, tünele karşı LAN değil.
- Linux'un gördüğü tanımlar eksiksiz: alt 3 = `0x03fc` (1×1020), alt 5 = `0x0bfc` (2×1020), alt 7 = `0x13fc` (3×1020), hepsi `bInterval 1` (`desc_ozet.py`). Yüksek bant genişliği bitleri karşıya ulaşıyor.

## Tarama sonuçları [Ölçüldü]

| Biçim | Linux alıcı (WSL2, 6 sn) | Seçilen alt | Windows alıcı (usbip-win2, LAN, 6 sn) |
|---|---|---|---|
| MJPG 160×120 | **29,4 fps**, hatasız, görüntü var | 2 (512 B) | **23,6 fps**, parlaklık 123, görüntü var |
| MJPG 176×144 | **29,4 fps**, hatasız, görüntü var | 2 | **22,7 fps**, parlaklık 89 |
| MJPG 320×240 | 0,3–1,0 fps, karelerin %97–99'u hatalı | 2 | **22,6 fps**, parlaklık 88, görüntü var |
| MJPG 352×288 | 0 kare, hepsi hatalı | — | 2,1 fps |
| MJPG 640×360 / 640×480 / 1280×720 | 0 kare, hepsi hatalı | 3 / 3 / 6 | siyah (parlaklık 0), ~1 fps |
| YUY2 160×120 | 0 kare, hepsi hatalı | 2 | ~1 fps, kare **bozuk** (renkli dikey çizgiler, görüntü yok; parlaklık 76) |
| YUY2 176×144 … 1280×720 | 0 kare, hepsi hatalı | 2 … 7 | siyah (parlaklık 0–2,5), ~1 fps |

- Kareler göz ile açıldı (`dahili-kamera/kare/`):
  - Linux MJPG 176×144 ve 320×240 (hatasız 4 kareden biri): gerçek oda görüntüsü.
  - Windows MJPG 320×240: gerçek görüntü. MJPG 640×480: tamamen siyah. YUY2 160×120: bozuk çizgili desen.
- Windows'un 320×240'ta hangi alt ayarı seçtiği ölçülmedi. Linux 320×240 için alt 2'yi (512 B) seçti; Windows'un daha büyük bir alt ayar seçmiş olması iki alıcı arasındaki tek farkı açıklar **[Varsayım]**.
- Kamera yalnız 30 fps sunuyor: `VIDIOC_S_PARM` ile 5/10/15 fps istendi, sürücü her seferinde 30 fps'e döndürdü. Bu yüzden "düşük kare hızında çalışıyor mu" sınaması yapılamadı.

## Paket düzeyi kanıt (usbmon, Linux alıcı) [Ölçüldü]
1. **Alıcı yeterince istek kuyruğa koyuyor.** uvcvideo aynı anda **5** ISO isteği gönderiyor, her biri **32 paket**. Bu, 32 × 125 µs = **4 ms**'lik veri yolu süresi demek.
2. **Gönderen her isteği ~32 ms'de tamamlıyor.** Ardışık tamamlanma aralığının medyanı her biçimde **31,95–32,03 ms** (14 kayıt, 135–165 istek). Yani 32 paket 32 ms'de geliyor: **milisaniyede 1 paket**. Olması gereken mikroçerçevede 1 paket (8 kat hızlı).
3. **Kamera tampon taşmasını kendisi bildiriyor.** Başarısız ayarlarda paketlerin çoğu 12–14 baytlık yalnız başlık; başlık bayrağı `0xcc/0xcd`. Bu, UVC yük başlığında **ERR (0x40)** biti demek. Çalışan ayarlarda bayrak `0x8c/0x8d` (ERR yok).
4. **Eşik bant genişliği hesabıyla birebir tutuyor.** Gönderenin verebildiği hız = paket boyu × 1000/sn:

   | Biçim (30 fps) | Gereken | Alt / gönderenin sınırı | Sonuç |
   |---|---|---|---|
   | MJPG 160×120 (ort. 6,1 KB/kare) | ~184 KB/s | alt 2 / 512 KB/s | çalışıyor |
   | MJPG 176×144 (7,4 KB) | ~222 KB/s | alt 2 / 512 KB/s | çalışıyor |
   | MJPG 320×240 (~19 KB) | ~570 KB/s | alt 2 / 512 KB/s | sınırda, %97–99 hatalı |
   | YUY2 160×120 (38,4 KB) | 1,15 MB/s | alt 2 / 512 KB/s | çalışmıyor |
   | YUY2 640×480 (614 KB) | 18,4 MB/s | alt 7 / 3,06 MB/s (olması gereken 24,5 MB/s) | çalışmıyor |

   - "Yüksek bant genişlikli ayarlarda bozuluyor" gözlemi bu yüzden doğru ama eksikti: kusur alt ayara bağlı değil, gönderenin **1/8 hız sınırına** bağlı. Alt 2'de bile sınır aşılınca (YUY2 160×120) bozuluyor.

## Kök neden — kaynak kodu [Kaynakta okundu; dalın seçildiği zamanlamadan çıkarım]
- **usbipd-win 5.3.0** (`Usbipd/AttachedEndpoint.cs`, `HandleSubmitIsochronousAsync`): her USB/IP ISO isteğini "VBoxUSB ioctl başına en çok 8 paket kabul ediyor" diyerek 8 paketlik VBoxUSB isteklerine bölüyor.
- **VBoxUSB** (`src/VBox/HostDrivers/VBoxUSB/win/dev/VBoxUsbRt.cpp`, VirtualBox): ISO isteklerini ASAP yerine kendisi zamanlıyor.
  - Laptop'ta yüklü sürücü: `C:\Windows\System32\drivers\VBoxUSB.sys` **7.2.2.170484** (usbipd-win'in getirdiği sürüm).
  - Zamanlama bloğu `v7.2.2` ve `v7.2.4` etiketlerinde ve `main`'de **birebir aynı** (`diff` ile karşılaştırıldı).
  - Yüksek hızlı aygıtta sonraki isteği **1 çerçeve** sonraya koyuyor (8 paket = 1 ms, tam hız).
  - Aygıtı yüksek hızlı saymazsa (`bcdUSB < 0x300 && !fIsHighSpeed`) sonraki isteği **paket sayısı kadar çerçeve** sonraya koyuyor (8 paket → 8 ms).
  - Alıntı: `dahili-kamera/VBoxUsbRt_zamanlama_alinti.txt`.
- Ölçülen 8 paket / 8 ms adımı **ikinci dalla** birebir örtüşüyor. Yani VBoxUSB bu kamerayı (USB 2.0, bcdUSB 0x0201, High Speed) yüksek hızlı saymıyor.
  - **Neden (09:45'te bulundu ve ölçüldü):** `fIsHighSpeed` hiç sorgulanmıyor; `IsDeviceHighSpeed` FALSE dönmüyor. Ayrıntı aşağıda, "USB 2.0 yüksek hız düzeltmesi" bölümünde.
- **Yerel denetim:** aynı kamera laptop'ta Windows Kamera'da tüm çözünürlüklerde çalışıyor. Donanım ve laptop'un USB denetleyicisi tam hızı sağlayabiliyor; kayıp VBoxUSB yolunda.
- **C920 için yan sonuç [Varsayım]:** C920'nin aynı yoldan 1080p MJPG'de 10–14 fps'te kalması da aynı sınıra uyuyor (3×1024 B × 1000/sn ≈ 3 MB/s). C920 sıkıştırılmış akışta taşmayı kare atlayarak tolere ediyor olabilir.

## İleri yön (Linux usbip-host → usbip-win2) neden yapılmadı
- Kamera laptop'un içinde; Raspberry Pi'ye ya da başka bir Linux makineye takılamaz. Linux'un laptop'ta çalışması gerekiyor.
- **Laptop'ta WSL yok.** Kurmak indirme gerektiriyor (kullanıcı onayı yok).
- **Laptop'taki VirtualBox 7.2.4 VM'ine USB aktarımı da aynı VBoxUSB.sys'i ve aynı zamanlama kodunu kullanır.** VM içinde de aynı 1/8 sınırı beklenir; usbip-win2'yi ayırt etmez.
  - Laptop'taki tek VM (AP_r1, OpenWrt) kullanıcının; ona dokunulmadı.
- **Çıplak donanımda Linux canlı açılışı** (HopeBK'deki Kali Live ISO ile) temiz bir yol, ama kullanıcının laptop başında olmasını gerektiriyor ve SSH erişimi açılış süresince kopar.
- **Sonuç:** usbip-win2'nin yüksek bant genişlikli ISO'yu doğru aldığı **olumlu olarak doğrulanmadı**. Ancak gözlenen kusuru açıklamak için usbip-win2'ye gerek yok: Linux alıcı aynı eşikte aynı biçimde bozuldu.
- **Güncelleme (10:0x):** usbip-win2 olumlu olarak doğrulandı. Gönderen düzeltildikten sonra usbip-win2, alt 7'de (3×1020) YUY2 640×480'i 29,0 fps aldı; bütün ayarlar tam hızdaydı. Bkz. "USB 2.0 yüksek hız düzeltmesi". İleri yön testine gerek kalmadı.

## GitHub kayıtları (2026-10-18'de arandı)
- **dorssel/usbipd-win:**
  - [#1006](https://github.com/dorssel/usbipd-win/issues/1006) — **açık** (2024-08-05), "Webcam cannot take image/video at resolutions >= 1280x720 if connected to a USB2 port".
    - Aynı belirti: USB2 portundaki web kamerası yüksek çözünürlükte çalışmıyor. Linux sunucuyla çalışıyor, USB 3.2 portunda kısmen çalışıyor.
    - Bakımcının yanıtı genel bir performans açıklaması: VirtualBox sürücüsü üzerinden kullanıcı kipine gidip gelme maliyeti. VBoxUSB'nin zamanlama dalı kayıtta geçmiyor.
  - [#658](https://github.com/dorssel/usbipd-win/issues/658) — açık (2023-07-20), yüksek çözünürlüklü web kamerasında `VIDIOC_DQBUF` "Resource temporarily unavailable". Yanıt yok.
  - [#530](https://github.com/dorssel/usbipd-win/issues/530) — açık; alternatif ayarla isochronous uç noktası. OUT yönü ve stall; bu kusurla doğrudan ilgili değil.
- **vadimgrn/usbip-win2:** bu belirtiye uyan kayıt bulunamadı ("isochronous", "webcam", "camera" araması).
  - [#2](https://github.com/vadimgrn/usbip-win2/issues/2) — kapalı (2021); eski UDE sürücüsüne ait, sürücü kaldırıldığı için kapanmış.
  - [#200](https://github.com/vadimgrn/usbip-win2/pull/200) — açık; 0.9.8.1'deki ses aygıtı `StartFrame`/`QueryBusTime` sorunu. Bizdeki 0.9.8.0'da ve video için geçerli değil.

## Milas için anlamı
- Annenin bilgisayarı usbipd-win ile gönderdiği sürece, USB 2.0 web kameraları bu sınıra takılır.
  - Sıkıştırılmış (MJPG), düşük bant genişlikli ayarlar çalışır.
  - Sıkıştırılmamış (YUY2) ve orta/yüksek çözünürlükler bozulur.
- ~~Çözüm yolları [Varsayım, denenmedi]~~ → **çözüldü**, bkz. "USB 2.0 yüksek hız düzeltmesi". Sürücüye dokunmak gerekmedi.

## Kapanış (09:35)
- HopeBK usbip-win2 portu ayrıldı (`detach -p 1`).
- WSL Ubuntu kapatıldı (`wsl --terminate`); yüklenen modüller onunla gitti. WSL'de paket kurulmadı; `/tmp` tmpfs olduğu için usbmon geçici kopyaları da kalmadı (betikler Windows tarafında).
- Laptop'ta `usbipd unbind --busid 2-5` çalıştırıldı. Kamera `Not shared`; laptop'ta HD Webcam ve Camera DFU aygıtları OK.
- Laptop'ta başka değişiklik yapılmadı; kurulum ya da indirme yok.
- Testten önce de açık olan iki USBReDirector arayüzüne (HopeBK sunucu, otomatik bağla kapalı; laptop istemci) dokunulmadı.
- Betikler, sonuçlar, usbmon kayıtları ve örnek kareler: `tests/saha/dahili-kamera/`.

---

# USB 2.0 yüksek hız düzeltmesi — usbipd-win `GET_DEVICE` çağırmıyor (2026-10-18 09:43–10:10)

**Snapshot (düzeltme öncesi):** git etiketi `snapshot-20261018-dahili-kamera` (commit 5780485). Bağımsız kopyalar ve makine durum kayıtları `D:\CODE\Claude\USBReDirector_snapshots\` altında, geri dönüş adımları `GERI-DONUS.md`'de. Laptop'ta Windows geri yükleme noktası #179 alındı.

## Kök neden [Kaynakta okundu + ölçüldü]
- VBoxUSB `fIsHighSpeed` bayrağını **yalnız** `SUPUSB_IOCTL_GET_DEVICE` işleyicisinde dolduruyor (`VBoxUsbRt.cpp`, `vboxUsbRtDispatchGetDevice`). Kaynaktaki yorum: "Even if we don't return it, we need to query the HS flag for later use".
- **usbipd-win 5.3.0 bu ioctl'ü hiç çağırmıyor.** Kod `GET_VERSION`, `USB_CLAIM_DEVICE`, `SEND_URB`, `USB_SET_CONFIG`, `USB_SELECT_INTERFACE` ve `USB_CLEAR/ABORT_ENDPOINT` çağrılarını yapıyor (`VBoxUsb.cs`, `AttachedEndpoint.cs`).
  - VirtualBox bu çağrıyı kendisi yaptığı için VirtualBox'ta sorun yok.
  - usbipd-win'de bayrak sıfır kalıyor. Sonuç olarak **her USB 2.0 yüksek hızlı aygıtın** ISO akışı, her makinede tam hızlı aygıt gibi 1/8 hızla zamanlanıyor. Bu genel bir kusur, bu laptopa ya da bu kameraya özgü değil.
- **Kapsam:** bayrak yalnız ISO zamanlama dalında okunuyor. Bulk (bellek), interrupt (klavye/fare) ve control aktarımları ile tam hızlı ve USB 3 aygıtlar bu kusurdan etkilenmiyor (kaynak).
- **Erişim:** VBoxUSB aygıt dosyası birden çok kez açılabiliyor (`vboxUsbRtCreate` koşulsuz başarılı dönüyor). `GET_DEVICE` sahip olmayanlara da açık. usbipd-win dosyayı okuma/yazma paylaşımıyla açıyor, bu yüzden ikinci bir tutamak çakışmıyor.
  - Yetkisiz (Medium bütünlük) belirteçle de çalıştığı ölçüldü (`dahili-kamera/yetki.ps1`).

## Kanıt [Ölçüldü]
1. **usbmon, Linux alıcı, aynı bağlantıda önce/sonra.** Laptop'ta `dahili-kamera/hs_ayarla.ps1` ile `GET_DEVICE` çağrıldı.

   | | 32 paketlik isteğin tamamlanma aralığı (medyan) | Paket boyu (alt 7) |
   |---|---|---|
   | Önce | 31,99–32,01 ms | 12–14 B, yalnız başlık |
   | Sonra | **4,00 ms** | 3060 B'ye kadar (3×1020) |

   - Linux alıcıda (uvcvideo, 5 istek = 20 ms kuyruk) kareler gelmeye başladı (YUYV 640×480 3,7 fps, parlaklık 109), ama hâlâ çoğu hatalı. Wi-Fi gecikmesi 20 ms'lik kuyruğu aşınca boşluk oluşuyor **[Varsayım]**.
2. **Windows alıcı (usbip-win2, doğrudan LAN), DirectShow taraması, elle çağrı sonrası** (`win_lan_hs_elle-20261018.json`): **bütün ayarlar tam hız.**
3. **Uygulama düzeltmesiyle, elle çağrı olmadan** (`win_lan_hs_uygulama-20261018.json`). Kamera ayrılıp yeniden bağlandı; bu, VBoxUSB aygıt uzantısını sıfırdan kurar.

   | Biçim | Düzeltme öncesi (LAN) | Düzeltme sonrası (LAN, uygulama) |
   |---|---|---|
   | MJPG 160×120 … 320×240 | 22–24 fps | 29,1–29,2 fps |
   | MJPG 352×288 | 2,1 fps | 29,1 fps |
   | MJPG 640×360 / 640×480 / 1280×720 | siyah | **29,1 fps** |
   | YUY2 160×120 … 640×480 | siyah / bozuk | **29,0–29,2 fps** |
   | YUY2 1280×720 | siyah | **9,5 fps** — kameranın kendi sınırı: bu modda tek kare aralığı 100 ms (10 Hz) bildiriyor (laptop USBView dökümü `usb.xml`) |

   - Kareler göz ile açıldı: MJPG 1280×720, YUY2 640×480 ve YUY2 1280×720 net, gerçek görüntü (`dahili-kamera/kare_hs/`).
4. **mTLS tüneli, ev ağı, istemci sunucunun yerel adresine bağlı** (`192.0.2.173:47240`, `win_tunel_lan_hs-20261018.json`): **bütün ayarlar tam hız** (MJPG 29,0–29,1; YUY2 29,0–29,2; YUY2 720p 9,4 fps). İstemci penceresinde tünel 18,5 MB/s (`kare_hs/istemci_tunel_lan.png`). Tünel kodu tam akışı taşıyor.
5. **mTLS tüneli, router üzerinden dolaşan yol (hairpin)** (`203.0.113.10:47240`, `win_tunel_hairpin_hs-20261018.json`): **düzensiz.**
   - Bazı ayarlar 29 fps (MJPG 176×144, 640×480, 1280×720; YUY2 176×144, 320×240).
   - Diğerleri 1–23 fps (ör. MJPG 320×240 1,0 fps; YUY2 640×480 1,6 fps).
   - Tünel RTT'si en fazla 853 ms.
   - Doğrudan yerel adreste aynı tünel tam hız verdiği için sebep, router'ın dolaşan NAT yolundaki gecikme/kapasite **[Varsayım]**. Gerçek kullanımda trafik dolaşmaz, internetten geçer.

## Ürün değişikliği (v0.5 istemci)
- `src/Redirector.App/VBoxUsbHighSpeed.cs` (yeni):
  - VBoxUSB aygıt arayüzü (`{00873fdf-cafe-80ee-aa5e-00c04fb1720b}`) geldiğinde `CM_Register_Notification` ile hemen haber alıyor.
  - Ayrıca saniyede bir yoklama yapıyor, ama yalnız yeni bağlanan aygıtlarda ioctl çağırıyor.
  - Her yeni VBoxUSB aygıtında `GET_DEVICE` (0x22980C) çağırıyor. Günlüğe "High-speed fix applied: serial …" yazıyor; hata her aygıt için bir kez yazılıyor.
- `ClientForm.cs`: istemci açılışta düzeltmeyi başlatıyor, her saniyede yoklamayı çağırıyor, kapanışta bildirimi bırakıyor (6 satır).
- Yönetici yetkisi gerekmiyor. Sunucu tarafında (usbip-win2) değişiklik yok.
- **Kurulum:** laptop'ta `C:\Users\hopeh\usbredirector\gui\` güncellendi (exe yolu aynı, GlassWire izni korunuyor). Eski ikililer `gui\yedek-v05-hs-oncesi\` klasöründe.
- HopeBK'deki `app/USBReDirector/` güncellenmedi: sunucu rolü çalıştığı için dosyalar kilitli. Bu düzeltme yalnız istemci rolünde gerekiyor.

## Kapanış (10:10)
- HopeBK usbip-win2 portu ayrıldı.
- Laptop'ta `usbipd unbind --busid 2-5` çalıştırıldı: kamera `Not shared`, HD Webcam ve Camera DFU OK.
- Laptop istemcisinin sunucu adresi eski haline (`203.0.113.10:47240`) döndü. İstemci yeni sürümle çalışıyor.
- Geçici zamanlanmış görevler silindi. WSL Ubuntu kapatıldı.

## Ölçülmeyenler — sonradan ölçüldü (2026-10-18 10:16–11:03)

**Düzenek:**
- Sunucu: HopeBK arayüzü (sunucu rolü, 47240) ve usbip-win2.
- İstemci: laptop arayüzü v0.5, düzeltmeli.
- **Düzeltmesiz ölçüm aynı oturumda alındı:**
  - Laptop arayüzü geçici olarak kapatıldı. İnternette bunun yerine CLI tünel istemcisi kullanıldı; o düzeltmeyi uygulamaz.
  - Aygıt ayrılıp yeniden bağlandı. Bu, VBoxUSB aygıt uzantısını sıfırdan kurar; böylece `GET_DEVICE` çağrılmamış olur.
- Sonuçlar, kareler ve telemetri: `tests/saha/hs-olcum/`.

### 1. C920 (046d:08e5), doğrudan LAN, aynı ışıkta önce/sonra [Ölçüldü]
Ölçüm, ADIM0 taban çizgisiyle aynı betikle yapıldı: `kamera_test.py`, ayar başına 6 sn. Turlar sırayla düzeltmeli, düzeltmesiz, düzeltmeli koştu (10:17–10:28).

| Arka uç / ayar | 17.10 taban (düzeltme yok) | Bugün düzeltmesiz | Bugün düzeltmeli (2 tur) |
|---|---|---|---|
| MSMF 640×480 | 12,1 | 12,6 | 15,0 / 15,0 |
| MSMF 1280×720 MJPG | 11,2 | 11,7 | **27,9 / 28,3** |
| MSMF 1920×1080 MJPG | 14,6 | 15,7 | **25,3 / 25,0** |
| DSHOW 640×480 | 4,5 | 4,5 | **29,1 / 29,9** |
| DSHOW 1280×720 MJPG | 1,3 | 1,5 | 10,0 / 10,1 |
| DSHOW 1920×1080 MJPG | 1,2, kare siyah | 1,2, kare siyah | 4,3 / 4,6, görüntü var |

- Düzeltmesiz tur 17.10 değerlerini tekrarladı. ADIM0'daki "C920 loş ışıkta fps düşürüyor olabilir" açıklamasına gerek kalmadı: C920'nin düşük fps'i de bu kusurdan geliyordu.
- `dshow_tara.py` (düzeltmeli, önce boyut sonra FOURCC):
  - MJPG 160×120 … 1280×720 ve YUY2 160×120 … 640×480: hepsi **26,6–27,0 fps**.
  - YUY2 1280×720: 8,6 fps. Sebebi ayrılmadı; dahili kamerada olduğu gibi kameranın kendi sınırı olabilir **[Varsayım]**.
- MSMF 640×480 düzeltmeyle 15,0 fps'te kaldı; aynı boyut DSHOW'da 29,9 fps verdi. Sebebi ayrılmadı; düzeltmenin bir gerilemesi değil (düzeltmesiz 12,6).
- `kamera_test.py`'nin DSHOW 720p/1080p'de düşük kalmasının sebebi ayrılmadı. Bu betik önce FOURCC'yi, sonra boyutu ayarlıyor; ayar sırası olası sebep **[Varsayım]**.
- Kareler göz ile açıldı: MSMF 1080p ve YUY2 640×480'de gerçek oda görüntüsü var.

### 2. USB bellek (Teclast CoolFlash 23a9:ef18), doğrudan LAN, salt okunur [Ölçüldü]
Test `torbali_okuma.ps1` ile yapıldı: `okuma_test.bin` 128 MB, 1 MB blok, önbelleksiz okuma.

| | zero-copy | SHA-256 (`759D…`) |
|---|---|---|
| 17.10 taban (aynı bellek, LAN) | 4,48 MB/s | eşit |
| Düzeltmeli (10:29) | 4,38 MB/s | eşit |
| Düzeltmesiz, arayüz kapalı (10:39) | 4,25 MB/s | eşit |

- Bulk hız ve bütünlük düzeltmeden etkilenmedi; kaynaktan beklenen de buydu.
- **low-latency turu iki durumda da tamamlanamadı.** Her iki durumda bellek bırakıldıktan sonra laptop'ta yeniden tanınamadı ve fiziksel çıkar-tak gerekti:
  - **Düzeltmeli:**
    - Disk harfi geldi, dosya 60 sn içinde görünmedi; sonradan göründü.
    - Ayırınca bellek laptop'ta `2371:efc0` kimliğiyle yeniden tanındı ve paylaşım dışı kaldı.
    - Sonraki bağlamada usbipd'de `ClaimDeviceOnce` içinde `FileNotFoundException` oluştu.
  - **Düzeltmesiz:** ilk ayırmadan hemen sonra "Device Descriptor Request Failed" (`0000:0002`) ve `Device not found by bus id`.
- Aynı arıza 17.10'da da düzeltme yokken görülmüştü (ADIM0, TUNEL-TEST "Görülen sorunlar"). Arıza **düzeltmeye bağlı değil**.
- Düzeltmenin `GET_DEVICE` çağrısı, usbipd'nin belleği sahiplendiği saniyeye denk geldi (10:30:51, `hs-olcum/istemci_bellek_sonrasi.png`). Bunun arıza sıklığına etkisi tek denemeyle ayrılamaz.

### 3. İnternet (iPhone hotspot, mobil veri) [Ölçüldü]
**Düzenek:**
- Laptop Hope_iPhone'a bağlıydı; sunucu kaynağı 198.51.100.75 olarak gördü. İstemci arayüzü `203.0.113.10:47240` adresine bağlıydı. HopeBK'de bağlama `usbip attach -r 127.0.0.1` ile yapıldı.
- Yönetim için CLI tüneli kullanıldı (47241 → 22, UPnP). Eşleme test sonunda silindi.
- `netsh` komutu laptop'a ulaşmadan laptop Hope_iPhone'a geçmişti; ev Wi-Fi'si üzerinden açılan SSH bu yüzden bağlanamadı. Geçişi kimin ya da neyin yaptığı ölçülmedi.
- "Düzeltmeli" turlarda düzeltmenin bu aygıtlara (2-5, 4-2) uygulandığı arayüz günlüğünden doğrulanamadı; günlük o satırın ötesine kaymıştı. Arayüz bu turlarda çalışıyordu ve aynı sürüm aynı gün LAN'da düzeltmeyi uyguladı.
- RTT ve hız: sunucu arayüzünün telemetrisi saniyede bir örneklendi (`hs-olcum/tel_internet.jsonl`). RTT, kontrol kanalının 5 sn'de bir gönderilen PING'idir.

**Dahili kamera (2-5), `dshow_tara.py`, düzeltmeli (10:48–10:51):**

| Biçim | fps (6 sn) |
|---|---|
| MJPG 160×120 / 176×144 / 320×240 | 3,1 / 1,0 / **7,3** (gerçek görüntü, göz ile bakıldı) |
| MJPG 352×288 / 640×360 / 640×480 / 1280×720 | 1,0 siyah / 1,0 siyah / 2,3 / 1,5 siyah |
| YUY2 160×120 / 640×480 | 3,2 / 1,4 |
| YUY2 diğerleri | 1,0–1,1, siyah (parlaklık 0–1,5) |

- Aynı düzeltmeyle LAN'da bütün ayarlar 29 fps veriyordu.
- Tünel: RTT medyanı **114 ms** (41,6–4.021,6 ms, 43 örnek). Laptop→HopeBK yönü ortalama **0,25 MB/s**, en yüksek **2,29 MB/s**; toplam 54 MB.

**C920, `kamera_saha.py` (MSMF, 15 sn; saha testi 1 ile aynı betik), A-B-A:**

| Tur | 640×480 fps (en uzun boşluk) | 1080p MJPG fps (en uzun boşluk) | RTT medyan / en yüksek | Yükleme ort. / en yüksek |
|---|---|---|---|---|
| Saha testi 1 (düzeltme yok, CLI tünel) | 6,5 (1,7 sn) | 14,2 (4,0 sn) | — | — |
| Saha testi 2 (düzeltme yok, arayüz) | 6,5 (5,8 sn) | 10,8 (4,2 sn) | — | — |
| A1 düzeltmeli (10:53) | 5,9 (6,2 sn) | 9,1 (7,7 sn) | 69 / 1.271 ms | 0,84 / 5,13 MB/s |
| B düzeltmesiz, CLI tünel (10:56) | 3,7 (9,2 sn) | 4,3 (8,8 sn) | 177 / 3.103 ms | 0,31 / 3,84 MB/s |
| A2 düzeltmeli (11:00) | 3,0 (7,0 sn) | 6,3 (3,4 sn) | 92 / 2.397 ms | 0,23 / 1,97 MB/s |

- **İnternette kamera akışını mobil hat belirliyor.** Değerler turdan tura iki kat değişiyor; düzeltmeli ve düzeltmesiz arasında bu dalgalanmadan büyük bir fark yok.
  - 1080p'de A1 ve A2, B'den yüksek; 640×480'de A2, B'nin altında.
  - Düzeltmenin internette gerilettiğine dair bir bulgu yok, kazandırdığı da kanıtlanmadı. Tek hatta 3 tur bunu ayırmaya yetmiyor.
- **Darboğaz bant genişliği değil:** hat anlık 2–5 MB/s taşıdığı halde, 184 KB/s isteyen dahili MJPG 160×120 3 fps'te kaldı.
  - RTT sıçramalarında, alıcının kuyruğa koyduğu ISO istekleri veri yolu süresini kapsayamıyor ve kamera tamponu taşıyor olabilir **[Varsayım]**. Bu açıklama Linux alıcıdaki kuyruk gözlemiyle uyumlu.
  - İnternette kamera için gönderen tarafta ön-okuma (prefetch) ya da daha derin bir kuyruk gerekebilir **[Varsayım]**.
- **Mobil veri:** tünelden yaklaşık **210 MB** geçti (laptop→HopeBK 199,5 MB, ters yön 10,4 MB; 10:47–11:03).

### Kalanlar
- **Yarış penceresi:** düzeltme, aygıt VBoxUSB'ye geçtikten sonra yapılıyor.
  - Kameralarda sorun görülmedi.
  - Bellekte `GET_DEVICE` çağrısı sahiplenmeyle aynı saniyeye düştü (yukarıda).
  - Kalıcı çözüm, usbipd-win'in `ClaimDeviceOnce` içinde `GET_DEVICE` çağırması. Bu, üst projeye bildirilebilir (kullanıcı kararı).
- **Bellek bırakma arızası:** düzeltmeden bağımsız ve tekrarlanabilir; 17–18.10'da 4 kez görüldü. Milas ajanının bu durumu algılayıp "belleği çıkarıp takın" demesi gerekiyor.
- **iPhone:** gerileme ölçülmedi.
- **İnternet ISO akışı:** daha uzun ve tekrarlı ölçüm gerekiyor; asıl ölçüm Milas'ın sabit hattında yapılmalı.

### Kapanış (11:03)
- **HopeBK:**
  - usbip portu ayrıldı.
  - Yönetim tünel sunucusu durduruldu.
  - 47241 eşlemesi `upnp unmap` ile silindi. `upnp probe` çıktısında yok; 47240, arayüzün kendi eşlemesi olarak duruyor.
- **Laptop:**
  - `usbipd unbind --busid 2-5`: kamera `Not shared`.
  - Wi-Fi yeniden Hope5Ghz_Wi-Fi5'e bağlandı.
  - `milas-ssh` ve `milas-usb` CLI istemcileri durduruldu.
  - Geçici `gui_ab.ps1` silindi; geçici zamanlanmış görev kalmadı.
  - İstemci arayüzü çalışıyor (oturum 1). Test sırasında 3 kez kapatılıp açıldı; sunucu adresi değişmedi (`203.0.113.10:47240`).
  - `tunel\` klasöründeki `istemci-milas-*.log` ve `tel-milas-*.json` dosyalarının üzerine yazıldı.
- C920 (4-2) ve bellek (4-1) laptop'ta takılı. İkisinin de kalıcı paylaşımı önceden vardı.

## Dahili kamera: uzun süreli akış, hairpin ve yerel yol (2026-10-18 12:25–12:32) [Ölçüldü]
Kullanıcının bildirdiği sorun: "HD webcam 5–10 sn çalışıp görüntü kitleniyor". O sırada laptop ev ağındaydı, ama istemci sunucuya router'ın dış adresinden (`203.0.113.10:47240`, hairpin) bağlıydı.

**Ölçüm:**
- Betik: `uzun.py`. MSMF, MJPG 1280×720; saniye başına kare sayısı ve aynı kare sayısı kaydedildi.
- İstemci v0.5 + yüksek hız düzeltmesi.
- Bağlama sunucu arayüzünden yapıldı.

| Yol | Sonuç | Tünel (laptop→HopeBK) |
|---|---|---|
| Hairpin (`203.0.113.10`) | 29 sn boyunca ~30 fps, **30. sn'de kare tamamen kesildi**, geri gelmedi | Kamera uygulamasıyla ~240 KB/s |
| Yerel (`192.0.2.173`) | 90 sn boyunca 29–31 fps, kesinti yok | Kamera uygulamasıyla 3,7–4,5 MB/s |

**Ek gözlemler:**
- Kesilme anında bağlantı ayaktaydı ve aygıt bağlı kaldı (`usbip port`, `usbipd list` "Attached"). İki makinenin olay günlüğünde USB/usbipd hatası yoktu.
- Yerel yolda Windows Kamera uygulaması 70 sn boyunca canlı görüntü verdi. 20 sn arayla alınan kareler birbirinden farklıydı.
- Kamerayı aynı anda iki program kullanınca (Kamera uygulaması + OpenCV) 640×480 bile 2,5 fps'e düştü.
- Her yol için tek ölçüm var.

**5G (iPhone hotspot) ölçümü, 12:37:**
- Laptop 12:33:59'da ev ağından koptu. 12:34:35'te `198.51.100.75` adresinden (mobil hat) yeniden bağlandı, webcam 12:34:50'de bağlandı.
- Windows Kamera uygulamasında görüntü donmuş: 16 sn arayla alınan 3 kare birebir aynı (farklı piksel %0,0).
- Tünel 130–245 KB/s, RTT 92–280 ms.

**Değerlendirme:**
- Donma yalnız hairpin yolunda değil, 5G'de de görüldü. Yalnız yerel yolda (RTT ~2 ms) görülmedi.
- Donmuş durumda bile tünelden ~240 KB/s geçiyor. Akış kesilmiyor, ama tam kare oluşmuyor.
- Takıldıktan sonra kendiliğinden toparlanmıyor.
- Tetikleyicinin gecikme sıçraması olması, yan oturumun "ISO istek kuyruğu RTT'yi kapsayamıyor" açıklamasıyla uyumlu **[Varsayım]**.

# Dahili kamera donması — kök neden (2026-10-18 12:42–12:56)

**Sonuç:**
- Alıcının ISO kuyruğu 256 ms. Ağ bundan uzun takılırsa laptop'ta kameraya istek kalmıyor ve kameranın tamponu taşıyor.
- Bu kamera (Chicony 04f2:b711) taştıktan sonra her paket başlığına UVC ERR bitini basıyor. Bir daha görüntü göndermiyor; hat tamamen düzelse bile akış yeniden başlatılana kadar böyle kalıyor.
- Windows (usbvideo) akışı kendiliğinden yeniden başlatmıyor.
- "5–10 sn çalışıp kitleniyor" belirtisi buradan geliyor.

## Yöntem
- **`iso-donma/usbip_tap.py`:** HopeBK'de usbip-win2 ile tünelin yerel ucu (127.0.0.1:3240) arasına giren kayıt vekili.
  - Bağlama `usbip -t 3241 attach -r 127.0.0.1 -b 2-5` ile yapıldı.
  - Her parçayı zaman damgasıyla yazıyor.
  - İsteğe bağlı olarak alıcı→gönderen yönünü belirli bir an ve süre için bekletiyor; bu, kontrollü bir ağ takılmasının yerini tutuyor.
- **`iso-donma/usbip_coz.py`:** USB/IP iletilerini ayrıştırıyor; CMD/RET_SUBMIT, ISO tanımlayıcıları ve UNLINK.
  - Saniye başına şunları basıyor: istek sayısı, açık istek, gecikme, paket durumları, yalnız başlıklı paketler, yük, UVC ERR (bayrak 0x40) ve EOF sayısı.
- **`iso-donma/denetim.py`:** denetim isteklerinin kurulum paketlerini çözüyor.
- Kare sayımı: OpenCV MSMF, MJPG 1280×720.
- Laptop 5G testinde Hope_iPhone'daydı. Ev ağı testlerinde Hope5Ghz_Wi-Fi5'teydi ve istemci 192.0.2.173:47240'a bağlıydı.

## Bulgular [Ölçüldü]
1. **Alıcının kuyruğu:**
   - usbip-win2 üzerinden usbvideo aynı anda **16** ISO isteği açık tutuyor.
   - Her istek **128 paket** (16 ms), yani **256 ms**'lik veri yolu süresi.
   - Kararlı durumda istek başına gecikme 255–256 ms. İstekler laptop'ta neredeyse kuyruğun tamamı kadar bekliyor.
2. **Ev ağı, takılma yok:**
   - 30 sn boyunca saniyede 62–63 istek, ~8.000 paket ve 3,3–4,3 MB yük geldi.
   - Saniyede 30 EOF; ERR yok.
3. **Ev ağı, 500 ms bekletme** (`kayit_lan_bekletme_125021.bin`):
   - Bekletmenin hemen ardından paketlerin hepsi 14 bayt (12 bayt UVC başlığı) ve hepsinde ERR biti.
   - Sonraki 50 sn boyunca hat kusursuzdu: saniyede 62–63 istek, gecikme 255–256 ms, bütün paket durumları 0.
   - Buna rağmen **ERR hiç kalkmadı**; saniyede 30 EOF sürdü, yük ise ~15 KB/s.
4. **Eşik** (`kayit_lan_esik_125306.bin`, aynı akışta):
   - **150 ms** bekletme: paket düzeyinde hiçbir etkisi olmadı (ERR 0, EOF 29–31/sn).
   - **400 ms** bekletme: ERR başladı ve kaydın sonuna kadar (45 sn) sürdü.
5. **5G** (`kayit_5g_124225.bin`):
   - Kamera gerçek veri göndermeye başlayınca (istek başına 60–80 KB, ~4,4 MB/s) gecikme 1 sn içinde 75 ms'den **843 ms**'ye çıktı.
   - 17,58 sn'de ERR başladı. Hat rahatlayıp saniyede 63 isteğe dönmesine rağmen 100 sn boyunca sürdü.
   - Bu, 5G yüklemesinin 720p MJPG'yi taşıyamamasından kaynaklanan bir takılmayla uyumlu.
6. **Her yeni akış temiz başlıyor:** üç kayıtta da akış açılışında ERR yok.
   - Uygulamayı kapatıp açmanın birkaç saniye görüntü vermesi bununla uyumlu.
7. **Akış açılışında usbvideo'nun gönderdikleri:**
   - VS PROBE/COMMIT (34 bayt).
   - `SET_INTERFACE` alt 6. Kamera tanımına göre bu, mikroçerçevede 3×896 B'lik ayar.
   - Kamera uygulaması yüz takibi için birim 1'e CS 20 (UVC 1.5 Region of Interest) denetimlerini gönderiyor.
   - Akış süresince `VS_STREAM_ERROR_CODE` sorgusu ya da yeniden başlatma gönderilmedi.

## Değerlendirme
- **Tetikleyici:** ~250 ms'den uzun herhangi bir ağ takılması. Hairpin yolu ve 5G bunu üretiyor; ev ağında doğrudan yerel adres üretmedi.
- **Kalıcılık:** kameranın kendisi.
  - ERR bitini kamera basıyor.
  - Kameranın neden kendini temizlemediği bilinmiyor. UVC belirtimine uygun mu, bu kameraya mı özgü, ölçülmedi.
  - Laptop'ta yerel kullanımda USB denetleyicisi hiç aç kalmadığı için görülmüyor **[Varsayım]**.
- **Çözüm yolları [Varsayım, denenmedi]:**
  - **Gönderen tarafta ön-okuma:** istemci tüneli ISO IN istekleri için laptop'ta usbipd'ye kendi derin kuyruğunu açık tutar (ör. 1–2 sn). Kamera ağdan bağımsız olarak hep servis edilir; alıcının istekleri tampondan yanıtlanır.
    - Takılmayı kökten önler.
    - Bedeli, tampon kadar ek görüntü gecikmesi.
    - Ortalama bant genişliği yetmezse yine taşar.
  - **Kendini iyileştirme:** istemci tüneli ERR'li akışı (ör. 300 ms boyunca bütün paketler ERR) algılar ve kamerada akışı yeniden başlatır (`SET_INTERFACE` 0 → son alt ayar, son COMMIT verisi).
    - Takılma birkaç yüz ms'lik bir kesintiye iner.
    - Alıcının usbvideo'su bundan haberdar olmaz.
  - **Düşük çözünürlük / bant genişliği:** 5G'de tıkanmayı azaltır ama tek başına takılmayı önlemez.

## Bırakılan durum
- HopeBK: webcam bağlı değil, flash (4-1) port 1'de. Sunucu arayüzü çalışıyor.
- Laptop: istemci yeniden internet adresinde (`203.0.113.10:47240`), ev Wi-Fi'sinde; 2-5'in AutoBind kuralı duruyor.
- Kayıtlar `tests/saha/iso-donma/*.bin`, toplam ~430 MB.

# ISO ön-okuma — doğrulama (2026-10-18 13:14–13:31)

**Değişiklik:** `src/Redirector.Core/IsoPrefetchRelay.cs` (yeni).
- İstemci tüneli, laptop'ta usbipd ile sunucu arasındaki USB/IP iletilerini çözüyor.
- Alıcının ISO IN isteklerini usbipd'ye iletmiyor. Aynı biçimde kendi isteklerinden 32'sini açık tutuyor; her tamamlanmada hemen yenisini gönderiyor.
- Tamamlanan veri tamponda bekliyor ve alıcının istekleri geldikçe sıra numarası değiştirilerek yanıtlanıyor. Tampon en fazla 64 istek (≈1 sn); dolarsa en eskisi atılıyor.
- `SET_INTERFACE` / `CLEAR_FEATURE` görülünce ön-okuma duruyor ve bekleyen istekler olduğu gibi iletiliyor.
- Ayar: arayüzde `Istemci.IsoOnOkuma` (varsayılan 32), CLI'da `--iso-onokuma` (varsayılan 0).
- Sunucu tarafında değişiklik yok.

**Düzenek:**
- Laptop arayüzü yeni sürümle çalışıyordu.
- Ölçümde HopeBK'deki kayıt vekili (`iso-donma/usbip_tap.py`, bekletme seçeneğiyle) ve MSMF MJPG kare sayımı kullanıldı.
- Ev ağında istemci `192.0.2.173:47240`'a bağlıydı. 5G'de Hope_iPhone hotspot'undaydı (kaynak `198.51.100.75`), istemci `203.0.113.10:47240`'a bağlıydı.

## Sonuçlar [Ölçüldü]

| Deney | Takılma | Sonuç |
|---|---|---|
| Ev ağı, **ön-okuma açık** (`kayit_onokuma_lan_131452.bin`, 720p) | 0,5 sn + 1,0 sn + 1,5 sn | 120 sn boyunca **ERR 0**. Ortalama 29,9 EOF/sn, 3,55 MB/s yük. Kare düşüşü takılmalarda 23–25 / 15 / 18–6 fps; 1–2 sn içinde 26–30 fps'e döndü. |
| Ev ağı, **ön-okuma kapalı** (`kayit_onokumasiz_lan_131819.bin`, 720p) | 0,5 sn | Akış takılmadan sonra **0 kareye indi**. 40 sn boyunca bütün paketler ERR'li geldi (yük 15 KB/s). |
| **5G**, ön-okuma açık (`kayit_onokuma_5g_132859.bin`) | gerçek ağ | 91 sn boyunca **ERR 0**, kalıcı donma yok. 720p: ~1 fps, yük ~505 KB/s, ortanca gecikme ~3,8 sn. 640×480: 1–27 fps, yük ~856 KB/s, ortanca gecikme ~1 sn. |

- **Laptop günlüğü (ev ağı deneyi):** `ISO prefetch ep 1: started (128 packets per request, 32 requests ahead)` ve `7504 completions, 7489 served, 15 dropped (buffer max 64)`.
  - "Failed completions in a row" uyarısı yok.
  - 15 atılan istek (≈240 ms) 1,5 sn'lik takılmaya denk geliyor.
- **Değerlendirme:**
  - Ön-okuma, kameranın takılıp kalmasını hem ev ağındaki kontrollü takılmalarda hem 5G'de önledi.
  - 5G'de kalan kısıt bant genişliği: 720p MJPG ~3,5 MB/s istiyor, bağlantı o sırada ~0,5–0,9 MB/s taşıdı. Bunun 5G yükleme kapasitesi olduğu **[Varsayım]**; ayrıca ölçülmedi.
  - Bu hatta düşük çözünürlük daha akıcı.
- **Ölçülmeyenler:**
  - 5G deneyinin laptop günlüğü (laptop 5G'deyken SSH yok).
  - C920 ve ses aygıtlarıyla ön-okuma.
  - Ön-okumanın bellek ve diğer aygıtlara etkisi. Bulk/interrupt/control iletileri olduğu gibi geçiyor (kaynak).
- **Ek kontroller (13:33):**
  - USB bellek 5G üzerinden yeni aktarımla H: olarak bağlandı; 154 KB'lık dosya 1,5 sn'de okundu. Bulk geçişi çalışıyor [Ölçüldü].
  - 5G kaydında alıcının ardışık ISO istekleri arasındaki en uzun boşluk 7,46 sn [Ölçüldü]. Ön-okumanın boşta durma süresi bu yüzden 10 sn'den 60 sn'ye çıkarıldı. Derlendi, **laptop'a henüz kurulmadı** (laptop 5G'de, SSH yok).

# Dinamik tampon + bütün kare atma (2026-10-18 13:36–13:58)

**Değişiklik:** `src/Redirector.Core/IsoBuffer.cs` (yeni); `IsoPrefetchRelay` tamponu bununla değiştirildi.
- **Üst sınır (takılma):**
  - 1 sn'den başlıyor. Alıcı ≥1 sn hiç veri almadıysa takılma sayılıyor; uzunluğu, en eski verinin beklediği süre.
  - Sınır takılma × 1,5'a büyüyor, en fazla 4 sn.
  - 30 sn takılma olmazsa 10 sn'de bir %20 küçülüyor, en az 1 sn.
  - Aşılırsa tampon sınırın %75'ine indiriliyor.
- **Bant açığı:** alıcı sürekli veri aldığı halde (son 2 sn'nin 250 ms'lik dilimlerinin ≥6/8'i ve son 250 ms) tampon 2 sn boyunca erimiyorsa tampon 0,5 sn'ye indiriliyor. Takılma bittikten sonraki 2 sn'de uygulanmıyor.
- **Bütün kare atma (UVC):**
  - Kesim her zaman kare sonundan (EOF) sonra başlıyor.
  - Alıcı bir karenin ortasındaysa o kare bölünmüyor; sonraki kare atılıyor.
  - FID biti ilk veri paketinde yeniden hizalanıyor. Kamera EOF'tan sonra eski FID'le yalnız başlıklı dolgu paketleri gönderiyor [Ölçüldü]; bu dolgular önceki karenin FID'ini alıyor.
  - UVC olmayan ISO akışında en eski istek atılıyor.
- **Boşta durma:** 10 sn'den 60 sn'ye çıktı. Sebebi, 5G'de alıcının istekleri arasında 7,46 sn boşluk ölçülmesi.

## Benzetim (`tests/iso-buffer-test`, gerçek kamera yanıtlarıyla, 48 sn) [Ölçüldü]
| Senaryo | Yeni tampon | Eski politika (64 istekte en eskiyi at) |
|---|---|---|
| Kusursuz hat | 1.435 tam kare, 0 bozuk | — |
| İki kez 1,5 sn takılma | 1.417 tam, 0 bozuk; ilk takılmada 18 kare atıldı ve sınır 2,3 sn'ye çıktı, ikinci takılma tamponda karşılandı | 1.403 tam, 4 bozuk |
| Bant açığı (%30) | 276 tam, **0 bozuk**, FID hatası 0 | 52 tam, **1.021 bozuk**, FID hatası 78 |

## Ev ağı (`kayit_dinamik_lan_134525.bin`, 720p; 1,5 + 1,5 + 0,5 sn bekletme) [Ölçüldü]
- 116 sn boyunca ERR 0; ortalama 30,1 EOF/sn.
- **Laptop günlüğü:**
  - "stall of 1.2 s, buffer limit raised to 1.9 s"; 30 sn sonra 1,5 sn'ye indi.
  - İkinci takılmada yine 1,9 sn'ye çıktı, ardından 1,0 sn'ye kadar indi.
  - Toplam **9 kare / 18 istek** atıldı. Önceki sürüm benzer bir 1,5 sn takılmada 15 isteği rastgele atmıştı.

## 5G (Hope_iPhone, 198.51.100.75) [Ölçüldü]
| Kayıt | Alıcıya giden | Bozuk kare | ERR | Yük / ortanca gecikme |
|---|---|---|---|---|
| Önceki sürüm (`kayit_onokuma_5g_132859`, 720p + 640×480, 93 sn) | 828 tam kare | **390** (+24 FID hatası) | 0 | 0,5–0,9 MB/s |
| Yeni, 640×480 (`kayit_dinamik_5g_135110`, 37 sn) | 752 tam kare (~20 fps) | **0** | 0 | 1,07 MB/s / 1,15 sn |
| Yeni, 720p (`kayit_dinamik_5g720_135434`, 53 sn) | 666 tam kare (~12,6 fps) | **0** | 0 | 1,55 MB/s / 1,74 sn |

- Önceki sürümün 5G oturumunda laptop günlüğü: 6.884 tamamlanma, 2.086 iletilen, **4.670 atılan** (%68). Art arda hata uyarısı yok.
- Hat koşulları ölçümden ölçüme değişti (yük 0,5 → 1,55 MB/s). Hız karşılaştırması bu yüzden kesin değil. Bozuk karenin sıfıra inmesi hattan bağımsız.
- **Açık sorun:**
  - Alıcıya ~12–20 tam kare/sn ulaştığı halde OpenCV MSMF çoğu saniye yalnız 1–6 kare okudu. DirectShow 5G'de kamerayı açamadı.
  - Kareler patlamalı geliyor (bazı saniyelerde 1–3, takılma sonrasında 50–59).
  - Windows görüntü hattının toplu ya da geç gelen kareleri attığı **[Varsayım]**; ölçülmedi.
  - Ev ağında (düzgün akışta) aynı OpenCV 27–30 fps okuyor.
- **Ölçülmeyenler:** 5G oturumunun laptop günlüğü (laptop 5G'de); Windows Kamera uygulamasının 5G'deki kare hızı.

# 5G'de az kare gösterilmesi — alıcı tarafı (2026-10-18 14:05–14:58)

**Soru:** 5G'de alıcıya (HopeBK) ~12–20 tam kare/sn ulaştığı halde OpenCV ve Kamera uygulaması neden 1–6 kare gösteriyor?

**Sonuç [Ölçüldü]:** Windows'un kamera yolu (usbvideo ve üstü) **toplu (patlamalı) gelen karelerin çoğunu atıyor**. Sabit gecikme zararsız. Kare başlıklarındaki zaman damgaları (PTS/SCR) etkili değil.
- **Ayrı bir etki:** denetim (control) isteklerinin gecikmesi kamerayı **açmayı** aksatıyor. OpenCV MSMF ve DirectShow vazgeçebiliyor; Kamera uygulaması açabiliyor.

## Araçlar
- `tests/usbip-tap-cs` (C# vekil, `usbiptap`): HopeBK'de usbip-win2 ile tünelin yerel ucu arasında çalışıyor. Seçenekler:
  - `--patlama P:T`: her P ms'nin ilk T ms'inde alıcıya yanıt gönderilmez.
  - `--gecikme MS`: her yanıt MS ms geciktirilir.
  - `--sadece-iso`: gecikme ve patlama yalnız kamera verisine uygulanır, denetim yanıtları hemen gider.
  - `--tazele` / `--sof`: PTS+STC ve SOF, karenin fazladan beklediği süre kadar ileri alınır.
- `iso-donma/usbip_tap2.py`: Python sürümü. `--pts-sil`, `--sof-ekle`, `--zaman-ekle`. Paket paket yeniden yazımda yavaş kaldı: alıcıya ~6 fps ulaştı. Bu yüzden onunla yapılan zaman damgası turları (L7, L8, L11, L12) geçersiz.
- `tests/gui/kamera_fps.ps1`: Kamera uygulaması penceresini PrintWindow ile ~95/sn yakalayıp önizlemenin saniyede kaç kez değiştiğini sayıyor. Düz ev ağında 30,8/sn ölçtü; kameranın 30 fps'i.
- `iso-donma/kare_say.py`: alıcıya giden yanıtlardan saniye saniye tam kare sayıyor. Yalnız başlıklı dolgu paketleri yok sayılıyor.
- `iso-donma/tur.ps1`, `tur_cs.ps1`: bir tur = kamerayı vekille bağla, OpenCV MSMF 720p 40 sn, ardından Kamera uygulaması 30 sn.

## Ölçümler (ev ağı, laptop yerel adreste, ön-okuma 32, 720p MJPG)
| Tur | Hat | Alıcıya ulaşan | OpenCV | Kamera uyg. |
|---|---|---|---|---|
| L0 | düz | 2.372 tam kare / 81 sn (~29) | 28,1 | 30,8 |
| L6 | her saniyenin 300 ms'i tutuluyor | ~29/sn | 21,5 | 20,2 |
| L1 / L4 / T1 / T7 / T9 | her saniyenin 700 ms'i tutuluyor | ~28,9/sn | 8,9 / 9,1 / 9,0 / 9,2 / 9,3 | 9,6 / 8,6 / — / — / 9,4 |
| T6 / T8 | **yalnız kamera verisine sabit 200 ms gecikme**, düzgün | ~30/sn | **28,3 / 28,9** | **31,9** |
| L5 | bütün yanıtlara sabit 200 ms | OpenCV aşamasında akış **hiç başlamadı** (`SET_INTERFACE` alt 6 yok); Kamera uyg. açtı: 30/sn | 0 | 4,3 |
| L9 | bütün yanıtlara 200 ms, DirectShow | — | DSHOW açılamadı; MSMF 4,6 | — |
| L10 | düz, DirectShow | — | DSHOW 9,9 (bu yolun bilinen 720p sınırı) | — |
| L2 / L3 | 700 ms patlama + PTS/SCR bitleri silindi / başlık 2 bayta kısaltıldı | — | 0 | 0 |
| T4 / T5 | 700 ms patlama + PTS/STC (+SOF) tazelendi (C# vekil) | ~29/sn | 9,5 / 8,8 | — |

**Değerlendirme:**
- Gösterilen kare hızı, patlamadaki açık pencere oranına uyuyor: 300 ms tutma → %70, 700 ms → %30.
- Aynı veri düzgün aralıkla ve 200 ms geç verilince tam hız gösteriliyor. Gecikme değil, **patlama** belirleyici.
- PTS/SCR'yi taze göstermek bir şey değiştirmedi. PTS/SCR'yi kaldırmak ise akışı tamamen kesti: Windows bu kamerada bu alanları zorunlu tutuyor.
- Atma Frame Server'ın altında, çekirdek akış katmanında oluyor olabilir: DirectShow da etkileniyor. Kesin katman ölçülmedi.
- Kare tamponu sayısının sınırlı olması **[Varsayım]**: bir yığın kare birkaç ms'de gelince boş kare yuvası kalmıyor.
- **5G'deki tablo:**
  - Alıcıya gelen akış patlamalı: saniyede 1–3 kare, ardından 25–59 kare.
  - Kamera açılışında denetim istekleri saniyelerce sürüyor.
  - OpenCV'nin 720p'de "açılamadı" demesi ve DSHOW'un açamaması bu ikinci etkiyle uyumlu.

## Çözüm yolu [Varsayım, denenmedi]
- **Alıcı tarafında düzleştirme (playout) tamponu:** sunucu tünelinde (HopeBK, `TunnelServer` veri aktarımı) kamera verisi tamponlanır ve usbip-win2'ye **düzgün aralıkla** (istek başına ~16 ms) verilir. Bedeli, tampon kadar ek gecikme.
- Alıcının istek penceresi 16 istek (256 ms). Bu yüzden 256 ms'den uzun patlamaları düzleştirmek için sunucu tarafının da ağa kendi isteklerini açık tutması gerekiyor (sunucu tarafı ön-okuma). Laptop tarafındaki ön-okuma zaten var.
- Kamera açılışındaki denetim gecikmesi ayrı bir iş; bu tampon onu çözmez.

## Diğer
- Ön-okuma tamponunda bant açığı durumu, kendi kırpması yüzünden saniyede birkaç kez açılıp kapanıyordu (5G günlüğü). Artık 3 sn açık kalmazsa kapanıyor. Benzetim sonuçları değişmedi. Laptop'a kuruldu (14:58).
- **5G oturumunun laptop günlüğü (önceki tampon sürümü):**
  - 5.566 tamamlanma, 917 iletilen, 2.046 kare / 4.220 istek atıldı.
  - Tampon en çok 251 istek (4,0 sn), sınır 4,0 sn'ye çıkmış. 5G'nin sık ≥1 sn'lik boşlukları sınırı tavana taşıyor; görüntü gecikmesi 4 sn'ye kadar çıkabiliyor.

# Sunucu tarafı düzleştirme (playout) (2026-10-18 15:00–15:37)

**Değişiklik:** `IsoPrefetchRelay` sunucuda da çalışıyor (oynatma kipi, `pace: true`); `TunnelServer` yerel usbip-win2 oturumunu bununla aktarıyor.
- **Ayar:** arayüzde `Sunucu.IsoDuzlestirme` (varsayılan 64; 0 = kapalı), CLI'da `--iso-duzlestir` (varsayılan 0).
- **Sunucu tarafı ön-okuma:** sunucu usbip-win2'nin kamera isteklerini ağa iletmiyor; ağa kendi isteklerinden 64'ünü (≈1 sn) açık tutuyor. Laptop bunları kendi ön-okuma tamponundan yanıtlıyor.
- **Oynatıcı:** gelen veri `IsoBuffer`'da bekliyor ve usbip-win2'ye düzgün aralıkla veriliyor.
  - Aralık, son 4 sn'de gelen verinin ortalama aralığı (en az 16 ms). Tampon hedefin üstündeyse en çok %40 hızlanıyor, altındaysa en çok %50 yavaşlıyor.
  - Hedef (oynatma gecikmesi) 300 ms'den başlıyor. Tampon 10 sn içinde iki kez boşalırsa ×1,25 büyüyor, en çok 2 sn. 30 sn boşalma olmaz ve tampon hedefin %30'unun altına inmezse ×0,85 küçülüyor, en az 200 ms.
  - Boşalınca hedefin yarısı dolana kadar bekliyor.
  - Yalnız UVC akışına uygulanıyor.
- **Sunucu tarafında `IsoBuffer`:** istek süresi sabit (128 paket = 16 ms). Bant açığı kırpması kapalı; orada açık, tampon boşalmasıyla görünüyor. Üst sınır en az hedefin 1,5 katı.
- **Deney araçları:**
  - `tests/playout-proxy` (`playoutproxy`): ürün kodunun oynatma kipini tek başına çalıştırıyor.
  - Patlama benzetimi düzleştirmeden önce yapılmalı. Zincir: usbip-win2 → playoutproxy (3242) → usbiptap (3241) → sunucu (3240, düzleştirmesiz sürüm).
  - `iso-donma/tur_pl.ps1`, `sunucu_kur.ps1`.

## Ev ağı [Ölçüldü]
| Tur | Hat | Düzleştirme | OpenCV 720p | Kamera uyg. |
|---|---|---|---|---|
| T7 / T9 | 700 ms patlama (yalnız ISO) | yok | 9,2 / 9,3 | 9,4 |
| P1 | aynı | var (ilk sürüm) | **28,2** | **32,3** |
| P2 | aynı | var (salınım düzeltmesiyle) | **29,0** | **33,1** |
| S1 | düz hat, uygulamanın kendi düzleştirmesi | var | 28,6 | 32,3 |

- **S1 sunucu günlüğü:** 4.976 tamamlanma, 0 atma, tampon hiç boşalmadı; oynatma gecikmesi 300 → 217 ms.
- **İlk sürümde salınım vardı:** gecikme küçülünce patlama sonrası doluluk "bant açığı" sanılıp kırpılıyor, ardından tampon boşalıyordu. Sunucu tarafında bant açığı kırpması kapatıldı, küçülme koşullu yapıldı.

## 5G (Hope_iPhone) [Ölçüldü]
- **Hattın durumu (sunucu günlüğü):** çoğunlukla 0,1–2,7 MB/s, arada 6–7 MB/s; 3,6 / 4,7 / 9,2 sn'lik tam takılmalar; RTT 3,1 sn'ye kadar. Önceki 5G ölçümlerinden belirgin biçimde kötü.
- **İlk oynatıcı sürümü (S2, üretim hızında oynatma):** tampon sürekli boşaldı (6 kez), gecikme 3 sn'ye çıktı. OpenCV 2,3, Kamera uyg. 0. Bu yüzden oynatma, gelen verinin ortalama hızına bağlandı.

| Tur (640×480, OpenCV) | Düzleştirme | OpenCV |
|---|---|---|
| S4 | var | 16,1 (uzun bölümlerde 27–30) |
| S5 | yok | 4,3 |
| S6 / S7 | var | 0. Akış hiç başlamadı: alıcıya 0 yanıt. Sebep ayrılamadı; o turların sunucu günlüğü yeniden başlatmayla kayboldu |
| S8 | yok | 1,6 |
| S9 | var | 4,9 (sunucu günlüğü: 4,7 sn takılma, RTT 3,1 sn) |

- S3 (720p, düzleştirme var): OpenCV 2,8, Kamera uyg. 0. Alıcıya ~6 kare/sn ulaştı; 720p bu hatta sığmıyor (~3,5 MB/s gerekiyor).
- **Değerlendirme:**
  - Bu 5G hattında sonucu ağın kesintileri ve bant genişliği belirliyor. Açık/kapalı turları arasındaki fark, turdan tura değişkenliğin içinde kalıyor. 5G için düzleştirmenin etkisi **kanıtlanmadı**.
  - S6/S7'de akışın başlamamasının düzleştirmeyle ilgisi ayrılamadı. Kapalı turlar (S5, S8) başladı; açık turlardan S4 ve S9 başladı.
  - Ev ağında patlamalı hatta etkisi kesin (9 → 29 fps). Düz hatta gerileme yok.
- **Açık işler:**
  - Gecikmeli hatta akış başlatma (denetim istekleri).
  - S6/S7'nin nedeni. Sunucu günlüğü kalıcı bir dosyaya da yazılmalı.
  - 5G'de daha uzun, tekrarlı A/B.
- **Sıra numarası aralığı düzeltmesi (15:39):**
  - Laptop yalnız kendi aralığına düşen ve kaydında bulunmayan yanıtları atıyor. Sunucu tarafı kendi isteklerini aynı aralıktan (0x7000…) üretiyordu; bu, istekler olduğu gibi iletildiğinde yanıtların sessizce yutulmasına yol açabilirdi.
  - Sunucu (oynatma) artık 0x6000…, laptop (ön-okuma) 0x7000… kullanıyor.
  - Sunucuya kuruldu. Laptop'taki sürüm değişmedi; onun davranışı aynı.

## 5G'de akış başlamaması (15:40–15:50) [Ölçüldü]
- Sunucu düzleştirmesi kapalıyken düzleştirme vekiliyle A/B denendi.
- **Q1on, Q2on (vekil var):** akış başlamadı. Q1off (vekil yok) başladı (OpenCV 2,2).
- **Q3 (vekil var) ve Q4 (vekil yok) başlatma aşaması kaydedildi; ikisinde de aynı tablo:**
  - Aygıt tanıtma tamamlanıyor. Denetim istekleri ~50 ms'de yanıtlanıyor; yalnız kesme ucunun (ep 3) istekleri Windows tarafından olağan biçimde iptal ediliyor.
  - `SET_INTERFACE` alt 0 gönderiliyor. Sonra Windows 9–11. sn'den itibaren **hiçbir istek göndermiyor**: probe/commit yok, akış açılmıyor.
- **Ardından Kamera uygulaması:** "We can't find your camera — 0xA00F4244 NoCamerasAreAttached". Aygıt yöneticisinde "HD Webcam" OK; FrameServer hizmeti durmuş.
- **Değerlendirme:**
  - Başlamama düzleştirmeye özgü değil: vekilsiz Q4'te de oldu.
  - Windows'un kamera alt sistemi aygıtı kamera olarak kaydetmemiş görünüyor. Bunun 5G gecikmesinde aygıt başlatmanın aksamasından mı, çok sayıda bağla-ayır döngüsünden mi kaynaklandığı **ayrılmadı**.
  - Ev ağında aynı düzen bu oturumda her seferinde çalıştı.
- **Kapanış:**
  - Sunucu düzleştirmesi yeniden 64 (varsayılan).
  - Deney süreçleri (usbiptap, playoutproxy, Python vekil) kapatıldı. Kamera uygulaması kapatıldı.
  - Webcam bu PC'de bağlı değil.

# 30 sn tampon ve ölçülü yetişme (2026-10-18 15:55–16:36)

**Kullanıcı isteği:** tampon sınırı 30 sn'ye kadar çıksın; hat yavaşken veri atılmasın, hat hızlanınca birikim hızla gönderilsin.
- **Kullanıcının hat ölçümü:** laptop'ta speedtest ile 5–15 Mbps yükleme (≈0,6–1,9 MB/s). 720p MJPG ~3,5 MB/s istediği için 5G'de 720p'nin akmaması bununla açıklanıyor.

**Değişiklik:**
- **`IsoBuffer` (laptop):**
  - Üst sınır 5 sn'den başlıyor ve takılmaya ya da bant açığına göre büyüyor, en çok 30 sn.
  - Bant açığında artık 0,5 sn'ye kırpılmıyor, veri tutuluyor.
  - Sınır aşılınca en eski bütün kareler atılıyor (%90'a).
  - Küçülme yalnız açık bitmiş ve tampon azken.
  - Sunucu tarafında (oynatma) en çok 4 sn, en az 1 sn.
- **`IsoPrefetchRelay` (laptop):** birikim gerçek zamanın en çok **2 katı** hızla gönderiliyor (jeton kovası, istek sayısıyla).
- **Tanı satırları:**
  - Kamera UVC hata bitine geçince günlüğe yazılıyor (tampon derinliği ve son 8 yanıtın özetiyle).
  - usbipd yanıt aralığı 150 ms'yi ya da kilit beklemesi 50 ms'yi aşarsa günlüğe yazılıyor.
- **Benzetim** (`tests/iso-buffer-test`, gerçek yanıtlarla):
  - 20 sn %30 hat + 3 kat yetişme: tampon 14 sn'ye çıktı, 8 sn'de eridi, kare kaybı 0.
  - 1,5 sn takılmalar: kayıp 0 (önceden 18 kare).
  - Sürekli %30 açık: tampon 30 sn'de doluyor, sonra bütün kare atılıyor; bozuk kare 0.

## Ölçüm (ev ağı)
- **Düzenek:** usbip-win2 → playoutproxy (3242) → usbiptap (3241, `--hiz`) → sunucu (3240, düzleştirmesiz) → laptop.
- **Hat:** vekil açıldıktan 20–40 sn sonra 1,2 MB/s (≈10 Mbps), sonrası serbest. 720p.

| Tur | Birikimin gönderilmesi | Kamera | OpenCV sınır sonrası |
|---|---|---|---|
| H1–H8 | sınırsız (laptop sınırı yok) | **her turda sınır kalktığı saniyede UVC ERR**, akış takıldı | 0 |
| H9 | hat 5 MB/s ile sınırlı | ERR yok | 28–31 fps, 70 sn |
| **H10** | **laptop 2 kat sınırı**, hat serbest | **ERR yok** | 26–30, sonra 30 fps |

- **H10 ayrıntıları:**
  - Sınırdan sonraki 10 sn'de saniyede ~125 yanıt (gerçek zaman 62,5), ardından normal.
  - Laptop sınırın kalkmasından 3 sn sonra "link keeping up again" dedi; tampon en çok ~17 sn sınırla doldu.
  - Sınır sırasında OpenCV 14–19 fps; veri atılmadı.
- **Sebebi ayırmak için yapılan ve ERR'yi gidermeyen denemeler:**
  - Laptop ön-okuma derinliği 60 (960 ms).
  - ROI ayar isteklerinin yutulması (H6) ve bütün ROI trafiğinin yerelde yanıtlanması (H8; 318 istek).
  - Laptop'tan 57 MB/s yükleme sırasında düz akış: ERR yok.
  - 20 çekirdeklik işlemci yükü sırasında düz akış: ERR yok.
- **ERR anındaki tanı:**
  - Önceki 8 yanıt 16 ms aralıklı, istek durumu 0, kötü/boş paket yok. usbipd yanıt aralığında 150 ms'yi aşan boşluk yok.
  - Görebildiğimiz katmanda kamera kesintisiz servis ediliyordu. Birikimin bir anda boşaltılması kameranın hatasını tetikliyor; mekanizma ölçülmedi **[Bilinmiyor]**.
- **Gerileme (S10, tam üretim yığını, düz ev ağı):** OpenCV 29,1 fps, Kamera uyg. 31,7 değişim/sn; ERR yok.

**Bırakılan durum:**
- Sunucu düzleştirme 64, son sürüm.
- Laptop ev Wi-Fi'sinde, yerel adreste (192.0.2.173:47240), ön-okuma 32, son sürüm.
- Deney süreçleri kapalı.

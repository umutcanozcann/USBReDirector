# USBReDirector r1 — Ön Çalışma

> **2026-10-18 güncellemesi:** proje genel bir sunucu/istemci aracına dönüştürüldü (v0.2). Bu belgedeki **Torbalı = sunucu** (USB açılır, UPnP ile dinler), **Milas = istemci** (USB takılı, dışarı bağlanır). Güncel kullanım: `src/Redirector.App/README.md`.

**Hedef:** Milas'taki cihaza (annenin cihazı) USB takıldığında o USB, Torbalı'daki bu PC'de (HopeBK) yerel takılmış gibi görünsün.
**Yapı (kullanıcı tanımı, 2026-10-17):**
- **Sunucu = Torbalı, kullanıcının PC'si (HopeBK).** UPnP ile router'da port açar ve bağlantı bekler. USB cihazı **burada açılır**.
- **İstemci = Milas, annenin cihazı.** Dışarı bağlanır, takılan USB'yi tünelden sunucuya gönderir. Milas'ta router ayarı ya da port açma yok.

Not: USB/IP yazılımlarının kendi adlandırması bunun tersidir (cihazı paylaşan taraf `usbipd` "server", cihazı açan taraf `usbip attach` "client"). Bu belgede **sunucu/istemci her zaman ağ rolünü** gösterir; USB/IP programlarının adı ayrıca yazılır.
**Tarih:** 2026-10-17.
**Etiketler:** **[Ölçüldü]** bu PC'de bu oturumda ölçüldü · **[Kaynak]** birincil kaynaktan alındı (URL verilir) · **[Ölçülecek]** henüz bilinmiyor, ölçüm yöntemi yazılı · **[Varsayım]** doğrulanmadı.

---

## 0. Karar verilmeden ilerlenemeyecek iki soru

1. **Milas'taki "cihaz" ne?** Windows dizüstü/masaüstü mü, telefon mu, TV kutusu mu? → Milas ayağının tamamı buna bağlı (§3).
2. **Takılacak USB ne?** Flash bellek / harici disk / telefon / fotoğraf makinesi / yazıcı / webcam?
   - Bulk ağırlıklı (flash, disk, seri, yazıcı) → USB/IP ile internetten makul.
   - **Webcam, mikrofon, USB ses kartı (isochronous)** → **Çalışıyor (LAN, 2026-10-17):** Logitech C920 bu PC'de 1080p görüntü verdi, fps 11–15 (tests/adim0/ADIM0-TEST.md). İnternet gecikmesinde davranışı **[Ölçülecek]**.
   - Telefon (MTP/ADB) → teknik olarak bulk, ama gecikmeye ve oturum davranışına duyarlı; ikinci faz.

---

## 1. Torbalı ayağı (SUNUCU, bu PC) — mevcut durum [Ölçüldü]

| Bileşen | Durum |
|---|---|
| OS | Windows 11 Pro 10.0.26200 |
| `usbip2_ude` (sanal USB host, UDE) | **Running** (DriverStore'da kurulu) |
| `usbip2_filter` | **Running** |
| `UdeCx` | Running |
| usbip-win2 `usbip.exe` | `D:\CODE\ChatGPT\UfedWiFiPorter\app\usbip\client\usbip.exe` **v0.9.8.0** (PATH'te değil; `C:\Program Files\USBip` yok). Güncel sürüm **0.9.8.1** (27.09.2026, lisans BSD-2-Clause); notunda ~100 değişiklik nedeniyle gerileme uyarısı ve "0.9.8.0'dan beri cihaz seri numarası ayarlanamıyor" bilinen hatası var [Kaynak: github.com/vadimgrn/usbip-win2/releases/tag/v.0.9.8.1]. Yükseltme kararı ölçümden sonra. |
| HVCI | Çalışıyor (DeviceGuard SecurityServicesRunning=2). Secure Boot bu kullanıcı yetkisiyle okunamadı; UfedWiFiPorter 12.09.2026 ölçümünde SecureBoot=true, TESTSIGNING=false. |
| `mausbip` | Microsoft inbox "MA-USB IP Driver" — Stopped, bu projeyle ilgisi yok. |
| Tailscale | 1.104.1 kurulu, arka uç Stopped. Bu projede **kullanılmıyor** (§2.4). |
| NAT (bu taraf) | `tailscale netcheck` (yalnız ölçüm aracı olarak): UDP açık, **public IPv4 + IPv6 var**, `MappingVariesByDestIP=false` (kolay NAT), **UPnP port eşlemesi var**. CGNAT görünmüyor. En yakın DERP Frankfurt **54 ms**. |
| Geliştirme | .NET SDK 9.0.319, Python 3.12.10 |

### 1.1 usbip-win2 `usbip.exe` yetenekleri [Ölçüldü: `usbip.exe --help`]
- `attach -r <host> -b <bus-id>` — **bus-id önceden bilinmeli**.
- `attach` varsayılanda bağlanamazsa **otomatik tekrar dener**; `--once` bunu kapatır; `-x/--stop`, `-X/--stop-all` denemeleri durdurur.
- `--serial <seri>` — cihazı seri numarasıyla eşleme. ⚠ 0.9.8.1 notuna göre seri numarası ayarı 0.9.8.0'dan beri bozuk (bu PC'deki sürüm); yükseltilip doğrulanana kadar eşleme **bus-id** ile yapılır.
- `--receive-mode zero-copy|low-latency` (varsayılan zero-copy) — **WAN'da ikisi de ölçülmeli**.
- `port --stash` + `attach --stashed` — sürücü her yüklendiğinde otomatik bağlanacak kalıcı cihaz listesi.
- `list -r <host>` — karşı uçtaki usbipd'nin paylaştığı cihazları listeler.
- ⚠ Bilinen hata (v0.9.8.0 release notu): `stop_attach_attempts(location)` — kalıcı/otomatik attach davranışı test edilmeden güvenilmez.

**Sonuç:** İki hazır bileşen tek başına "takınca buraya gelsin"i **sağlamaz**. Yeni takılan cihazın bus-id'si yenidir; Torbalı tarafı onu bilemez. r1'in asıl yazılacak parçası §4'teki **izleyici çiftidir**.

---

## 2. Tünel / NAT

USB/IP'de **şifreleme ve kimlik doğrulama yok**; 3240 portu internete çıplak asla açılmaz.

### 2.1 Torbalı router'ı [Ölçüldü: UPnP SOAP sorgusu, salt okunur, eşleme eklenmedi]
- Cihaz: **Huawei EchoLife** (fiber ONT), UPnP IGD açık, `WANIPConnection:1`, bağlantı `IP_Routed`, durum Connected, çalışma süresi 117.827 sn (~32,7 saat).
- **Router'ın WAN IP'si = STUN'un gördüğü IP** → bu tarafta **CGNAT yok**, gerçek public IPv4.
- Mevcut UPnP eşlemeleri: Tailscale'in kendi açtığı 5 UDP eşlemesi (`tailscale-portmap`, kira 7200 sn) + Syncthing 1 UDP. Yani **Tailscale burada zaten UPnP kullanıyor**.
- IPv4'ün sabit mi dinamik mi olduğu **[Ölçülecek]** (yeniden bağlantıda değişiyor mu).

### 2.2 Karar: **Tailscale yok — sunucu Torbalı'da, doğrudan UPnP** (kullanıcı kararı, 2026-10-17)
- Sunucu (HopeBK) UPnP ile Huawei router'da bir TCP portu açar ve dinler. Gereken koşullar ölçüldü: CGNAT yok, UPnP açık (§2.1).
- İstemci (Milas) bu porta **dışarı doğru** bağlanır. Milas router'ına dokunulmaz; Milas CGNAT arkasında olsa bile çalışır, çünkü yalnız giden bağlantı açılır.
- Açılan port çıplak USB/IP konuşmaz, **mTLS** ister. USB/IP programları iki uçta da yalnız 127.0.0.1'de dinler.

```
[İstemci — Milas, annenin cihazı]                    [Sunucu — Torbalı, HopeBK]
USB takıldı                                           router UPnP: TCP <dış port> → HopeBK:<port>
usbipd (yalnız 127.0.0.1:3240)                         sunucu-ajan (mTLS dinler)
   ↑                                                      ↓
istemci-ajan ── giden mTLS bağlantısı ─────────────►  yerel 127.0.0.1:3240'ı tünele eşler
   (her USB/IP oturumu için ayrı TCP bağlantısı)          ↓
                                                       usbip.exe attach -r 127.0.0.1 → cihaz BURADA açılır
```

- **Kontrol kanalı gerekir:** bağlantıyı Milas açar, ama yeni USB/IP oturumunu isteyen Torbalı'dır (`usbip.exe` → 127.0.0.1:3240). Bu yüzden Milas sürekli açık bir **kontrol bağlantısı** tutar; Torbalı'da yerel 3240'a her yeni bağlantı gelişinde sunucu-ajan bu kanaldan "yeni veri bağlantısı aç" der, Milas yeni bir giden mTLS bağlantısı açar ve onu kendi 127.0.0.1:3240'ına ekler. (Alternatif: tek bağlantıda çoklama; bir oturumun yavaşlığı ötekini bekletmesin diye oturum başına ayrı bağlantı tercih edildi.)

### 2.3 Ayrıntılar

- **Neden efektif:** üçüncü taraf koordinasyon/relay yok; trafik doğrudan iki ev arasında; tek TCP+TLS katmanı (TCP-içinde-TCP yok); Milas tarafında router ayarı gerekmez.
- **Güvenlik:** karşılıklı TLS (mTLS), sertifika parmak izi sabitleme; sunucu yalnız Milas istemcisinin sertifikasını kabul eder. Açık port USB/IP konuşmaz, önce TLS el sıkışması ister.
- **Bizim üstleneceğimiz işler:**
  - UPnP eşlemesini açmak ve kira dolmadan yenilemek; router yeniden başlarsa yeniden açmak.
  - Torbalı IP'si değişirse Milas'ın yeni adresi bulması (DDNS ya da başka bir sinyal kanalı).
  - Kopmada iki ucun yeniden bağlanması.
- **Riskler:** ISS ileride CGNAT'a geçirirse ya da router UPnP'yi kapatırsa yol kapanır. IPv6 ile doğrudan bağlantı mümkün olabilir, ama Huawei ONT'nin gelen IPv6 güvenlik duvarı davranışı **[Ölçülecek]**.

### 2.4 Tailscale
Kullanılmayacak. Bu PC'de kurulu olması (§1) yalnız ortam bilgisidir; ajan ona bağımlı olmaz. Tailscale'in router'da açtığı UDP eşlemeleri bizim TCP eşlememizle çakışmaz; yine de port seçerken mevcut eşlemeler okunur.

**[Ölçülecek] Milas hattı:**
- upload hızı (USB okuma hızının tavanı budur);
- router'ın UPnP desteği, UPnP'nin bildirdiği dış IP ile Torbalı'nın gördüğü kaynak IP aynı mı (aynı değilse CGNAT var);
- Milas↔Torbalı RTT.

Yöntem: ajanın ilk çalıştırmada yaptığı UPnP sorgusu (§2.1'deki betiğin aynısı), Milas bağlandığında sunucu (Torbalı)'nın gördüğü kaynak IP, iki yönlü `iperf3` (ya da ajanın kendi hız testi). Tahmin yazılmaz.

---

## 3. Milas ayağı (İSTEMCİ, annenin cihazı) — iki seçenek

Milas'ta USB'yi yakalayıp paylaşan program (USB/IP'nin kendi adıyla "usbipd") ve bizim **istemci-ajan** çalışır. İstemci-ajan sunucuya (Torbalı) dışarı doğru mTLS ile bağlanır.

### 3.1 Seçenek 1 — Annenin Windows PC'si + usbipd-win
- **usbipd-win 5.3.0** (11.10.2025), lisans **GPL-3.0**, Windows 10 1809+ / x64-ARM64, `usbipd` adlı Windows servisi [Kaynak: github.com/dorssel/usbipd-win, releases/tag/v5.3.0]. Sürücüsü VBoxUSB: CAT dosyası "Microsoft Windows Hardware Compatibility Publisher" imzalı (araştırma ajanı `Get-AuthenticodeSignature` ile denetledi).
- Paylaşım (`usbipd bind`) kalıcı, reboot sonrası sürer; README'ye göre Windows istemcileri "bu projenin parçası değil", yani usbip-win2 ile birlikte çalışma resmi olarak test edilmemiş [Kaynak: README; issue #65 — bakımcı 2022: "any USBIP client" ile çalışmalı, yalnız Linux istemcisiyle test etti].
- **"Şu deliğe takılan gelir" hazır var — AutoBind politikası** [Kaynak: `Usbipd/Program.cs`, `ConnectedClient.cs`, v5.3.0; bu oturumda kaynak koddan doğrulandı]:
  - `usbipd policy add --effect Allow --operation AutoBind --busid <port>` (ya da `--hardware-id VID:PID`).
  - Politikaya uyan, henüz paylaşılmamış cihaz **cihaz listesinde (OP_REQ_DEVLIST) görünür**; Torbalı onu istediği an (OP_REQ_IMPORT) usbipd onu **o anda paylaşıma açar**.
  - Sonuç: annenin klavyesi/faresi etkilenmez, yalnız belirlenen fiziksel USB portu paylaşılır. Torbalı tarafı tünel üzerinden listeyi yoklayıp yeni cihazı görünce bağlar. Milas'ta ayrıca "cihaz takıldı" izleyicisi yazmaya gerek kalmayabilir **[Ölçülecek: boş porta politika eklenebiliyor mu, sonradan takılan cihaz listeye düşüyor mu]**.
- ⚠ **usbipd tüm arayüzlerde 3240'ı dinler** (`TcpListener.Create`, IPv6Any DualMode); kurulumun eklediği güvenlik duvarı kuralı `localSubnet` kapsamlı. Politikalar istemci IP'sine göre süzemez (kodda "Firewalling is not supported yet"). → Milas'ta **3240 için gelen bağlantıya yalnız 127.0.0.1** izni verilmeli; yoksa annenin ev ağındaki herhangi bir cihaz o USB'yi alabilir.
- Artı: ek donanım yok. Eksi: PC açık ve uyanık olmalı (uyku/kapanma = USB gelmez); ilk kurulum yönetici yetkisiyle yapılmalı; annenin günlük kullandığı makineye servis + sürücü kurulur.

### 3.2 Seçenek 2 — Annene gönderilecek küçük kutu (Raspberry Pi 4/5) + Linux kernel usbip
- Raspberry Pi kernel yapılandırmalarında `CONFIG_USBIP_HOST=m`, `CONFIG_USBIP_CORE=m` açık; Debian `usbip` paketi kernel sürümünü izliyor (trixie 2.0+6.12.113) [Kaynak: raspberrypi/linux bcm2712_defconfig; packages.debian.org].
- Takılan her USB için hazır kural yok; örnekler VID/PID'e göre `udev` + `usbip bind` [Kaynak: hackaday.io/project/20036; ArchWiki `usbip-bind@.service` — sayfa doğrudan okunamadı, arama özetinden]. Kutuda klavye/fare olmadığı için **hub dışında takılan her şey paylaşılabilir**; kuralı biz yazarız.
- Bilinen: uyku sonrası yeniden bind gerekebilir; takma/çıkarma için hazır betik örneği `alpertsev/usbip-service-shell` (RPi 3B+).
- Artı: annenin PC'sine dokunulmaz; kablo ile modeme bağlı, hep açık bir "tak-çalışsın" kutusu; en sade kullanım. Eksi: donanım maliyeti + kutunun burada hazırlanıp gönderilmesi; Pi'nin kendi yazılım bakımı.
- İstemci-ajan aynı .NET kod tabanından `linux-arm64` olarak derlenebilir **[Varsayım — derleme denenmedi]**.

### 3.3 Karşılaştırma için ticari ürün: VirtualHere
- Sunucu Linux (Raspberry OS dâhil) / Windows; **ters bağlantı modu var (istemci 7573'ü dinler, sunucu dışarı arar) — bizim kurduğumuz mimarinin aynısı**; SSL; sunucu başına **49 USD** süresiz, istemci ücretsiz, deneme sürümü 1 cihaz [Kaynak: virtualhere.com/purchase, /usb_server_software, /node/893].
- Kullanım: kendi çözümümüzün hızını aynı hatta kıyaslamak için ölçüm referansı. USB Network Gate (159,95 USD) ve FlexiHub (bulut relay, aylık abonelik) bu modele uymuyor.

### 3.4 Öneri
- Annenin bilgisayarı **hep açık** değilse ya da ona dokunmak istenmiyorsa → **Seçenek 2 (kutu)**.
- PC hep açıksa ve önce ek donanımsız denemek isteniyorsa → **Seçenek 1**; AutoBind ile tek port.
- İki seçenekte de Torbalı tarafı ve tünel ajanı aynıdır; Milas tarafında yalnız USB paylaşan program değişir.

### 3.5 Gecikme — en büyük risk [Ölçülecek]
- İnternet üzerinden gerçek ölçüm bulunamadı; bulunan veriler laboratuvarda yapay gecikmeyle:
  - 3mdeb (2014, Linux, USB bellek, `tc netem`): okuma hızı 0 ms'de 1,7 MB/s, 50 ms'de 344 kB/s, 100 ms'de 177 kB/s [Kaynak: blog.3mdeb.com/2014/2014-08-18-linux-rpi-and-usb-over-ip/]. Hız gecikmeyle ters orantılı düşüyor.
  - Hirofuchi ve ark. (USENIX 2005): USB ses ≤5 ms'de çalışıyor; HID ~100 ms'de belirgin bozuluyor.
- Bu eski ölçümler bugünkü usbip-win2 + Windows yığınına birebir taşınamaz. Milas↔Torbalı RTT'si ve gerçek hız **ölçülmeden** hiçbir hız sözü verilmez (§5 adım 2–3).
- **Ölçüldü (2026-10-17, mTLS tünel + yapay gecikme, USB bellek BOT):** okuma 0/20/50/100 ms ek RTT'de 4,24 / 0,76 / 0,34 / 0,17 MB/s. Hız × RTT ≈ 17–18 KB, yani hız RTT ile ters orantılı. Diskin görünmesi 1,9 → 51 sn. Ayrıntı: tests/tunel/TUNEL-TEST.md. Milas'ın gerçek RTT'si hâlâ **[Ölçülecek]**.

### 3.6 Bilinen tuzaklar
- usbip-win2 0.9.7.8 notu: PC kapanırken cihaz ayrılmazsa, Milas tarafında `usbip unbind` yapılmadan yeniden bağlanılamıyor → istemci-ajan bunu **otomatik** çözmeli (annenin bir şey yapması beklenemez).
- usbip-win2 otomatik yeniden bağlanma: ilk deneme 30 sn, her denemede ×1,5, en fazla 480 sn aralık, 20 deneme, en fazla 72 saat; TCP keepalive 30 sn boşta / 10 sn aralık / 9 deneme [Kaynak: wiki "How automatic reattachment works"; `usbip2_ude.inf`].
- usbip-win2 kurulumu reboot ister ve kurulum sırasında USB 3.0 hub'larını yeniden başlatır (bu PC'de zaten kurulu).

---

## 4. r1'de yazılacak parça: izleyici çifti

```
[Milas]                                         [Torbalı / HopeBK]
USB takıldı                                      Torbalı izleyici (sunucu-ajan içinde)
  → Milas izleyici: filtreden geçir               │ her N sn: usbip list -r 127.0.0.1 (tünel)
    (HID 03 / hub 09 hariç VEYA tek port         │ yeni bus-id → usbip attach
     beyaz listesi)                              │ çıkarıldı → port temizle
  → bind (paylaşıma aç)                          │ telemetri: telemetry-*.json (UfedWiFiPorter modeli)
  → usbipd 127.0.0.1:3240 ── Milas dışarı arar, mTLS (§2.2) ──►┘
```

- **Milas izleyici (istemci-ajan):** yeni USB'yi yakalar, kurala uyanı paylaşıma açar. ⚠ Annenin klavyesi/faresi/webcam'i paylaşılırsa onun bilgisayarından kopar → **sınıf filtresi zorunlu**; en sade kullanıcı deneyimi "şu USB deliğine takılan gelir" (port beyaz listesi).
  - Seçenek 1 (Windows): port beyaz listesi usbipd-win'in **AutoBind `--busid`** politikasıyla hazır (§3.1); ajan yalnız politikayı kurar, tüneli tutar, takılı kalmış paylaşımları (`unbind`/`bind`) kendiliğinden düzeltir.
  - Seçenek 2 (Pi kutusu): `udev` kuralı hub dışındaki her cihazı `usbip bind` eder; ajan aynı tünel ve düzeltme işlerini yapar.
- **Torbalı izleyici (sunucu-ajan):** tünel üzerinden `usbip list -r 127.0.0.1` yoklar (ya da Milas ajanı "yeni cihaz" bildirir), yeni cihazı bağlar, kopmada yeniden bağlar, cihaz çıkınca temizler; durum + anlık hız paneli.
- Telemetri log'dan ayrı, ayrıntılı log varsayılan kapalı (USB-IP-BILGI-DEVRI.md §4).

---

## 5. Kod yazmadan önce sıra (ölçüm planı)

0. **LAN birlikte çalışma testi:** aynı ağda, Milas rolündeki **ayrı bir makine** (ikinci Windows PC ya da Pi kutusu) + HopeBK'de usbip-win2, **flash bellek**. Tanınma, okuma/yazma hızı, çıkar-tak. (En sıkı kısıt: usbipd-win ile usbip-win2 gerçekten uyumlu mu.)
   - ⚠ **usbipd-win HopeBK'ye kurulmaz.** Bu PC adli inceleme istasyonu: root hub'larda zaten `usbip2_filter` var, Cellebrite filtreleriyle etkileşimi ölçülmedi (USBIP-FEASIBILITY.md); usbipd-win ayrıca VBoxUSB filtresi ekler. Üç USB filtre yığınının birlikte davranışı bir dosya incelemesi sırasında öğrenilmemeli.
   - Pi kutusu seçilirse bu test için ikinci bir Windows PC gerekmez; bu, Seçenek 2 lehine somut bir artıdır.
1. Aynı testi **mTLS tünel ajanı üzerinden** (aynı LAN'da) — TLS katmanının hıza etkisi; ardından UPnP eşlemesiyle dış IP üzerinden (router'a eşleme eklemek kullanıcı onayıyla).
2. **Yapay gecikme** (ör. 20/50/100/150 ms) ile tekrar; `--receive-mode zero-copy` ve `low-latency` ayrı ayrı. Cihaz sınıfı × RTT matrisi.
3. Milas'a kurulum, gerçek hatta ölçüm (§2 [Ölçülecek]).
4. Ancak bundan sonra izleyici çifti (§4).

---

## 6. Açık sorular
- Milas cihazının türü ve sürekli açık olup olmadığı (Milas cihazı kapalıysa USB gelmez).
- Takılacak USB türü / sınıfı.
- Torbalı IP'si sabit mi? Değişiyorsa Milas yeni adresi nereden öğrenecek (DDNS hizmeti, router'ın kendi DDNS özelliği vb.)?
- Annenin yapacağı tek işlem ne olacak (yalnız "tak" mı, yoksa onay da mı)?
- Lisanslar: usbipd-win GPL-3.0, usbip-win2 BSD-2-Clause. İkisi de ayrı program olarak çalıştırılır, koda bağlanmaz; kişisel kullanımda engel görünmüyor. Dağıtım yapılırsa yeniden incelenir.

## 7. Bu ön çalışmada doğrulananlar / doğrulanamayanlar
- **Bu oturumda doğrudan doğrulandı:** usbipd-win GPL-3.0 ve bind kalıcılığı (README); AutoBind politikasının cihaz listesine girişi ve isteğe anında bağlama (`ConnectedClient.cs` v5.3.0); usbip-win2 0.9.8.1 sürüm notu; bu PC'nin sürücü/NAT/router durumu.
- **Araştırma ajanının kaynaktan aktardığı, bu oturumda ayrıca açılmayan:** VBoxUSB imzaları, usbip-win2 yeniden bağlanma parametreleri, Raspberry Pi kernel ayarları, VirtualHere fiyat/ters bağlantı, gecikme ölçümleri.
- **Adım 0'da doğrulandı (2026-10-17):** usbipd-win 5.3.0 ↔ usbip-win2 0.9.8.0 birlikte çalışıyor (USB bellek + C920 kamera); ayrıntı tests/adim0/ADIM0-TEST.md.
- **Doğrulanamadı:** Türkiye'de CGNAT yaygınlığı (istatistik bulunamadı); internet üzerinden gerçek USB/IP hız ölçümü.

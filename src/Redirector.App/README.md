# USBReDirector (arayüz) — v0.5.0

Bir bilgisayara takılan USB'yi internet üzerinden başka bir bilgisayarda açan genel **sunucu/istemci** aracı. Tek program, iki rol.

**Görünüm (v0.3, kullanıcının seçtiği 1 numaralı tasarım — "Fluent açık"):** Windows 11 açık tema. Açık gri zemin üzerinde beyaz, yuvarlak köşeli kartlar; mavi birincil düğme ve beyaz, ince kenarlıklı ikincil düğmeler; Segoe Fluent Icons simgeleri; Segoe UI Variable yazı tipi. Durum kartındaki simge dairesi ve sağdaki rozet anlam renklerini taşır (yeşil, sarı, kırmızı). Cihaz tablosunda tür simgesi bulunur; yalnız durum hücresi renklidir. Kod: `Theme.cs` (`Card`, `FluentButton`, `Pill`, `IconCircle`, `ShellForm`).

**v0.5:**
- **Dil:** arayüz, günlük ve komut satırı araçlarının metinleri İngilizce.
- **Türkçe bırakılanlar** (uyumluluk için): ayar dosyası anahtarları (`Rol`, `Sunucu`, `Istemci`…), rol değerleri (`sunucu`/`istemci`), CLI seçenek adları, telemetri JSON alan adları, `RED ONAY` protokol satırı.
- **Başlık:** logonun yanındaki açıklama kaldırıldı.
- **Simgeler (`assets/icons`, üretici `tools/simge_uret.py`):**
  - `usbredirector.ico` (exe): mavi zemin, beyaz USB işareti.
  - `sunucu.ico`: mavi zemin + yeşil ekran rozeti.
  - `istemci.ico`: yeşil-turkuaz zemin + mavi yukarı ok rozeti.
  - `tunel.ico`: koyu gri zemin, kilit.
  - `upnp.ico`: mor zemin, küre.
- **Simgelerin kullanımı:** pencere başlık çubuğu, pencere içi başlık ve tepsi simgesi role göre değişir. 32 px ve altındaki boyutlarda rozetsiz sade sürüm kullanılır.
- **USB 2.0 yüksek hız düzeltmesi (istemci, `VBoxUsbHighSpeed.cs`):**
  - usbipd-win 5.3.0 VBoxUSB'ye `GET_DEVICE` çağrısını yapmıyor. Bu yüzden USB 2.0 yüksek hızlı aygıtların isochronous akışı (web kamerası, ses) 1/8 hızla gidiyordu.
  - İstemci, VBoxUSB'ye bağlanan her aygıtta bu çağrıyı kendisi yapıyor; yönetici yetkisi gerekmiyor.
  - Sonuç: dahili kamera bütün MJPG/YUY2 ayarlarında tam hız veriyor. Ölçüm: `tests/saha/SAHA-TEST.md`, "USB 2.0 yüksek hız düzeltmesi".
- **Kamera için ISO ön-okuma (istemci tüneli, `Redirector.Core/IsoPrefetchRelay.cs`, `Istemci.IsoOnOkuma`, varsayılan 32):**
  - Sorun: sunucudaki alıcı yalnız ~256 ms'lik kamera isteği açık tutuyor. Ağ bundan uzun takılınca kameranın tamponu taşıyordu. Dahili kamera da taştıktan sonra akış yeniden başlatılana kadar donuk kalıyordu.
  - Çözüm: istemci tüneli kamera (isochronous IN) isteklerini kendisi açık tutuyor (32 istek ≈ 512 ms önde). Kamera ağdan bağımsız olarak servis ediliyor, veri tamponda bekliyor ve sunucunun istekleri geldikçe iletiliyor.
  - Tampon (`IsoBuffer.cs`) dinamik: sınır 5 sn'den başlıyor, takılma ya da bant açığına göre **30 sn'ye kadar** büyüyor. Hat yavaşken veri atılmıyor, tutuluyor.
  - Hat hızlanınca birikim gerçek zamanın en çok **2 katı** hızla gönderiliyor. Bir anda boşaltma bu kamerayı hataya sokuyordu (ölçüldü).
  - Sürekli bant açığında tampon 30 sn'de doluyor; görüntü bu kadar gecikmeli gelir ve en eski bütün kareler atılır.
  - **Haritada gösterim:** tampon kullanan cihazın yanında dikey doluluk çubuğu ve tampondaki süre ("18 s") var. Çubuk 30 sn'ye göre doluyor; renk yeşil (<%30), sarı (<%70), kırmızı. Hem istemci hem sunucu penceresinde görünüyor; sunucuya istemci saniyede bir `BUF` satırı gönderiyor (`Redirector.Tunnel/README.md`). Kamera olarak tanınmayan ISO akışında da gösteriliyor; cihazda birden çok ISO ucu varsa kamera ucu, yoksa tamponu en derin olan uç seçiliyor.
  - Kamera tanıma: paket başlığında UVC "başlık sonu" biti (EOH) ya da PTS/SCR bayraklarıyla tutarlı başlık uzunluğu aranıyor. Logitech C920 (046d:08e5) EOH koymuyor (`0C 0C … FF D8`); eskiden kamera sayılmıyor, bütün kare atma ve sunucu düzleştirmesi bu yüzden açılmıyordu. Tanınmazsa günlüğe reddedilen paketin ilk baytları yazılıyor.
  - Atma, kamera (UVC) akışında **bütün kare** olarak yapılıyor ve kare kimliği (FID) yeniden hizalanıyor. Alıcıya yarım kare gitmiyor. Diğer ISO aygıtlarında en eski istek atılıyor.
  - `SET_INTERFACE` / `CLEAR_FEATURE` görülünce ön-okuma duruyor. 8 art arda hatalı tamamlanmada istekler olduğu gibi iletiliyor. 60 sn alıcıdan istek gelmezse duruyor.
  - Ölçüm: ev ağında 0,5 / 1 / 1,5 sn takılmalarda akış sürdü. Ön-okuma kapalıyken 0,5 sn takılma kalıcı donma yaptı. Ayrıntı: `tests/saha/SAHA-TEST.md`, "ISO ön-okuma".
  - `0` ön-okumayı kapatır.

**Bağlantı haritası (v0.4):** cihaz kartı varsayılan olarak router arayüzlerindeki gibi bir topoloji gösterir (`TopologyView.cs`). "Liste" düğmesi tabloya geçirir.
- **Yerleşim:** ortada mavi kutu içinde bu bilgisayar, üstte İnternet, yanda karşı bilgisayar (sunucu penceresinde istemci solda, istemci penceresinde sunucu sağda), altta USB cihazları.
- **Hatlar ve rozetler:** etkin hat yeşil düz, bekleyen hat gri kesiklidir. İnternet hattındaki rozette UPnP adresi, karşı bilgisayar hattındaki kilit rozetinde mTLS ve RTT bilgisi yer alır.
- **Cihaz renkleri:** yeşil = kullanılıyor / bu bilgisayarda; mavi = bağlanabilir / paylaşımda; gri = paylaşılmıyor; kırmızı = tanınmadı.
- **Etkileşim:** tıklamak cihazı seçer (düğmeler seçime göre çalışır). Sunucuda çift tıklamak cihazı bağlar ya da ayırır.
- **Cihaz türü ve simge (`DeviceTypes.cs`):** kamera, telefon, tablet, USB bellek, disk, yazıcı, fare, klavye, oyun kolu, ses, Bluetooth, seri port.
  - Telefonlar ürün adından (Android, iPhone, Galaxy, MTP, ADB) ya da üretici VID'inden tanınır: Samsung, Apple, Google, Xiaomi, Huawei, OnePlus, Motorola, LG, Sony, Oppo, Vivo, HTC, ZTE, MediaTek, TCL.
  - Telefon tanıma henüz gerçek bir telefonla denenmedi. mTLS tüneli ve UPnP programın içinde çalışır (`Redirector.Core`).

| Rol | Ne yapar | Pencere |
|---|---|---|
| **Sunucu** | USB bu bilgisayarda açılır. UPnP ile router'da port açar ve istemcinin bağlanacağı adresleri verir. | Bağlantı şeridi (internet adresi, yerel ağ adresi, sunucu parmak izi, **İnternet kodunu kopyala / Yerel kodu kopyala**); yeni istemci için **İzin ver / Reddet**; istemcideki USB listesi; **Bu PC'ye bağla / Ayır / Otomatik bağla**; RTT, hız, UPnP durumu |
| **İstemci** | USB bu bilgisayara takılır. Sunucunun verdiği adrese dışarı doğru bağlanır; istemci tarafında port açmak gerekmez. | Sunucu adresi alanı, **Kodu yapıştır / Bağlan**; sade durum başlığı ("Sunucuya bağlı", "USB sunucuda kullanılıyor — çıkarmayın", "Takılan USB tanınmadı…"); yerel USB listesi; **Bu portu paylaş / Paylaşımı kaldır** |

## Kurulum dosyaları (v0.5, `Setup.cs`, `tools/paket_olustur.ps1`)
Kurulum dosyası programın kendisidir: tek dosya, .NET içinde (ek çalışma ortamı gerekmez), sonuna rol ve bağlantı kodu eklenmiş. Ayrı bir paketleme aracı kullanılmıyor.
- **Üretme (sunucu bilgisayarında):** `tools\paket_olustur.ps1 -Kod usbredir://IP:PORT/PARMAKİZİ` (kod sunucu penceresindeki "Copy connection code"dan) ya da `-Adres IP:PORT` (parmak izi sunucunun sertifikasından hesaplanır). Çıktı `dist\`:
  - `USBReDirector-Sunucu-Kurulum.exe`
  - `USBReDirector-Istemci-Kurulum.exe`: bu sunucunun adresi ve parmak izi gömülü; sunucu başına ayrı üretilir. Özel anahtar içermez (sertifika laptop'ta üretilir).
  - Elle: `USBReDirector.exe --paketle cikti.exe --rol istemci --kod usbredir://…` (yalnız tek dosya yayınında çalışır).
- **İstemci kurulumu (tek tık):** dosya çift tıklanır, soru sorulmaz.
  1. Çalışan kopya düzgünce kapatılır.
  2. usbipd-win yoksa gömülü MSI kurulur (`vendor/usbipd-win`). **Yalnız bu adım** yönetici onayı (UAC) ister; usbipd-win kuruluysa hiç UAC çıkmaz.
  3. Program `%LOCALAPPDATA%\Programs\USBReDirector`'a kopyalanır. Ayar ve sertifika programın yanında durduğu için klasör kullanıcıya yazılabilir olmalı; Program Files kullanılmaz.
  4. `usbredirector.json`'da yalnız rol ve sunucu adresi / parmak izi yazılır (sunucu kurulumunda gerekirse `Sunucu.Yerel` de, aşağıya bakın); diğer ayarlar ve sertifika korunur (güncelleme aynı dosyayla yapılır).
  5. Oturum açılışında gizli başlatma (HKCU `Run`, `--gizli`), masaüstü ve Başlat menüsü kısayolu (rol simgesiyle: `istemci.ico` / `sunucu.ico` program klasörüne çıkarılır), Ayarlar → Uygulamalar'da kaldırma kaydı.
  6. Program açılır ve sunucuya bağlanır. İlk bağlantıda sunucuda **"İzin ver"** gerekir (onay bilerek korunur).
- **Sunucu kurulumu:** aynı adımlar (usbipd-win yerine usbip-win2 araçları `usbip\` altına çıkarılır). usbip-win2 sürücüleri gömülü değildir; yoksa kurulum sonunda uyarır (sürücü kurulumu yeniden başlatma ister). Windows Güvenlik Duvarı kuralı eklenmez; ilk dinlemede Windows izin sorar.
  - **Yerel port (`Sunucu.Yerel`) kendiliğinden seçilir.** Varsayılan `127.0.0.1:3240`, aynı bilgisayarda usbipd-win kuruluysa onun servisiyle (`[::]:3240`) çakışır (test dizüstü'de 2026-10-18'de ölçüldü; o gün elle `127.0.0.1:3241` yazılarak aşıldı).
    - İlk kurulumda (`usbredirector.json` yok ya da içinde `Sunucu.Yerel` yok) 3241'den başlayarak ilk boş port seçilir ve `127.0.0.1:PORT` olarak yazılır.
    - Güncellemede dosyadaki `Yerel` portu kullanılabiliyorsa olduğu gibi kalır; portu başka bir program dinliyorsa (adres fark etmez, `[::]` dahil) ya da port 3240 iken usbipd-win kuruluysa (servis o an dursa da) 3241'den başlayarak ilk boş porta taşınır. Çalışan kopya bu adımdan önce kapatıldığı için kendi dinleyicisi dolu sayılmaz.
    - Seçilen port kurulum penceresinde "Settings" satırında ve son mesajda (`Local USB/IP port: …`) gösterilir. Program portu usbip.exe'ye `-t` ile verir; başka ayar gerekmez.
    - Bu davranış yalnız derlemeyle doğrulandı; sunucu kurulumu henüz hiçbir bilgisayarda çalıştırılmadı.
- **Kaldırma:** Ayarlar → Uygulamalar → USBReDirector (`--kaldir`). Otomatik başlatma, kısayollar, kayıt ve klasör (ayar ve sertifikalar dahil) silinir; usbipd-win / usbip-win2 ayrı ürünlerdir, kalır.
- **Gizli başlatma:** `--gizli` ile pencere açılmaz, tepsi simgesi çalışır. Program çalışırken yeniden açılırsa (kısayol) "zaten çalışıyor" yerine pencere öne gelir.
- **Dikkat:**
  - İmzasız dosya tarayıcı ya da mesajlaşma uygulamasından indirilirse Windows SmartScreen "Windows bilgisayarınızı korudu" der ("Ek bilgi" → "Yine de çalıştır"). USB bellekle ya da ağ paylaşımıyla taşınan dosyada bu çıkmaz.
  - Güvenlik duvarı programı (bu evde GlassWire) yeni exe yolunu engeller; izin bir kez verilir.
- **Doğrulama (2026-10-18):**
  - Paket bilgisi eklenmiş dosya çalışıyor; bilgi çıkarılınca program birebir geri geliyor (yeniden paketlenen dosya özgün paketle aynı SHA256).
  - Laptop (test dizüstü), istemci paketi eski arayüz klasörünün üzerine (`--hedef …\gui`) kuruldu: 16 sn, soru yok, UAC yok (usbipd-win zaten kurulu). Program tek dosyayla değişti; `usbredirector.json` ve `istemci.pfx` aynı kaldı (onay gerekmedi); Run kaydı, Başlat kısayolu ve kaldırma kaydı oluştu; program açıldı ve sunucuya bağlandı, sunucu haritası cihaz adlarını gösterdi.
  - İkinci sürüm aynı yere yeniden kuruldu (güncelleme): 16 sn; masaüstü kısayolu `istemci.ico` simgesiyle oluştu.
  - `--gizli`: görünür pencere yok, istemci bağlandı. İkinci açılış pencereyi öne getirdi, tek işlem kaldı.
  - **Denenmedi:** varsayılan klasöre ilk kurulum (yeni sertifika + onay + GlassWire), usbipd-win MSI adımı, sunucu kurulumu, `--kaldir`.

## Kurulum akışı (ilk kez)
1. **Sunucu:** program açılır, rol "SUNUCU" seçilir.
   - Sertifika kendiliğinden üretilir (`sunucu.pfx`).
   - UPnP portu açılır; bağlantı şeridinde örneğin `203.0.113.10:47240` görünür.
   - **"İnternet kodunu kopyala"** ile `usbredir://IP:PORT/PARMAKİZİ` kodu alınır ve istemci tarafına gönderilir (mesaj, e-posta vb.).
2. **İstemci:** program açılır, rol "İSTEMCİ" seçilir; sertifika kendiliğinden üretilir (`istemci.pfx`).
   - Kod kopyalanır, **"Kodu yapıştır" → "Bağlan"**.
   - Pencerede "sunucuda onay bekleniyor" görünür ve istemcinin kendi parmak izi yazar.
3. **Sunucu:** "Yeni istemci bağlanmak istiyor — <ad>" başlığı çıkar ve parmak izi gösterilir. İstemcide görünenle aynıysa **"İzin ver"**.
   - İstemci en geç 5 sn'de bağlanır.
   - Onaylı istemci `usbredirector.json` dosyasına yazılır; bir daha sorulmaz.
4. **İstemci (tek seferlik, yönetici izni):** cihaz kartındaki **"Paylaşılan portlar"** görünümünde port seçilir ve **"Porta kural ekle"** denir. Port takılı cihazların listesinden seçilebilir ya da boş port için numarası yazılabilir (ör. `2-1`). Bundan sonra o porta takılan cihaz, sunucuda "Otomatik bağla" açıksa kendiliğinden sunucuya gider.
   - Klavye, fare, kamera ya da Bluetooth portu seçilirse uyarı çıkar.
   - **"Kuralı kaldır"** kuralı siler ve o porttaki cihazın normal paylaşımını da kaldırır. Zorla paylaşım cihaza bağlıdır, olduğu gibi kalır. Cihaz sunucuda kullanılıyorsa kaldırma engellenir.
   - **"Zorla paylaş":** cihazı bu bilgisayardaki bir program açık tutuyorsa (ör. iPhone + Apple Mobile Device Service) seçili cihaz için kullanılır. Kayıt cihaza bağlıdır ve her porta taşınır (`tests/saha/SAHA-TEST.md`).

Sunucu ile istemci aynı ağdaysa "Yerel kodu kopyala" kullanılabilir; UPnP gerekmez.

## Güvenlik
- Bağlantı kodundaki parmak izi, istemcinin **doğru sunucuya** bağlandığını garanti eder (mTLS pin).
- Sunucu yalnız **onaylanmış** istemci sertifikalarını içeri alır. Onaysız istemci TLS'i tamamlar ama `RED ONAY` yanıtı alır; kullanıcı onay verene kadar hiçbir USB/IP trafiği geçmez.
- usbipd ve usbip.exe yalnız 127.0.0.1'de konuşur; internete açılan port yalnız mTLS konuşur.
- PFX dosyaları parolasızdır ve program klasöründe durur; klasörün erişimi kısıtlanmalıdır.

## Çalıştırma ayrıntıları
- **Kapat (X) pencereyi tepsiye gizler.** Tamamen çıkmak için tepsi menüsünde "Çıkış" ya da `USBReDirector.exe --kapat [sunucu|istemci]` kullanılır (rol verilmezse ikisi de kapanır). Düzgün çıkışta sunucu bağlı cihazları ayırır ve UPnP eşlemesini siler.
- **Aynı bilgisayarda iki rol:** sunucu ve istemci ayrı klasörlerden ayrı programlar olarak açılabilir; tek kopya kilidi ve kapat/göster sinyalleri role göredir (`Local\USBReDirector.sunucu` / `.istemci`). Çakışmamaları için:
  - Sunucunun yerel USB/IP portu usbipd-win'in 3240'ından ayrı olmalı (`Sunucu.Yerel`, ör. `127.0.0.1:3241`; kurulum dosyası bunu kendisi seçer).
  - Aynı router arkasında iki sunucu varsa dış portları farklı olmalı (`Sunucu.UpnpDisPort`, ör. 47240 ve 47241). Sunucu kapanırken eşlemeyi dış port numarasıyla siler; aynı portu paylaşsalar birinin kapanması ötekinin eşlemesini de silerdi. İç port (`Dinle`) iki bilgisayarda da 47240 kalabilir.
  - Kurulum dosyası bir bilgisayara tek rol kurar (otomatik başlatma, kısayol ve kaldırma kaydı adları ortak); ikinci rol başka bir klasörden çalıştırılır.
  - Doğrulama (2026-10-18): sunucu PC'de istemci tepsideyken sunucu açıldı; ikisi birlikte çalıştı (sunucu 47240 + 127.0.0.1:3241, usbipd 3240, UPnP 47241 → sunucu PC), istemcinin laptop bağlantısı kopmadı, laptop sunucusunun 47240 eşlemesi değişmedi; `--kapat sunucu` yalnız sunucuyu kapattı. Laptop'ta da sunucu açıkken istemci açıldı; iki yön aynı anda bağlı kaldı (sunucu PC istemcisi → laptop sunucusu 192.168.1.20:47240; laptop istemcisi → sunucu PC sunucusu 203.0.113.10:47241, onaysız, daha önce onaylı). `--kapat istemci` yalnız istemciyi kapattı.
- `--upnp-kapali`: sunucu router'a eşleme açmaz (`UpnpDisPort: 0` ile aynı).
- `--ekran-goruntusu dosya.png`: 6 sn sonra pencereyi PNG'ye çizer ve kapanır.
- Ağ değişiminde (Wi-Fi ↔ mobil) eski veri oturumları hemen kapatılır; cihaz yeni yoldan ~4 sn'de yeniden bağlanır (`tests/saha/SAHA-TEST.md`, Saha testi 3).

## usbredirector.json (otomatik oluşur; elle düzenleme gerekmez)
```json
{ "Rol": "sunucu",
  "Sunucu": { "Dinle": "0.0.0.0:47240", "Yerel": "127.0.0.1:3240", "Sertifika": "sunucu.pfx",
              "IzinliIstemciler": [ { "Ad": "test dizüstü", "Pin": "41FC…", "Eklendi": "…" } ],
              "UpnpDisPort": 47240, "OtomatikBagla": true } }
{ "Rol": "istemci",
  "Istemci": { "Sunucu": "203.0.113.10:47240", "SunucuPin": "B25B…", "Sertifika": "istemci.pfx",
               "Hedef": "127.0.0.1:3240", "Ad": "test dizüstü", "IsoOnOkuma": 32 } }
```
Eski biçimdeki tek `IstemciPin` alanı okunurken izin listesine taşınır.

## Gereksinimler
- **Sunucu:** usbip-win2 sürücüleri (`usbip2_ude`, `usbip2_filter`) kurulu olmalı. İstemci araçları (`usbip.exe` vb., BSD-2) çıktıda `usbip\` altındadır.
- **İstemci:** usbipd-win 5.3.0 kurulu olmalı.
- **İki taraf:** .NET 9 Desktop Runtime gerekir (kurulum dosyasıyla kurulunca gerekmez: .NET içindedir). Güvenlik duvarı (bu evde GlassWire) `USBReDirector.exe`'ye izin vermeli; izin exe yoluna bağlıdır.

## Doğrulanan davranış
- **v0.1** (ev ağı + mobil hat, kamera ve bellek): `tests/saha/SAHA-TEST.md` saha testi 2 ve 3.
- **v0.2 ilk kurulum akışı (2026-10-18, ev ağı, hairpin üzerinden internet adresi):**
  - Laptop sertifikasız başlatıldı ve yeni sertifika üretti (41FC9ED3…).
  - Kullanıcı "Kodu yapıştır" → "Bağlan" dedi; sunucuda onay isteği göründü, "İzin ver" verildi (07:42:45).
  - İstemci bağlandı (07:42:50), kamera otomatik bağlandı (07:42:54).
  - Onay `IzinliIstemciler` listesine yazıldı.

## Bilinen sınırlar
- Aynı anda tek istemci bağlı olabilir; yeni istemci eskisinin yerini alır.
- Windows hizmeti yok; oturum açılışında otomatik başlatma yalnız kurulum dosyasıyla kurulunca var (HKCU `Run`).
- İstemcide port paylaşımı UAC onayı ister (tek seferlik).
- Sunucunun dış IP'si değişirse bağlantı kodu da değişir; DDNS henüz yok.
- Onaylı istemciyi arayüzden silme henüz yok; şimdilik ayar dosyasından silinir.

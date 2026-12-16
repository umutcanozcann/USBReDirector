# Adım 0 — USB'yi aynı evde laptop'tan HopeBK'ye taşıma testi

**Amaç:** UPnP ve tünel yokken, yalnız ev ağında: laptop'a (Milas rolü) takılan flash bellek HopeBK'de (Torbalı rolü, sunucu) açılıyor mu? usbipd-win 5.3.0 ile usbip-win2 0.9.8.0 birlikte çalışıyor mu? Hız ne kadar?
**Neden önce bu:** usbipd-win ↔ usbip-win2 uyumu için elimizde yalnız 2022 tarihli, ikinci elden bir beyan var (ON-CALISMA.md §7). Bu doğrulanmadan tünel/UPnP yazmanın anlamı yok.

## Roller
| Makine | Rol | Kurulacak |
|---|---|---|
| Diğer laptop | Milas (istemci; USB burada takılır) | usbipd-win 5.3.0, OpenSSH Server (Claude'un komut çalıştırması için) |
| HopeBK | Torbalı (sunucu; USB burada açılır) | Hiçbir şey kurulmaz — usbip-win2 sürücüsü zaten çalışıyor. **usbipd-win HopeBK'ye kurulmaz** (ON-CALISMA.md §5). |

## Laptop'ta (yönetici PowerShell, bir kez)
1. `tests\adim0` klasörünü laptop'a kopyala.
2. `Set-ExecutionPolicy -Scope Process Bypass`
3. `.\laptop_ssh_kur.ps1` → ekrandaki **kullanıcı adı + IP**'yi Claude'a ver. (Geri alma: `.\laptop_ssh_kur.ps1 -Kaldir`)
4. `winget install --exact dorssel.usbipd-win` (ya da GitHub'dan `usbipd-win_5.3.0_x64.msi`)

Bundan sonrasını Claude SSH ile yürütür:

## Test akışı
1. Laptop: `.\milas_hazirla.ps1` → durum, 3240 güvenlik duvarı kuralı, ağ profili, `usbipd list`.
2. Flash belleği laptop'a tak (boş bir bellek; test dosyası yazılır ve sonra silinir).
3. Laptop: `.\milas_hazirla.ps1 -BusId <BUSID>` → `usbipd bind`.
4. HopeBK: `.\torbali_test.ps1 -Remote <laptop IP>` → RTT, TCP 3240, uzak liste.
5. HopeBK (yönetici): `.\torbali_test.ps1 -Remote <laptop IP> -BusId <BUSID>`. Betik sırasıyla:
   - cihazı bağlar ve yeni sürücü harfinin gelmesini bekler;
   - 256 MB yazar;
   - cihazı ayırıp yeniden bağlar (önbellek boşalır, yeniden bağlanma da sınanır);
   - dosyayı okur ve SHA-256 karşılaştırır;
   - test dosyasını siler ve cihazı ayırır.
   Sonuç `sonuc-*.json` dosyasına yazılır.
6. Aynı ölçüm `-ReceiveMode low-latency` ile tekrarlanır.
7. **Port beyaz listesi (AutoBind) testi:** laptop'ta `.\milas_hazirla.ps1 -Temizle`, ardından `-BusId <BUSID> -Politika`; bellek çıkarılıp aynı porta yeniden takılır; HopeBK'de `-BusId` ile tekrar bağlanır. Ölçülecek iki şey: politika boş porta eklenebiliyor mu, sonradan takılan cihaz `usbip list` çıktısına düşüyor mu (ON-CALISMA.md §3.1).
8. Bitiş: laptop'ta `.\milas_hazirla.ps1 -Temizle`.

## Başarı ölçütü
- Bellek HopeBK'de sürücü harfiyle açılıyor; yazma, yeniden bağlama ve okuma sonrasında SHA-256 eşit.
- Hızlar ve RTT JSON'a yazılmış durumda. Sonraki adımın (tünel + yapay gecikme) karşılaştırma tabanı bu değerler.

## UPnP modülü (son teste kadar yalnız salt okunur)
`src\Redirector.Upnp` (.NET 9) — `upnp probe` / `upnp map ... --onay` / `upnp unmap ... --onay`.
- `probe` 2026-10-17'de HopeBK'de çalıştırıldı: Huawei EchoLife bulundu, WAN IP public, mevcut 6 eşleme okundu.
- İlk sürümde keşif başarısızdı; multicast yanlış arayüzden çıkıyordu. Düzeltme: her IPv4 arayüzünden ayrı multicast + ağ geçidine unicast M-SEARCH.
- `map` (`PortMapKeeper`):
  - eşlemeyi açar, kiranın yarısında yeniler;
  - router yalnız kalıcı eşleme kabul ederse (UPnP 725) kirayı 0 yapar;
  - başka makineye ait bir eşlemenin üzerine yazmaz;
  - hata olursa 30 sn sonra yeniden keşfeder;
  - çıkışta eşlemeyi siler;
  - WAN IP'si public değilse (CGNAT) uyarır.
- `map` henüz **çalıştırılmadı**: router ayarı değiştirdiği için en son testte, kullanıcı onayıyla çalıştırılacak. Dinleyiciye gelen bağlantı için Windows güvenlik duvarı kuralı ayrıca gerekir (tünel ajanı aşamasında eklenecek).

---

## Sonuçlar — 2026-10-17 (HopeBK ↔ HopeNB, aynı ev ağı)

**Ortam:**
- HopeBK: Ethernet, usbip-win2 0.9.8.0.
- HopeNB (Milas rolü): Wi-Fi 5 GHz 802.11ac (bağlantı hızı 866/1733 Mbps, sinyal %90), usbipd-win 5.3.0.
- RTT ort. 2,5 ms.
- Ağın ham taşıma kapasitesi: `scp` 128 MB laptop→HopeBK **56,8 MB/s** (şifreleme dâhil; alt sınır).
- Cihaz: Teclast CoolFlash 8 GB, USB Mass Storage BOT (08/06/50), VID:PID 23a9:ef18.

**Kanıtlananlar:**
1. **usbipd-win 5.3.0 ↔ usbip-win2 0.9.8.0 birlikte çalışıyor** (ON-CALISMA §7'deki en büyük belirsizlik kapandı). `usbip list -r` cihazı gördü, `attach` sonrası disk **1,4 sn**'de H: olarak açıldı. Ayırıp yeniden bağlama 1,1–1,2 sn sürdü.
2. Uçtan uca bütünlük: 256 MB yazma → ayır/yeniden bağla → okuma, **SHA-256 eşit** (`sonuc-20261017-201125.json`).
3. Uzak disk HopeBK'de yerel disk gibi davranıyor. Kullanıcının **WriteProtect** aracı onu diğer USB diskler gibi algılayıp yazma korumasına aldı. Koruma bu bağlantı için elle kapatılınca yazma yapılabildi.

**Hız (aynı bellek, yerel ve uzak):**

| Ölçüm | Laptop'ta yerel | USB/IP, HopeBK | Oran |
|---|---|---|---|
| Yazma 256 MB, WriteThrough | 6,44 MB/s | 2,85 MB/s | %44 |
| Okuma 128 MB, önbelleksiz, 1 MB blok | 16,53 MB/s | 4,39–4,86 MB/s | %27–29 |
| Okuma, 64 KB blok | — | 3,81–4,56 MB/s | — |

- `zero-copy` ile `low-latency` arasında LAN'da anlamlı fark yok (4,39 / 4,44 MB/s, 1 MB blok; `okuma-20261017-202257.json`).
- Uygulamanın blok boyutu (64 KB / 1 MB) hızı değiştirmiyor.
- **Darboğaz ağ bant genişliği değil:** ağ en az 56,8 MB/s taşıyabiliyorken USB/IP 4,4 MB/s'de kaldı. Kayıp, istek başına gidiş-dönüş ve işleme maliyetinden geliyor **[Varsayım — istek boyutu ve sayısı henüz ölçülmedi]**. İnternette RTT 2,5 ms'den çok daha büyük olacağı için bu oranın düşmesi beklenir **[Ölçülecek — yapay gecikmeyle, §5 adım 2]**.

**Bulunan sorunlar:**
- **GlassWire** (laptop) usbipd.exe'yi gelen/giden yönde engelledi; Windows 5157 olaylarıyla kanıtlandı. Kullanıcı GlassWire'dan izin verdi. Milas cihazında üçüncü taraf güvenlik duvarı varsa aynı izin gerekir.
- Laptop'ta Cellebrite filtreleri (`cbrtfltr`, `lusbcbrt`) ve `UsbDk` var; usbipd uyarı verdi, ama `bind` zorlama (`--force`) gerekmeden çalıştı.
- **`usbipd unbind` sonrasında bellek laptop'a geri dönemedi:** "Device Descriptor Request Failed" (0000:0002) hatası verdi; `pnputil /restart-device` sonrası USB yolundan tamamen düştü. **Fiziksel çıkar-tak gerekti.** Milas'ta bu, annenin müdahalesi demek. Ajan `unbind` yapmamalı ya da yapınca kurtarma yolu bulunmalı **[Ölçülecek: aynı davranış filtresiz bir makinede de oluyor mu]**.
- WriteProtect'te uzak disk için "Kalıcı güven: Kimlik yetersiz" görünüyor. USB/IP diskine kalıcı güven verilemiyor; yalnız bağlantı başına "Koruma KAPA" çalışıyor.
- Betik düzeltmeleri:
  - PS 5.1'de native stderr uyarısı betiği durduruyordu → `ErrorActionPreference = 'Continue'`.
  - Yazma hatasında betik artık temiz çıkıyor.
  - `-MevcutPort/-MevcutHarf` ile var olan bağlantı kullanılabiliyor.
  - Salt okunur hız testi için `torbali_okuma.ps1` eklendi.

### Kamera (isochronous) testi — Logitech HD Pro Webcam C920 (046d:08e5), laptop 4-2

- Laptop'ta `usbipd bind --busid 4-2` normal çalıştı. Bu PC'de `attach` sonrası **Camera + MEDIA + Mikrofon (AudioEndpoint) aygıtları hepsi OK** (CM_PROB_NONE). High Speed (480 Mbps), mode zero-copy.
- **Görüntü geldi:** OpenCV ile kareler yakalandı, 1920×1080 kare temiz ve gerçek görüntü (göz ile doğrulandı). Betik `kamera_test.py`, sonuç `kamera-20261017.json`.

| Arka uç | Çözünürlük | İlk kare | FPS (6 sn) | Başarısız okuma |
|---|---|---|---|---|
| MSMF | 640×480 | 27,3 sn | 12,1 | 0 |
| MSMF | 1280×720 MJPG | 27,8 sn | 11,2 | 0 |
| MSMF | 1920×1080 MJPG | 28,9 sn | 14,6 | 0 |
| DSHOW | 640×480 | 4,3 sn | 4,5 | 0 |
| DSHOW | 1280×720 MJPG | 6,9 sn | 1,3 | 0 |
| DSHOW | 1920×1080 MJPG | 6,9 sn | 1,2 | 0 (son kare siyah) |

- **ON-CALISMA §0'daki çelişki kapandı:** usbip-win2 0.9.8.0 isochronous aktarımı **taşıyor**. UfedWiFiPorter belgesindeki "ISO desteklenmez" ifadesi o projenin sentetik PoC sunucusuna aitti.
- FPS, C920'nin nominal 30 fps'inden düşük. Sebebi ayrılmadı: C920 loş ışıkta pozlama için fps'i kendiliğinden düşürür; bunun yanında USB/IP gecikmesi de etkili olabilir. **[Ölçülecek: aynı ışıkta laptop'ta yerel fps]**
- MSMF'de kameranın açılması ~27 sn sürüyor; DSHOW'da 4–7 sn. **[Ölçülecek: yerelde açılma süresi]**
- Mikrofon yalnız aygıt olarak görüldü, ses kaydı denenmedi.
- Kamera `unbind` edilmedi; bellekteki "unbind sonrası geri dönmeme" davranışı kamerada denenmedi.

### Port beyaz listesi (AutoBind) testi — laptop port 4-2

1. Kamera `unbind` edildi; laptop'a **sorunsuz geri döndü** (Camera OK).
2. `usbipd policy add --effect Allow --operation AutoBind --busid 4-2` sonrası durum `Allowed` oldu.
3. HopeBK'den `usbip list -r` **paylaşılmamış ama izinli** kamerayı listeledi; `attach` cihazı o anda paylaşıma açtı (2,2 sn), Camera, Mikrofon ve MEDIA aygıtlarının hepsi OK. Ayırdıktan sonra kamera `Shared` kaldı: AutoBind, cihazı **kalıcı paylaşıma** çeviriyor (kaynaktaki `Persist` çağrısıyla uyumlu).
4. **Farklı cihaz, aynı port:** kamera çıkarıldı, bellek 4-2'ye takıldı.
   - Bellek önceki kalıcı paylaşımı yüzünden önce `Shared` göründü: paylaşım cihazın seri numarasına bağlı ve cihazla birlikte port değiştiriyor.
   - `unbind` yapıldı; bellek laptop'a **sorunsuz döndü**. İlk denemedeki "Device Descriptor Request Failed" sorunu bu sefer tekrarlanmadı.
   - Sonra durum `Allowed` oldu. HopeBK'den `attach` ile disk **1,8 sn**'de H: olarak açıldı.
   - → **"Şu deliğe takılan gelir" usbipd-win'in hazır politikasıyla çalışıyor.**
5. "unbind sonrası geri dönmeme" sorunu 3 denemenin 1'inde (bellek, port 2-1) görüldü; kamera (4-2) ve bellek (4-2) denemelerinde görülmedi. Sebep ayrılmadı **[Ölçülecek]**. **Güncelleme:** tünel testinde 20 ms turunda istemci belleği bıraktıktan sonra ikinci kez görüldü; bu sefer `unbind` olmadan. Ayrıntı: tests/tunel/TUNEL-TEST.md "Görülen sorunlar".
6. Temizlik: bellekteki test dosyaları laptop'ta yerel olarak silindi. İkinci tam testin 256 MB'lık dosyası silinmemişti, çünkü yeniden bağlamada WriteProtect korumayı geri açmıştı. `torbali_test.ps1` artık silme başarısızlığını bildiriyor.

**Laptop'ta bırakılan durum:**
- AutoBind politikası (4-2) duruyor.
- C920'nin kalıcı paylaşım kaydı duruyor (`Persisted`).
- usbipd servisi ve OpenSSH Server çalışıyor.
- Geri alma: `.\milas_hazirla.ps1 -Temizle` ve `.\laptop_ssh_kur.ps1 -Kaldir`.

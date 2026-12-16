# usbipd-win üst proje taslakları (2026-10-18)

Hiçbiri GitHub'a gönderilmedi. Gönderme kararı ve işlemi kullanıcınındır.

| Dosya | Ne |
|---|---|
| `ISSUE.md` | dorssel/usbipd-win için yeni hata kaydı (İngilizce) |
| `PR.md` | PR açıklaması (İngilizce) |
| `0001-vboxusb-get-device-high-speed.patch` | Yama: master `1f6fdc8` üzerine `git apply` ile uygulanıyor; derlendi ve testleri geçti (aşağıda) |
| `COMMENT-1006.md` | Açık kayıt #1006'ya yorum |

## Gönderme sırası
1. `ISSUE.md`: `<Windows version / build>` alanını doldur, kaydı aç.
2. Yamalı usbipd.exe'yi donanımda dene (`PR.md` → "Testing" kutuları). Derleme ve birim testleri yapıldı; donanım denemesi yapılmadı.
3. PR'ı aç; `#<issue>` alanını doldur. `ISSUE.md`'deki PR bağlantısını kayda yorum olarak ekle.
4. `COMMENT-1006.md`'deki `#<issue>` ve `#<pr>` alanlarını doldurup #1006'ya yaz.

## Derleme doğrulaması (2026-10-18 10:44–10:48) [Ölçüldü]
- Kaynak: `git clone https://github.com/dorssel/usbipd-win`, `1f6fdc831bc479b3e581923e39b7c7066bc01284`. GitHub'a hiçbir şey gönderilmedi.
- SDK: `global.json` tam olarak 10.0.402 istiyor. `dotnet-sdk-10.0.402-win-x64.zip` builds.dotnet.microsoft.com'dan indirildi (kullanıcı onayıyla). SHA-512, Microsoft'un releases.json'ındaki değerle aynı. Sisteme kurulmadı, scratchpad'e açıldı.
- Yamasız: `dotnet build Usbipd\Usbipd.csproj -c Release -p:Platform=x64` → 0 uyarı, 0 hata. Platform verilmezse CsWin32 SetupDi tiplerini üretmiyor ve 89 hata çıkıyor; üst projenin CI'ı da `-p:Platform=x64` veriyor.
- Yamalı: aynı komut x64 ve ARM64 için 0 uyarı, 0 hata. Her iki `usbipd.dll` içinde `UsbSupGetDev` var, yani yeni kod derlemeye girdi.
- `dotnet test --project UnitTests -c Release -p:Platform=x64` → 3037/3037 geçti.
- Donanımda çalıştırılmadı: yamalı usbipd.exe kurulmadı, kameraya karşı denenmedi.

## Görev metninden sapma
- Görevde "enum'a 0x603 girdisini eklemek" yazıyordu. `SUPUSB_IOCTL.GET_DEVICE` (0x603), `Usbipd/Interop/VBoxUsb.cs` içinde v5.3.0'da da master'da da **zaten tanımlı**, yalnız çağıran yok. Yama bu yüzden yalnız `UsbSupGetDev` yapısını ve çağrıyı ekliyor.
- Yama 5.3.0'a değil master'a göre yazıldı. Master'da sıralama/marshalling kodu yeniden yazıldı (`Unsafe.SizeOf`, `MemoryMarshal.AsRef`); yama bu biçime uyuyor.

## Gönderen karar vermeli
- `PR.md` sonunda "🤖 Generated with Claude Code" satırı var. PR kullanıcının GitHub kimliğiyle açılacak; bu satırı bırakıp bırakmamak kullanıcının kararı. Bazı üst proje bakımcıları yapay zekâ ile üretildiği yazan PR'ları kabul etmiyor.
- Hata yönetimi: yamada `GET_DEVICE` hatası bağlamayı durduruyor (GET_VERSION/CLAIM gibi). `PR.md` bunu bakımcıya seçenek olarak sunuyor.

## Taslaklara alınmayanlar
Şunlar SAHA-TEST'te `[Varsayım]` olarak işaretli ya da konu dışı: router hairpin sonuçları, Linux alıcıda düzeltme sonrası hatalı karelerin Wi-Fi açıklaması, C920 yorumu. Linux alıcıdaki hatalı kareler taslakta "incelenmedi" diye geçiyor.

## Kaynaklar (okundu)
- usbipd-win v5.3.0 ve master `1f6fdc8`: `Usbipd/VBoxUsb.cs`, `Usbipd/Interop/VBoxUsb.cs`, `Usbipd/AttachedEndpoint.cs`, `Usbipd/DeviceFile.cs`.
- v4.3.0, v5.3.0 ve master `1f6fdc8` kaynak arşivlerinin tamamında `grep GET_DEVICE`: yalnız enum tanımları (0x603 VBoxUsb, 0x617 VBoxUsbMon) var, 0x603'ü çağıran yok.
- VirtualBox `VBoxUsbRt.cpp` (`vboxUsbRtDispatchGetDevice`, `vboxUsbRtUrbSend`), `VBoxUsbTool.cpp`, `usblib-win.h`, `VBoxUsbLib-win.cpp` (`usbLibMonDevicesUpdate`). `USBProxyDevice-win.cpp` `GET_DEVICE` çağırmıyor; VirtualBox'ta bayrağı dolduran, host kütüphanesinin aygıt taraması.
- Ölçümler: `../SAHA-TEST.md` "USB 2.0 yüksek hız düzeltmesi", `../dahili-kamera/usbmon/OZET.txt`, `../dahili-kamera/usbmon_hs/OZET.txt`, `../dahili-kamera/win_lan_tarama-20261018.json`, `../dahili-kamera/win_lan_hs_uygulama-20261018.json`.

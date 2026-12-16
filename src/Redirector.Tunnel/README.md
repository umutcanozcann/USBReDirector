# tunel — mTLS ters tünel ajanı (USBReDirector r1)

İstemcideki USB/IP sunucusunu (usbipd, 127.0.0.1:3240) sunucudaki usbip.exe'ye taşır. Bağlantıyı **istemci dışarı doğru açar**; istemcide port açmak ya da router ayarı yapmak gerekmez. Dinleyen taraf sunucudur; internete açılırken router'da port **UPnP** ile açılır.

> 2026-10-18: proje genelleştirildi. Eski belgelerde geçen **sunucu tarafı = sunucu**, **istemci tarafı = istemci** demektir.

```
[İstemci: USB takılı]                                  [Sunucu: USB açılır]
usbipd 127.0.0.1:3240  ◄── veri ──┐                     0.0.0.0:47240  (mTLS, istemci buraya bağlanır)
                                  │  CTRL (sürekli)  ──► 127.0.0.1:3240 (usbip.exe buraya bağlanır)
istemci ── mTLS ─────────────────►┘  OPEN id ◄──           │ her yerel bağlantı için:
         DATA id (oturum başına ayrı bağlantı) ──────────►  │ OPEN id → istemci tarafı DATA id açar → ikisi eklenir
```

## Protokol
- Her TLS bağlantısının ilk satırı: `CTRL <ad>` (kontrol) ya da `DATA <id>` (veri).
- **İstemci onayı:** sunucu, sertifika parmak izi izin listesinde olmayan istemciye `RED ONAY` gönderip bağlantıyı kapatır ve onu "onay bekleyenler" listesine koyar (`TunnelServer.PendingClients`, `Allow`, `Reject`). İstemci onay beklerken 5 sn'de bir yeniden dener. "Bağlı" sayılmak için sunucunun ilk `PING`'i beklenir. Satır bayt bayt okunur; ardından gelen USB/IP verisi akışta kalır.
- Kontrol kanalı (sunucu `PING` gönderim anından `PONG` gelişine kadar geçen süreyi RTT olarak ölçer; telemetride `rtt_ms_*`):
  - Sunucudan istemciye `PING` (5 sn'de bir) ve `OPEN <id>` gider; istemci `PONG` ile yanıtlar.
  - İstemci cihaz adları değişince (ve her yeni bağlantıda) `DEVS`, ardından her cihaz için `DEV <port> <ad>` gönderir; ad URL kodludur ve satır 128 baytı aşmayacak biçimde kısaltılır. Sunucu arayüzü cihazları bu adlarla gösterir; eski sunucu bu satırları yok sayar.
  - İstemci, ISO tamponu olan her cihaz için (kamera ucu öncelikli) saniyede bir `BUF <port> <tampondaki ms> <üst sınır ms>` gönderir. Sunucu son 3 sn'de gelenleri haritada çubuk ve süre olarak gösterir; eski sunucu yok sayar.
  - Sunucu 45 sn ses alamazsa bağlantıyı kapatır; istemci 45 sn `PING` göremezse yeniden bağlanır.
  - İstemci yeniden bağlanırken bekleme süreleri: 1, 2, 5, 10, 30 sn.
- Yerel usbip bağlantısı geldiğinde sunucu `OPEN id` gönderir ve 15 sn içinde `DATA id` bekler; gelmezse yerel bağlantıyı kapatır.
- Oturum başına ayrı TCP bağlantısı açılır. Böylece bir oturum yavaşlarsa ötekini bekletmez ve TCP içinde TCP taşınmaz.
- Tüm soketlerde `TCP_NODELAY` ve keepalive (30 sn / 10 sn / 6 deneme) açık.
- **Ağ değişimi:**
  - Yeni `CTRL` farklı bir istemci tarafı adresinden gelirse sunucu eski adresin veri oturumlarını hemen kapatır; eski kanala gönderilmiş, yanıt bekleyen `OPEN`'lar hemen başarısız sayılır.
  - İstemci, yerel adresi değişince eski veri oturumlarını kapatır.
  - Adres değişmediyse sağlam oturumlara dokunulmaz.

## Güvenlik
- TLS 1.2 ya da 1.3, **karşılıklı sertifika** kullanılır. Ortada bir CA yok; her uç karşı tarafın sertifikasının SHA-256 parmak izini bilir (pin) ve yalnız onu kabul eder.
- usbipd ve usbip.exe yalnız 127.0.0.1'de konuşur. Dışarı açılan port çıplak USB/IP değildir.
- Sertifikalar `tunel sertifika --klasor <dizin>` ile üretilir: ECDSA P-256, 10 yıl geçerli.
  - `sunucu.pfx` sunucu tarafında, `istemci.pfx` istemci tarafında durur.
  - **PFX dosyaları parolasızdır**; bulundukları klasörün erişimi kısıtlanmalıdır.

## Kullanım
```
tunel sertifika --klasor yapilandirma
tunel sunucu  --sertifika sunucu.pfx  --istemci-pin <hex>[,<hex>...] [--dinle 0.0.0.0:47240] [--yerel 127.0.0.1:3240] [--upnp-dis-port N] [--telemetri f.json]
tunel istemci --sunucu <host>:47240 --sertifika istemci.pfx --sunucu-pin <hex> [--hedef 127.0.0.1:3240] [--ad istemci] [--ek-rtt-ms N] [--telemetri f.json]
```
- sunucu tarafında: `usbip.exe list -r 127.0.0.1` ve `usbip.exe attach -r 127.0.0.1 -b <busid>`.
- `--upnp-dis-port N`: router'da TCP N → sunucu PC:47240 eşlemesini açar, kiranın yarısında yeniler, çıkışta siler (`src/Redirector.Upnp`). **Router ayarı değiştirir.**
- `--iso-onokuma N`: kamera gibi isochronous IN uç noktaları için istemci tarafında N isteği açık tutar (`IsoPrefetchRelay`). Varsayılan 0 (kapalı); arayüz 32 kullanır. `--ek-rtt-ms` verilirse kullanılmaz.
- `--ek-rtt-ms N`: **yalnız test için.** İstemci her yönde her parçayı N/2 ms bekletir, böylece RTT'ye +N ms eklenir. Sıra korunur, bant genişliği sınırlanmaz. Windows zamanlayıcısı 1 ms'ye indirilir; gerçekleşen sapma telemetride `gecikme_sapma_ms_ort` alanında görünür.
- Telemetri: saniyede bir küçük bir JSON dosyasının üzerine yazılır (oturum sayısı, iki yönde toplam bayt ve anlık hız). Ayrıntılı paket log'u tutulmaz.

## Bilinen sınırlar (r1)
- Sunucu aynı anda tek bir istemci kabul eder; yeni `CTRL` bağlantısı eskisinin yerini alır.
- Servis kurulumu (Windows hizmeti / otomatik başlatma) henüz yok.
- Sunucunun IP'si değişirse istemcinin yeni adresi bulma yolu (DDNS vb.) henüz yok.
- Bu PC'de ve laptop'ta GlassWire yeni programları engelliyor; `tunel.exe` için iki tarafta da elle izin verildi.

# 🔌 USBReDirector

### Share any USB device over the internet — the server opens it, the client uses it

**Take a USB device plugged into one Windows PC and make it behave like it is plugged into another — across the internet. One program, two roles, WireGuard tunnel, mTLS with per-client PINs.**

Windows
WinForms
USB over IP
Internet

**English** · Türkçe

---

## ✨ What is this?

`usbipd-win` shares USB devices **inside a LAN**. USBReDirector takes the same idea **across the internet**:
the server PC attaches a device and exposes it through an encrypted **WireGuard tunnel** with a **mTLS control
channel** and **per-client certificates with 4-digit PINs**; the client PC attaches it again and the device shows
up as if it were plugged in locally.

It is a **bridge, not a second driver**: everything on the wire is standard USB/IP, everything on the machine is
standard Windows drivers. The server never has to trust the network — clients are approved one by one, by PIN,
and the tunnel keys are generated on first run.

> **Built around a real chain:** forensic workstation → USBReDirector server → internet → USBReDirector client →
> USB device. The same ideas apply to any "device is there, data must move" setup: scanners, dongles, cameras,
> programmers, modems.

---

## 🚀 Highlights

- **One program, two roles** — the server opens devices, the client shares them; both can run on the same PC at the same time (separate tray instances, separate locks).
- **Internet reach, not just LAN** — WireGuard tunnel + **UPnP port mapping** with a manual fallback (port forward + address paste).
- **mTLS + per-client PINs** — the server shows a connection code `usbredir://ip:port/fingerprint`; every client gets its own certificate and a 4-digit PIN the server approves.
- **Camera support that works** — **ISO prefetch buffer** for isochronous streams (webcams, capture cards) and a **USB 2.0 high-speed fix** for cameras that misnegotiate.
- **Live topology map** — devices, tunnels and ports at a glance, plus device list and share controls per role.
- **Dependency bootstrap** — the installer and `kurulum.ps1` download `usbipd-win`, the WireGuard client and the .NET runtime **from their official public sources**; nothing huge is mirrored by us.
- **Bilingual docs** — repository and installers documented in English and Turkish; the app UI follows Windows display language.

---

## 🖥️ Screenshots

**Server role** — waiting for a client, UPnP status, connection-code buttons, topology map:

![Server window](docs/screenshots/server-window.png)

**Client role** — USB device list with share controls and the outbound-connect form:

![Client window](docs/screenshots/client-window.png)

*IP addresses, hostnames and certificate fingerprints are frosted (blurred) in these captures for privacy; the UI is otherwise unmodified.*

---

## 📦 Installation

### Option A — Windows installer (recommended)

Two installers, one per role — download from the project page:

> 🔗 **https://hopetech.tr/software/usbredirector/**
> `USBReDirector-Sunucu-Kurulum.exe` — server role (opens devices)
> `USBReDirector-Istemci-Kurulum.exe` — client role (asks for the connection code on first launch)

- The **server** installer needs nothing but the device: first run asks to install the missing dependencies
  (`usbipd-win`, WireGuard client, .NET runtime) from their official sources.
- The **client** installer asks for the **connection code** copied from the server window
  (`usbredir://ip:port/fingerprint`) — every server generates its own, so nothing can be pre-embedded.
- The installers are **not code-signed** — Windows SmartScreen may warn on first run (*More info → Run anyway*).
- Driver-level operations (`usbipd bind/attach`) need **admin** once; the app itself runs per-user.

### Option B — From source

```bash
git clone https://github.com/umutcanozcann/USBReDirector.git
cd USBReDirector
dotnet build USBReDirector.sln                 # build
dotnet publish src/Redirector.App/Redirector.App.csproj -c Release -r win-x64 \
    --self-contained true -p:PublishSingleFile=true -o publish_out
.\kurulum.ps1                                  # dependency check/install, then start
```

Single-file release bundles are produced with the role/connection code embedded:

```powershell
.\publish_out\USBReDirector.exe --paketle dist\USBReDirector-Sunucu-Kurulum.exe --rol sunucu
.\publish_out\USBReDirector.exe --paketle dist\USBReDirector-Istemci-Kurulum.exe --rol istemci
```

---

## 🔐 Roles, security & approval

- **Server:** attaches local devices, opens the tunnel, prints the connection code and the **server fingerprint**.
  Clients appear in the approval list; approve by 4-digit PIN, revoke anytime.
- **Client:** pastes the connection code (or address + fingerprint), connects over mTLS; the device appears under
  the USB device tree like a local attach.
- **Keys:** WireGuard keys and the mTLS client certificate are generated on first run; private keys never leave
  the machine. The repository ships **no** certificates, pins or addresses.
- **Screenshots:** every public capture frosts IPs, hostnames and fingerprints (see above).

---

## 🏗️ Architecture

```
        server PC                                   client PC
  ┌─────────────────────┐                   ┌─────────────────────┐
  │ USB device (USB/IP) │                   │  virtual host bus    │
  │        ▲            │                   │        ▲            │
  │  usbipd-win         │                   │  usbipd-win         │
  │        ▲            │                   │        ▲            │
  │  USBReDirector      │   WireGuard UDP   │  USBReDirector      │
  │  server role        │◀─────────────────▶│  client role        │
  │  (mTLS control)     │   tunnel + USB/IP │                     │
  └─────────────────────┘                   └─────────────────────┘
```

- Control plane: mTLS session with per-client certificate + PIN approval.
- Data plane: USB/IP frames inside the WireGuard tunnel; isochronous traffic goes through the ISO prefetch
  buffer to survive jitter.
- UPnP maps the tunnel port when the router allows it; otherwise the manual port-forward path is used.

---

## 📁 Project layout

```
USBReDirector/
  src/
    Redirector.App/      # WinForms UI, roles, theme, installer stamping (Setup.cs)
    Redirector.Core/     # tunnel, certificates, UPnP gateway, ISO prefetch
    Redirector.Tunnel/   # WireGuard tunnel wrapper
    Redirector.Upnp/     # UPnP port mapping
  kurulum.ps1            # dependency check/install + start
  tools/paket_olustur.ps1# single-file release bundler (role + code embedding)
  docs/screenshots/      # frosted-privacy UI captures
  THIRD-PARTY-NOTICES.md # component-by-component licenses
```

---

## 🧾 Third-party licenses & credits

USBReDirector itself is provided by **HopeTech**. It depends on open-source components; the full text of every
license is in **THIRD-PARTY-NOTICES.md**.

| Component | Source | License |
|---|---|---|
| **usbip-win2** 0.9.8.0 client binaries | vadimgrn/usbip-win2 | BSD-2-Clause (bundled in `vendor/`); contains CLI11 and usb.ids (BSD-3-Clause) and spdlog (MIT) |
| **usbipd-win** 5.3.0 | dorssel/usbipd-win | GPL-3.0 (official MSI embedded in the client setup, installed as a separate program by `msiexec`, not linked) |
| **WireGuard client** | WireGuard LLC | MIT (downloaded by the setup, not bundled) |
| **.NET runtime** | Microsoft | .NET Library License and MIT (self-contained bundle) |
| **Windows drivers / USB stack** | Microsoft | OS component, not redistributed |

`usbipd-win` is GPL-3.0. The client setup carries the official, unmodified `usbipd-win_5.3.0_x64.msi`
(SHA-256 `1c984914…d938`, identical to the upstream release) and installs it as a separate program. Its complete
corresponding source is attached to every USBReDirector release as `usbipd-win-5.3.0-source.zip`, together with the
GPL-3.0 text, and is also available upstream at tag `v5.3.0`. The bundled `usbip-win2` client binaries keep their
BSD-2-Clause notice in `THIRD-PARTY-NOTICES.md`; no kernel-side code is bundled.

## 📄 License

USBReDirector itself: Proprietary — © HopeTech. All rights reserved. See [LICENSE](LICENSE): you may read the source and install and use the official release builds; copying, modification and redistribution require written permission. The third-party components above keep their own licenses.

---

## 🔗 Links

- 🌐 **Website / download:** https://hopetech.tr/software/usbredirector/
- 📚 **License texts:** THIRD-PARTY-NOTICES.md
- 🐛 **Issues / discussion:** GitHub Issues on this repository

---

## 🇹 Türkçe Özet

**USBReDirector**, bir Windows PC'ye takılı USB cihazı **internet üzerinden** başka bir Windows PC'ye
taklatır: sunucu tarafı cihazı açar, istemci tarafı yereldeymiş gibi kullanır. Tek program iki rol; aynı
bilgisayarda ikisi birlikte çalışabilir.

- **WireGuard tüneli + UPnP** port eşlemesi (manuel port yönlendirme yedeğiyle).
- **mTLS + istemci başına 4 haneli PIN**: sunucu bağlantı kodunu gösterir, istemcileri PIN ile onaylarsınız.
- **Kamera desteği:** izokron akışlar için ISO ön-bellegeçirme tamponu ve USB 2.0 yüksek hız düzeltmesi.
- **Kurulum:** rol başına iki kurulumcu; eksik bağımlılıklar (usbipd-win, WireGuard, .NET runtime) ilk
  çalıştırmada **resmî public kaynaklardan** indirilir.

---

**HopeTech** · hopetech.tr · info@hopetech.tr

*Made for devices that are there, but must move.*
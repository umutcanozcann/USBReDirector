# USBReDirector

**One program, two roles.** Plug a USB device into one Windows PC and open it
on another Windows PC over the internet, as if it were locally attached.

- **Server** — the PC the device will appear on. Opens a port via UPnP,
  listens, approves clients, and attaches the device locally (import side).
- **Client** — the PC the device is plugged into. Connects outbound (no router
  setup needed), shares the device, and exports it over USB/IP.

The transport is USB/IP over a **WireGuard** tunnel with an mTLS control
channel and per-client certificate pins; the server approves every new client.
Camera (isochronous) streams get a prefetch buffer on the client so network
jitter never freezes them.

## Requirements

- Windows 10/11 x64
- Setup downloads what is missing: `usbipd-win` (export side),
  `usbip-win2` UDE/VHCI driver (import side, installed deliberately with
  `-InstallImport`), optional WireGuard client (`-IncludeWireGuard`).
  No kernel driver is installed unless you ask for it.

## Setup

```powershell
.\kurulum.ps1                    # audit + download dependencies (no system changes)
.\kurulum.ps1 -InstallImport     # install usbip-win2 (import side)   — needs reboot
.\kurulum.ps1 -InstallExport     # install usbipd-win (export side)
.\kurulum.ps1 -IncludeWireGuard  # also download the WireGuard client
```

Run the app once per role: the role is chosen in the UI or on the command line.
The connection code (`usbredir://IP:PORT/PIN`) is copied from the server window
and pasted on the client.

## Build

```powershell
dotnet publish src\Redirector.App\Redirector.App.csproj -c Release -p:PublishSingleFile=true
```

Single-file, self-contained win-x64; no extra runtime needed on the target.

## Screenshots

![Server window](docs/screenshots/server-window.png)

![Client window](docs/screenshots/client-window.png)

*Addresses, hostnames and certificate fingerprints are frosted (blurred) in
these captures for privacy; the UI is otherwise unmodified.*

## Licenses

USBReDirector has no NuGet dependencies. Bundled and downloaded third-party
components (usbip-win2, usbipd-win, WireGuard, .NET runtime) are listed with
their license texts and sources in
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
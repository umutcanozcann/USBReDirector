# Third-Party Notices

USBReDirector itself is written by HopeTech and contains **no NuGet package
references** (plain .NET BCL only). The components below are bundled, embedded,
or downloaded by the setup script. Their licenses and sources are listed here;
this file is distributed with every release.

## 1. usbip-win2 — BSD-2-Clause

- **What:** userspace USB/IP client binaries (`usbip.exe`, `libusbip.dll`,
  `resources.dll`), version 0.9.8.0.
- **How used:** copied into the build output (`usbip\`) and shipped inside the
  single-file executable.
- **Source:** https://github.com/vadimgrn/usbip-win2

Copyright (c) the usbip-win2 authors.

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are met:

1. Redistributions of source code must retain the above copyright notice,
   this list of conditions and the following disclaimer.
2. Redistributions in binary form must reproduce the above copyright notice,
   this list of conditions and the following disclaimer in the documentation
   and/or other materials provided with the distribution.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS"
AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE
IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE
ARE DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE
LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF
CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE
SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

## 2. usbipd-win 5.3.0 — GNU GPL v3

- **What:** Windows USB/IP server stack (`usbipd-win_5.3.0_x64.msi`,
  SHA-256 `1c984914aec944de19b64eff232421439629699f8138e3ddc29301175bc6d938`).
- **How used:** embedded in the client setup package only; installed as a
  separate, independent program via `msiexec` when missing. It is **not**
  linked into or combined with USBReDirector binaries.
- **Source / corresponding source:** `usbipd-win-5.3.0-source.zip`, attached to
  every USBReDirector release next to the installers (GitHub source archive of
  tag `v5.3.0`, commit `aa3db8b82c4cb5071fd31bc54211606c70886912`); upstream:
  https://github.com/dorssel/usbipd-win/tree/v5.3.0
- **License text:** `GPL-3.0.txt`, attached to every release; also
  https://www.gnu.org/licenses/gpl-3.0.txt

usbipd-win is distributed under the GNU General Public License, version 3.
It is provided AS IS, without warranty of any kind. The complete corresponding
machine-readable source is provided as described above.

## 3. WireGuard Windows client — MIT

- **What:** `wireguard-installer.exe`, downloaded on demand by
  `kurulum.ps1 -IncludeWireGuard` from
  https://download.wireguard.com/windows-client/wireguard-installer.exe
  (not bundled in any release artifact).
- **Used for:** encrypted tunnel between server and client.
- **Source:** https://git.zx2c4.com/wireguard-windows

Copyright (C) 2018-2026 WireGuard LLC. All Rights Reserved.

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in
all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO, THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
THE SOFTWARE.

## 4. .NET Runtime (Microsoft) — MIT

- **What:** the self-contained single-file publish bundles the .NET 9 runtime.
- **Source:** https://github.com/dotnet/runtime

Licensed under the MIT License, Copyright (c) .NET Foundation and
contributors. Full text: https://github.com/dotnet/runtime/blob/main/LICENSE.TXT

## 5. Fonts — Microsoft, referenced only

The UI requests **Segoe UI Variable** and **Segoe Fluent Icons**. These are
Microsoft system fonts referenced by name; no font files are redistributed.

## 6. Application icons

All icons (`usbredirector.ico`, `sunucu.ico`, `istemci.ico`, `tunel.ico`,
`upnp.ico`) are generated in-house by `tools/simge_uret.py`.
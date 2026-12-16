# Draft pull request for dorssel/usbipd-win

> Not submitted. Patch: `0001-vboxusb-get-device-high-speed.patch` (in this folder).
> Base: `master` at `1f6fdc831bc479b3e581923e39b7c7066bc01284` (2026-10-16). It applies with `git apply` there.
> Built on 2026-10-18 with .NET SDK 10.0.402: `dotnet build Usbipd -c Release -p:Platform=x64` and `-p:Platform=ARM64` gave 0 warnings and 0 errors, and `dotnet test --project UnitTests -p:Platform=x64` passed 3037/3037. **The patched usbipd.exe has not been run against hardware.** See "Testing" below.
> Fill in `#<issue>` once the issue from `ISSUE.md` is filed.

---

**Title:** Call SUPUSB_IOCTL_GET_DEVICE after claiming so VBoxUSB schedules high-speed isochronous transfers correctly

---

Fixes #<issue>. Likely fixes #1006.

### Problem

VBoxUSB determines whether a device is high-speed (`Rt.fIsHighSpeed`) only while handling `SUPUSB_IOCTL_GET_DEVICE` (`VBoxUsbRt.cpp`, `vboxUsbRtDispatchGetDevice()`). usbipd-win never issues that ioctl, so the flag stays `FALSE`.

For isochronous URBs, `vboxUsbRtUrbSend()` then takes the full-speed branch (`bcdUSB < 0x300 && !fIsHighSpeed`) and schedules the next URB `numIsoPkts` frames later instead of 1 frame later. With usbipd-win's 8-packet URBs, every USB 2.0 high-speed device gets 1/8 of its isochronous bandwidth.

VirtualBox does not have this problem because its host USB library calls `GET_DEVICE` on every VBoxUSB device during enumeration (`VBoxUsbLib-win.cpp`, `usbLibMonDevicesUpdate()`).

### Change

- `Usbipd/Interop/VBoxUsb.cs`: add `UsbSupGetDev`, mirroring `USBSUP_GETDEV { HVBOXUSBDEVUSR hDevice; }` from `usblib-win.h`. The `SUPUSB_IOCTL.GET_DEVICE` (0x603) code already existed but had no caller anywhere in the tree.
- `Usbipd/VBoxUsb.cs`: in `ClaimDeviceOnce()`, after `USB_CLAIM_DEVICE` succeeds, issue `GET_DEVICE` once. The driver requires input and output buffers of exactly `sizeof(USBSUP_GETDEV)`, so the same buffer is passed for both, following the existing `USB_CLAIM_DEVICE` idiom. The returned handle is not needed.

Doing this at claim time means the flag is set before the first URB is submitted.

**Error handling, for your call:** as written, a failing `GET_DEVICE` throws `Win32Exception` and the attach fails, like a failing `GET_VERSION` or `USB_CLAIM_DEVICE`. The reasoning is that a device whose speed cannot be queried would stream at the wrong rate anyway. If you prefer best effort, it can be wrapped in `try { … } catch (Win32Exception) { }` like `SetFriendlyName()`. Either way, with correctly sized buffers the handler itself only fails when the bus interface query fails (`VBoxUsbToolGetDeviceSpeed()`).

### Impact

- Only isochronous transfers of USB 2.0 high-speed devices change: they are now scheduled one URB per frame, as VirtualBox does.
- Bulk, interrupt and control transfers do not read the flag.
- Full-speed devices: `IsDeviceHighSpeed` returns `FALSE` for them, so they are unchanged.
- Devices operating at SuperSpeed (`bcdUSB >= 0x300`) already took the per-frame branch.

### Testing

Measured on usbipd-win 5.3.0 with VBoxUSB.sys 7.2.2.170484 and a USB 2.0 high-speed webcam (Chicony `04f2:b711`), over the LAN, with Linux `vhci-hcd` and Windows usbip-win2 clients. Details are in the issue.

I verified the ioctl itself, not this patch: the same `GET_DEVICE` call was issued from a separate process after usbipd-win 5.3.0 had claimed the device.

- usbmon: the completion interval of 32-packet ISO URBs went from a median of 31.95–32.03 ms to 4.00 ms.
- DirectShow (usbip-win2 client): every MJPG and YUY2 mode from 160×120 to 1280×720 went from 1–24 fps, mostly black frames, to 29.0–29.2 fps. YUY2 1280×720 reached 9.5 fps, the camera's own limit for that mode.

With the patched build:

- [x] `dotnet build` (x64 and ARM64) with no warnings; unit tests pass (3037/3037, x64).
- [ ] Attach a USB 2.0 high-speed webcam: ISO URB cadence is 1 per frame (usbmon on a Linux client, or fps at a high-bandwidth mode).
- [ ] Regression: a bulk device (USB flash drive) and a full-speed HID device still attach and work.

🤖 Generated with [Claude Code](https://claude.com/claude-code)

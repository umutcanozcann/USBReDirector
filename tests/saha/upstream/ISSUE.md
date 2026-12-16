# Draft issue for dorssel/usbipd-win

> Not submitted. Fill in the `<...>` placeholders before posting.
> Repository: https://github.com/dorssel/usbipd-win/issues/new

---

**Title:** Isochronous transfers of USB 2.0 high-speed devices run at 1/8 speed: `SUPUSB_IOCTL_GET_DEVICE` is never called, so VBoxUSB never sets `fIsHighSpeed`

---

### Summary

For every USB 2.0 high-speed device, usbipd-win delivers isochronous IN data at exactly 1/8 of the bus rate: one packet per 1 ms frame instead of one packet per 125 µs microframe. Webcams on USB 2.0 ports therefore only work at low bandwidth settings. Higher resolutions and all uncompressed formats produce black or corrupt frames.

The cause is a single missing ioctl, not user-mode round-trip overhead. VBoxUSB decides whether a device is high-speed only inside its `SUPUSB_IOCTL_GET_DEVICE` handler. usbipd-win never issues that ioctl, so the driver schedules the isochronous URBs of high-speed devices as if the devices were full-speed.

Calling `GET_DEVICE` once after `USB_CLAIM_DEVICE` fixes it. In my measurements one 32-packet URB took 32 ms before the call and 4.00 ms after it. A webcam that delivered black frames at 1 fps then streamed every MJPG/YUY2 mode at 29 fps.

This is very likely the root cause of #1006, and possibly of #658.

### Root cause (VirtualBox source, VBoxUSB)

1. `src/VBox/HostDrivers/VBoxUSB/win/dev/VBoxUsbRt.cpp`, `vboxUsbRtUrbSend()`: VBoxUSB schedules isochronous URBs itself (it sets `StartFrame` instead of using ASAP):

   ```c
   if (pDevExt->Rt.devdescr->bcdUSB < 0x300 && !pDevExt->Rt.fIsHighSpeed)
       pPipeInfo->NextScheduledFrame = iFrame + pUrbInfo->numIsoPkts;
   else
       pPipeInfo->NextScheduledFrame = iFrame + 1;
   ```

   With `fIsHighSpeed == FALSE`, each URB of N packets is followed by a gap of N frames. usbipd-win splits ISO requests into URBs of 8 packets (`AttachedEndpoint.cs`, "VBoxUSB only excepts up to 8 iso packets per ioctl"), so the next URB starts 8 ms later. On a high-speed device those 8 packets occupy only 1 ms of bus time, so throughput is 1/8.

2. `fIsHighSpeed` is written in exactly one place, `vboxUsbRtDispatchGetDevice()` (the `SUPUSB_IOCTL_GET_DEVICE` handler), via `VBoxUsbToolGetDeviceSpeed()` → `USB_BUS_INTERFACE_USBDI_V1.IsDeviceHighSpeed`. The source comment there reads: *"Even if we don't return it, we need to query the HS flag for later use."*

3. VirtualBox gets the flag set as a side effect: its host USB library calls `SUPUSB_IOCTL_GET_DEVICE` on every VBoxUSB device during enumeration (`src/VBox/HostDrivers/VBoxUSB/win/lib/VBoxUsbLib-win.cpp`, `usbLibMonDevicesUpdate()`).

4. usbipd-win issues `GET_VERSION`, `USB_CLAIM_DEVICE`, `SEND_URB`, `USB_SET_CONFIG`, `USB_SELECT_INTERFACE`, `USB_CLEAR_ENDPOINT` and `USB_ABORT_ENDPOINT`, but never `GET_DEVICE`. `SUPUSB_IOCTL.GET_DEVICE` (0x603) is defined in `Usbipd/Interop/VBoxUsb.cs` but has no caller. I grepped the full source tree of v4.3.0, v5.3.0 and master (1f6fdc8); the only other `GET_DEVICE` is the unrelated monitor ioctl (0x617) in `VBoxUsbMon.cs`.

The scheduling block is identical in VirtualBox v7.2.2 (the VBoxUSB.sys shipped with usbipd-win 5.3.0), v7.2.4 and VirtualBox `main`.

**Scope (from the source):** only isochronous transfers of devices with `bcdUSB < 0x300` that are actually high-speed are affected. Bulk, interrupt and control transfers do not read the flag. Full-speed devices are scheduled correctly, and devices operating at SuperSpeed (`bcdUSB >= 0x300`) are exempted by the `bcdUSB` check. A USB 3 device plugged into a USB 2 port runs at high speed with a `0x02xx` descriptor, so it is affected too.

### Why this is not user-mode overhead

The slowdown is quantized at exactly 8×, and it matches the full-speed branch above:

- The Linux client (uvcvideo) queues 5 ISO URBs of 32 packets each, i.e. 32 × 125 µs = 4 ms of bus time per URB.
- usbipd-win completed each URB after a median of **31.95–32.03 ms** (14 usbmon captures, different formats). That is 32 packets in 32 ms: 1 packet per ms.
- After one `GET_DEVICE` call on the same device, the median was **4.00 ms** (2 captures, alt settings up to 3×1020 bytes).
- In the failing modes the camera sets the UVC payload header ERR bit (header flags `0xcc/0xcd` instead of `0x8c/0x8d`) and most packets are header-only (12–14 bytes): its FIFO overflows because it is drained too slowly.

Round-trip overhead would produce variable completion times. It would not produce a constant 8-frame step.

### Environment

- Server: usbipd-win **5.3.0**, VBoxUSB.sys **7.2.2.170484** (as installed by usbipd-win), Windows `<Windows version / build>`, x64.
- Device: built-in laptop webcam, Chicony `04f2:b711`, `bcdUSB 0x0201`, high-speed. Video streaming interface 1, ISO IN endpoint `0x81`. Alt settings range from 1×128 bytes up to 3×1020 bytes (high-bandwidth, `bInterval 1`). MJPG and YUY2, 160×120 to 1280×720, 30 fps.
- The same camera works at all resolutions locally (Windows Camera app on the server).
- Clients, both on the same LAN as the server (no tunnel):
  - Linux `vhci-hcd` + `uvcvideo` (WSL2 kernel 6.18.33.2), with usbmon captures.
  - Windows usbip-win2 0.9.8.0, DirectShow capture.
- Both clients failed at the same bandwidth threshold before the fix, so the client side is not the cause.

### Results (Windows client, DirectShow, 6 s per mode, same LAN)

"After" was measured with `GET_DEVICE` issued once, right after the device was bound to VBoxUSB, from a separate process (see "How the fix was verified").

| Mode | Before (usbipd-win 5.3.0 as is) | After `GET_DEVICE` |
|---|---|---|
| MJPG 160×120 | 23.6 fps | 29.2 fps |
| MJPG 176×144 | 22.7 fps | 29.1 fps |
| MJPG 320×240 | 22.6 fps | 29.1 fps |
| MJPG 352×288 | 2.1 fps | 29.1 fps |
| MJPG 640×360 | 1.0 fps, black | 29.1 fps |
| MJPG 640×480 | 1.0 fps, black | 29.1 fps |
| MJPG 1280×720 | 1.0 fps, black | 29.1 fps |
| YUY2 160×120 | 1.0 fps, corrupt (vertical stripes) | 29.1 fps |
| YUY2 176×144 … 640×480 (5 modes) | 1.0 fps, black | 29.0–29.2 fps |
| YUY2 1280×720 | 1.0 fps, black | 9.5 fps (the camera's own limit: it reports a 100 ms frame interval for this mode) |

"Black" means the mean luma of the captured frame was 0–2. The "after" frames were inspected visually and show the real scene, including MJPG 1280×720 and YUY2 1280×720.

With the Linux client, frames started arriving after the fix (URB cadence 4.00 ms). However, many frames were still flagged with errors there. I did not investigate this further. The Windows client shows clean full-rate streaming over the same LAN.

### How the fix was verified

I did **not** build a patched usbipd-win. Instead, the identical ioctl was issued from a separate process while usbipd-win 5.3.0 owned the device:

- Open the VBoxUSB device interface (`GUID_CLASS_VBOXUSB`).
- Call `DeviceIoControl(SUPUSB_IOCTL_GET_DEVICE = 0x22980C)` with an 8-byte `USBSUP_GETDEV` as input and output.

The driver explicitly allows this request for non-owners (`/* don't check for owner since this request is allowed for non-owners as well */`), and it worked from a non-elevated process. The flag lives in the device extension, so it persists for the device's lifetime on VBoxUSB. It must be set again after the device re-binds to VBoxUSB.

A one-off call (PowerShell) produced the usbmon before/after numbers. The DirectShow "after" column was measured with a small client-side watcher that issues the call whenever a device appears on the VBoxUSB interface. The camera was detached and re-attached for that run.

### Proposed fix

Issue `SUPUSB_IOCTL_GET_DEVICE` once in `VBoxUsb.ClaimDeviceOnce()`, right after `USB_CLAIM_DEVICE` succeeds and before any URB is submitted. This is about 10 lines. PR: `<link once opened>`.

### Related

- #1006: webcam fails at ≥ 1280×720 on a USB 2.0 port, works on a Linux server. Same symptom; the explanation above should apply.
- #658: high-resolution webcam, `VIDIOC_DQBUF` "Resource temporarily unavailable". Possibly the same cause (not verified).

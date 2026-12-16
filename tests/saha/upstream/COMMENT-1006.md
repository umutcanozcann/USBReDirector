# Draft comment for dorssel/usbipd-win#1006

> Not submitted. Post after the issue (`ISSUE.md`) is filed and replace `#<issue>` / `#<pr>`.
> https://github.com/dorssel/usbipd-win/issues/1006

---

I ran into the same symptom with a built-in USB 2.0 webcam (Chicony `04f2:b711`) on usbipd-win 5.3.0. I think it has a specific cause in how VBoxUSB schedules isochronous transfers, rather than general round-trip overhead.

VBoxUSB only queries whether a device is high-speed while handling `SUPUSB_IOCTL_GET_DEVICE`, and usbipd-win never calls that ioctl. VBoxUSB therefore schedules the isochronous URBs of every USB 2.0 high-speed device as if it were full-speed: usbipd-win's 8-packet URBs are scheduled 8 frames (8 ms) apart instead of 1 frame apart. The camera gets 1/8 of its isochronous bandwidth. Low-bandwidth MJPG modes still fit; higher resolutions and uncompressed formats overflow the camera's buffer and arrive black. That matches what you describe, including that the same camera works with a Linux server. The ioctl is not called anywhere in 4.3.0 either (the version you used).

Measured over the LAN, on the same device, before and after issuing that one ioctl:

- A 32-packet ISO URB completed every **32 ms** before and every **4.00 ms** after (usbmon on a Linux client).
- With a usbip-win2 client, MJPG 640×480 / 1280×720 and YUY2 160×120 … 640×480 went from black frames at 1 fps to **29 fps**.

Details and source references are in #<issue>, and a fix (one `GET_DEVICE` call after the device is claimed) is in #<pr>.

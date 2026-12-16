# Linux vhci-hcd'ye usbip kullanici araci olmadan baglanir: OP_REQ_IMPORT + sysfs attach
import socket, struct, sys, os
host, busid = sys.argv[1], sys.argv[2]; port_tcp = int(sys.argv[3]) if len(sys.argv) > 3 else 3240
s = socket.create_connection((host, port_tcp), timeout=10)
s.sendall(struct.pack(">HHI", 0x0111, 0x8003, 0) + busid.encode().ljust(32, b"\0"))
def rd(n):
    b = b""
    while len(b) < n:
        c = s.recv(n - len(b))
        if not c: raise SystemExit("baglanti kapandi")
        b += c
    return b
ver, code, st = struct.unpack(">HHI", rd(8))
print("yanit", hex(ver), hex(code), "status", st)
if st != 0: raise SystemExit("import reddedildi")
d = rd(312)
path = d[:256].split(b"\0")[0].decode(); bid = d[256:288].split(b"\0")[0].decode()
busnum, devnum, speed, vid, pid, bcd = struct.unpack(">IIIHHH", d[288:306])
print("cihaz", path, bid, "busnum", busnum, "devnum", devnum, "speed", speed, f"{vid:04x}:{pid:04x}")
base = "/sys/devices/platform/vhci_hcd.0"
hub = "ss" if speed >= 5 else "hs"
port = None
for line in open(base + "/status").read().splitlines()[1:]:
    f = line.split()
    if f[0] == hub and f[2] == "004":  # VDEV_ST_NULL
        port = int(f[1]); break
if port is None: raise SystemExit("bos port yok")
s.settimeout(None)
with open(base + "/attach", "w") as a:
    a.write(f"{port} {s.fileno()} {(busnum << 16) | devnum} {speed}")
print("baglandi port", port)

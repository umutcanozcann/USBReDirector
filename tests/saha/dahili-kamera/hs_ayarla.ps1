# VBoxUSB'ye bagli her aygitta SUPUSB_IOCTL_GET_DEVICE cagirir; surucu bu cagrida fIsHighSpeed bayragini doldurur.
# usbipd-win 5.3.0 bu cagriyi yapmadigi icin USB 2.0 yuksek hizli aygitlarda ISO 1/8 hizla zamanlaniyor.
param([string]$Filtre = "")
Add-Type -TypeDefinition @"
using System; using System.Runtime.InteropServices; using System.Collections.Generic;
public static class VBoxHs {
  [DllImport("cfgmgr32.dll", CharSet=CharSet.Unicode)] static extern int CM_Get_Device_Interface_List_SizeW(out int len, ref Guid g, string id, int flags);
  [DllImport("cfgmgr32.dll", CharSet=CharSet.Unicode)] static extern int CM_Get_Device_Interface_ListW(ref Guid g, string id, char[] buf, int len, int flags);
  [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)] static extern IntPtr CreateFileW(string n, uint acc, uint share, IntPtr sa, uint disp, uint fl, IntPtr t);
  [DllImport("kernel32.dll", SetLastError=true)] static extern bool DeviceIoControl(IntPtr h, uint code, byte[] inb, int inl, byte[] outb, int outl, out int ret, IntPtr ov);
  [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
  public static string[] Liste() {
    Guid g = new Guid("00873fdf-cafe-80ee-aa5e-00c04fb1720b"); int len;
    if (CM_Get_Device_Interface_List_SizeW(out len, ref g, null, 0) != 0 || len <= 1) return new string[0];
    char[] b = new char[len]; if (CM_Get_Device_Interface_ListW(ref g, null, b, len, 0) != 0) return new string[0];
    return new string(b).Split(new char[]{'\0'}, StringSplitOptions.RemoveEmptyEntries);
  }
  public static string GetDevice(string yol) {
    IntPtr h = CreateFileW(yol, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
    if (h == new IntPtr(-1)) return "CreateFile hata " + Marshal.GetLastWin32Error();
    try {
      byte[] io = new byte[8]; int ret;
      bool ok = DeviceIoControl(h, 0x22980C, io, 8, io, 8, out ret, IntPtr.Zero);
      return ok ? ("GET_DEVICE tamam, hDevice=0x" + BitConverter.ToUInt64(io, 0).ToString("x")) : ("GET_DEVICE hata " + Marshal.GetLastWin32Error());
    } finally { CloseHandle(h); }
  }
}
"@
$l = [VBoxHs]::Liste() | ? { $_ -match $Filtre }
if (!$l) { "VBoxUSB'ye bagli aygit yok"; exit 1 }
foreach ($y in $l) { "{0}  ->  {1}" -f $y, [VBoxHs]::GetDevice($y) }

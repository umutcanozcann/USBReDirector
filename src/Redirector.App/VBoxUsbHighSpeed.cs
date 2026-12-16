using System.Runtime.InteropServices;

namespace Redirector.App;

/// <summary>
/// usbipd-win 5.3.0 düzeltmesi: USB 2.0 yüksek hızlı (High Speed) aygıtlarda isochronous akışın tam hızda gitmesi.
/// <para>
/// VBoxUSB.sys, aygıtın yüksek hızlı olduğunu (<c>fIsHighSpeed</c>) yalnız istemci <c>SUPUSB_IOCTL_GET_DEVICE</c>
/// çağırdığında sorgular. VirtualBox bu çağrıyı yapar, usbipd-win yapmaz. Bayrak sıfır kalınca sürücü ISO isteklerini
/// tam hızlı aygıt gibi zamanlar: her 8 paketlik isteği 8 çerçeve (8 ms) sonraya koyar. Akış gereken hızın 1/8'ine
/// düşer; web kameraları siyah/bozuk kare verir (tests/saha/SAHA-TEST.md, "Dahili kamera").
/// </para>
/// <para>
/// Çağrı sahip olmayanlara açıktır ve yönetici yetkisi istemez. Bayrak aygıt her VBoxUSB'ye bağlandığında sıfırlanır,
/// bu yüzden her yeni VBoxUSB arayüzünde yeniden yapılır: Windows bildirimiyle hemen, ayrıca yoklamayla (<see cref="Apply"/>).
/// Bayrak yalnız ISO zamanlamasını etkiler; bulk/interrupt/control aktarımları ve tam hızlı aygıtlar değişmez.
/// </para>
/// </summary>
public sealed class VBoxUsbHighSpeed : IDisposable
{
    /// <summary>VBoxUSB aygıt arayüzü (usblib-win.h GUID_CLASS_VBOXUSB).</summary>
    static readonly Guid VBoxUsbInterface = new("00873fdf-cafe-80ee-aa5e-00c04fb1720b");
    /// <summary>CTL_CODE(FILE_DEVICE_UNKNOWN, 0x603, METHOD_BUFFERED, FILE_WRITE_ACCESS)</summary>
    const uint SUPUSB_IOCTL_GET_DEVICE = 0x22980C;

    readonly Action<string> _log;
    readonly object _lock = new();
    readonly HashSet<string> _applied = new(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> _failed = new(StringComparer.OrdinalIgnoreCase);   // hata her aygıt için bir kez yazılır
    readonly CmNotifyCallback _callback;   // GC'den korunur: yerel kod bu temsilciyi çağırır
    IntPtr _notify;

    public VBoxUsbHighSpeed(Action<string> log)
    {
        _log = log;
        _callback = OnNotify;
        var filter = new CM_NOTIFY_FILTER { cbSize = (uint)Marshal.SizeOf<CM_NOTIFY_FILTER>(), FilterType = 0 /* DEVICEINTERFACE */, ClassGuid = VBoxUsbInterface };
        var cr = CM_Register_Notification(ref filter, IntPtr.Zero, _callback, out _notify);
        if (cr != 0) { _notify = IntPtr.Zero; _log($"High-speed fix: device notifications unavailable (CONFIGRET {cr}), polling only"); }
        Apply();
    }

    /// <summary>
    /// Şu an VBoxUSB'ye bağlı her aygıtta GET_DEVICE çağırır. Daha önce düzeltilmiş ve hâlâ bağlı olan aygıtları atlar;
    /// ayrılan aygıt listeden düşer, yeniden bağlandığında yeniden düzeltilir.
    /// </summary>
    public void Apply()
    {
        var present = InterfacePaths();
        lock (_lock)
        {
            _applied.IntersectWith(present); _failed.IntersectWith(present);
            foreach (var path in present)
            {
                if (_applied.Contains(path)) continue;
                var error = GetDevice(path);
                if (error is null) { _applied.Add(path); _failed.Remove(path); _log($"High-speed fix applied: {Describe(path)}"); }
                else if (_failed.Add(path)) _log($"High-speed fix failed for {Describe(path)}: {error} (retrying)");
            }
        }
    }

    uint OnNotify(IntPtr hNotify, IntPtr context, uint action, IntPtr eventData, uint eventDataSize)
    {
        // CM_NOTIFY_ACTION_DEVICEINTERFACEARRIVAL: aygıt VBoxUSB'ye yeni bağlandı. Çağrıyı geri çağırma iş parçacığında yapma.
        if (action == 0) ThreadPool.QueueUserWorkItem(_ => { try { Apply(); } catch (Exception e) { _log("High-speed fix: " + e.Message); } });
        return 0;
    }

    /// <summary>Hata yoksa null.</summary>
    static string? GetDevice(string path)
    {
        using var h = CreateFileW(path, 0xC0000000 /* GENERIC_READ|WRITE */, 3 /* FILE_SHARE_READ|WRITE */, IntPtr.Zero, 3 /* OPEN_EXISTING */, 0, IntPtr.Zero);
        if (h.IsInvalid) return $"open error {Marshal.GetLastWin32Error()}";
        var io = new byte[8];   // USBSUP_GETDEV { HVBOXUSBDEVUSR hDevice; }
        return DeviceIoControl(h, SUPUSB_IOCTL_GET_DEVICE, io, io.Length, io, io.Length, out _, IntPtr.Zero)
            ? null : $"GET_DEVICE error {Marshal.GetLastWin32Error()}";
    }

    static string[] InterfacePaths()
    {
        var guid = VBoxUsbInterface;
        if (CM_Get_Device_Interface_List_SizeW(out var len, ref guid, null, 0) != 0 || len <= 1) return [];
        var buffer = new char[len];
        if (CM_Get_Device_Interface_ListW(ref guid, null, buffer, len, 0) != 0) return [];
        return new string(buffer).Split('\0', StringSplitOptions.RemoveEmptyEntries);
    }

    /// <summary>\\?\USB#Vid_80EE&amp;Pid_CAFE#SERI#{guid} → "seri SERI" (VBoxUSB aygıtı kendi VID/PID'iyle görünür).</summary>
    static string Describe(string path)
    {
        var parts = path.Split('#');
        return parts.Length >= 3 ? $"serial {parts[2]}" : path;
    }

    public void Dispose()
    {
        if (_notify != IntPtr.Zero) { CM_Unregister_Notification(_notify); _notify = IntPtr.Zero; }
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    delegate uint CmNotifyCallback(IntPtr hNotify, IntPtr context, uint action, IntPtr eventData, uint eventDataSize);

    /// <summary>CM_NOTIFY_FILTER, DeviceInterface birliği (birliğin en büyük üyesi InstanceId[200] → 416 bayt).</summary>
    [StructLayout(LayoutKind.Sequential, Size = 416)]
    struct CM_NOTIFY_FILTER
    {
        public uint cbSize, Flags, FilterType, Reserved;
        public Guid ClassGuid;
    }

    [DllImport("cfgmgr32.dll")] static extern uint CM_Register_Notification(ref CM_NOTIFY_FILTER filter, IntPtr context, CmNotifyCallback callback, out IntPtr notifyContext);
    [DllImport("cfgmgr32.dll")] static extern uint CM_Unregister_Notification(IntPtr notifyContext);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern uint CM_Get_Device_Interface_List_SizeW(out int len, ref Guid guid, string? deviceId, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern uint CM_Get_Device_Interface_ListW(ref Guid guid, string? deviceId, char[] buffer, int len, uint flags);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr sa, uint disposition, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool DeviceIoControl(Microsoft.Win32.SafeHandles.SafeFileHandle h, uint code, byte[] inBuf, int inLen, byte[] outBuf, int outLen, out int returned, IntPtr overlapped);
}

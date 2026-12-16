using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;

namespace Redirector.App;

/// <summary>
/// Kurulum kipi. Kurulum dosyası programın kendisidir (tek dosya, .NET içinde): sonuna eklenmiş paket bilgisi rolü ve istemci
/// için sunucunun bağlantı kodunu taşır. Çift tıklanınca soru sormadan kurar:
/// 1. Çalışan kopyayı düzgünce kapatır (--kapat olayı).
/// 2. İstemci: usbipd-win yoksa gömülü MSI'ı kurar. Yalnız bu adım yönetici onayı (UAC) ister; geri kalan her şey kullanıcı
///    adına, yetkisiz yapılır. Böylece başka bir yönetici hesabıyla onay verilse de dosyalar, ayarlar ve otomatik başlatma
///    oturumdaki kullanıcıya yazılır ve program yetkisiz çalışır.
/// 3. Programı %LOCALAPPDATA%\Programs\USBReDirector'a kopyalar (ayar ve sertifika programın yanında tutulduğu için klasör
///    kullanıcıya yazılabilir olmalı). Sunucu: usbip-win2 istemci araçlarını usbip\ altına çıkarır.
/// 4. usbredirector.json'da yalnız rolü, (istemci) sunucu adresi / parmak izini ve (sunucu, gerekirse) tünelin yerel portunu
///    yazar; onaylı istemciler, sertifikalar ve diğer ayarlar korunur.
/// 5. Oturum açılışında gizli başlatma (HKCU Run, --gizli), Başlat menüsü kısayolu, "Uygulamalar" listesinde kaldırma kaydı.
/// 6. Programı başlatır.
/// Paket bilgisi: [JSON (UTF-8)][uzunluk, 4 bayt LE][Magic]. Kurulan kopyaya bu ek yazılmaz.
/// </summary>
static class Setup
{
    const string Magic = "USBRDKUR1";
    const string AppKey = "USBReDirector";
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + AppKey;
    public const string UsbipdExe = @"C:\Program Files\usbipd-win\usbipd.exe";
    const string UsbipdMsiResource = "usbipd-win.msi";

    public sealed record Package(string Rol, string? Sunucu = null, string? SunucuPin = null);

    public static string DefaultInstallDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", AppKey);
    static string StartMenuLink => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppKey + ".lnk");
    static string DesktopLink => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), AppKey + ".lnk");

    public static bool RunningFromInstallDir(string? target) =>
        string.Equals(Path.GetFullPath(AppContext.BaseDirectory).TrimEnd('\\'), Path.GetFullPath(target ?? DefaultInstallDir).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

    // --- Paket bilgisi ---------------------------------------------------------------------------------------------

    /// <summary>exe'nin sonundaki paket bilgisi; yoksa null. Dönen uzunluk, ek çıkarılınca kalan program boyutudur.</summary>
    static (Package? Package, long ProgramLength) ReadTrailer(string path)
    {
        using var f = File.OpenRead(path);
        var tail = Magic.Length + 4;
        if (f.Length < tail) return (null, f.Length);
        var buf = new byte[tail];
        f.Seek(-tail, SeekOrigin.End); f.ReadExactly(buf);
        if (Encoding.ASCII.GetString(buf, 4, Magic.Length) != Magic) return (null, f.Length);
        var len = BitConverter.ToInt32(buf, 0);
        if (len <= 0 || len > 64 * 1024 || len + tail > f.Length) return (null, f.Length);
        var json = new byte[len];
        f.Seek(-(tail + len), SeekOrigin.End); f.ReadExactly(json);
        try { return (JsonSerializer.Deserialize<Package>(json), f.Length - tail - len); }
        catch (JsonException) { return (null, f.Length); }
    }

    public static Package? ReadPackage(string? exe)
    {
        if (exe is null) return null;
        try { return ReadTrailer(exe).Package; } catch (IOException) { return null; }
    }

    /// <summary>
    /// --paketle: bu exe'den (tek dosya yayını) paket bilgisi gömülü bir kurulum dosyası üretir. İstemci paketi bağlantı kodu
    /// (usbredir://IP:PORT/PARMAKİZİ) ile üretilirse kurulum soru sormaz; kod verilmezse istemci paketi de üretilir ve
    /// bağlantı kodu ilk açılışta yapıştırılır (herkesin kendi sunucusu olan herkese açık kurulumlar için).
    /// </summary>
    public static int Stamp(string? output, string? rol, string? code)
    {
        try
        {
            var self = Environment.ProcessPath ?? throw new InvalidOperationException("program path unknown");
            if (File.Exists(Path.Combine(AppContext.BaseDirectory, "USBReDirector.dll")))
                throw new InvalidOperationException("this is not a single-file build (publish with tools\\paket_olustur.ps1)");
            if (string.IsNullOrWhiteSpace(output)) throw new ArgumentException("--paketle <output.exe> is required");
            if (rol is not ("sunucu" or "istemci")) throw new ArgumentException("--rol sunucu|istemci is required");
            Package p;
            if (rol == "istemci" && code is not null)
            {
                if (!ConnectionCode.TryParse(code, out var hp, out var pin) || pin is null)
                    throw new ArgumentException("the client package needs --kod usbredir://IP:PORT/FINGERPRINT (copy it in the server window)");
                p = new Package(rol, hp, pin);
            }
            else p = new Package(rol);
            var (_, programLength) = ReadTrailer(self);
            var json = JsonSerializer.SerializeToUtf8Bytes(p);
            using (var src = File.OpenRead(self))
            using (var dst = File.Create(output))
            {
                CopyBytes(src, dst, programLength);
                dst.Write(json); dst.Write(BitConverter.GetBytes(json.Length)); dst.Write(Encoding.ASCII.GetBytes(Magic));
            }
            Console.WriteLine($"{output}: {rol}" + (p.Sunucu is null ? "" : $", server {p.Sunucu}, fingerprint {p.SunucuPin![..12]}…"));
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine("--paketle: " + e.Message); return 2; }
    }

    static void CopyBytes(Stream src, Stream dst, long count)
    {
        var buf = new byte[1 << 20];
        while (count > 0)
        {
            var n = src.Read(buf, 0, (int)Math.Min(buf.Length, count));
            if (n <= 0) throw new EndOfStreamException();
            dst.Write(buf, 0, n); count -= n;
        }
    }

    // --- Kurulum ---------------------------------------------------------------------------------------------------

    public static int Install(Package? package, string? target)
    {
        using var form = new SetupForm(package, Path.GetFullPath(target ?? DefaultInstallDir));
        Application.Run(form);
        return form.ExitCode;
    }

    /// <summary>
    /// Aynı oturumda bu klasördeki exe'den çalışan USBReDirector'ı düzgün kapatır (cihazlar ayrılır, UPnP eşlemesi silinir).
    /// Başka klasörden çalışan öteki rolün kopyasına dokunulmaz; kapanış sinyali yalnız bu role (ve eski sürümlere) gider.
    /// </summary>
    static bool CloseRunning(string exe, string? rol, TimeSpan timeout)
    {
        var me = Environment.ProcessId; var session = Process.GetCurrentProcess().SessionId;
        static string? PathOf(Process p) { try { return p.MainModule?.FileName; } catch (Exception e) when (e is Win32Exception or InvalidOperationException) { return null; } }
        Process[] Running() => Process.GetProcessesByName(AppKey)
            .Where(p => p.Id != me && p.SessionId == session && string.Equals(PathOf(p), exe, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (Running().Length == 0) return true;
        Program.SignalQuit(rol is "sunucu" or "istemci" ? rol : null);
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < timeout) { if (Running().Length == 0) return true; Thread.Sleep(500); }
        return false;
    }

    sealed class SetupForm : Form
    {
        readonly Package? _pkg;
        readonly string _dir;
        readonly List<(string Title, Label Label)> _steps = [];
        readonly Label _detail;
        readonly FluentButton _close;
        public int ExitCode { get; private set; } = 1;
        string Rol => _pkg?.Rol ?? "";

        public SetupForm(Package? pkg, string dir)
        {
            _pkg = pkg; _dir = dir;
            Text = "USBReDirector — setup"; Size = new Size(620, 470); StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = true;
            BackColor = Theme.Background; ForeColor = Theme.Text; Font = Theme.Ui(10); AutoScaleMode = AutoScaleMode.Dpi;
            using (var s = typeof(Setup).Assembly.GetManifestResourceStream(Rol == "sunucu" ? "sunucu.ico" : Rol == "istemci" ? "istemci.ico" : "usbredirector.ico"))
                if (s is not null) Icon = new Icon(s);

            var role = Rol switch { "istemci" => "client — USB devices plug into this PC", "sunucu" => "server — USB devices open on this PC", _ => "role is chosen on first start" };
            Controls.Add(new Label { Text = "Installing USBReDirector", Font = Theme.Display(15), AutoSize = true, Location = new Point(24, 18) });
            Controls.Add(new Label { Text = $"This PC: {role}", ForeColor = Theme.Muted, AutoSize = true, Location = new Point(26, 56) });
            var titles = new List<string> { "Close the running copy" };
            if (Rol == "istemci") titles.Add("USB sharing service (usbipd-win)");
            titles.AddRange(["Copy the program", Rol == "istemci" && pkg?.Sunucu is not null ? $"Server address: {pkg.Sunucu}" : "Settings", "Start with Windows", "Start USBReDirector"]);
            var y = 94;
            foreach (var t in titles)
            {
                var l = new Label { Text = "    " + t, AutoSize = false, Size = new Size(560, 26), Location = new Point(24, y), ForeColor = Theme.Muted };
                _steps.Add((t, l)); Controls.Add(l); y += 30;
            }
            _detail = new Label { AutoSize = false, Size = new Size(560, 96), Location = new Point(24, y + 8), ForeColor = Theme.Text };
            Controls.Add(_detail);
            _close = Theme.MakeButton("Close", Theme.Accent, 110); _close.Location = new Point(474, 380); _close.Enabled = false;
            _close.Click += (_, _) => Close();
            Controls.Add(_close);
            Shown += async (_, _) => await Task.Run(Run);
        }

        void Ui(Action a) { if (IsHandleCreated) BeginInvoke(a); }
        void Step(int i, string state, Color color, string? suffix = null) => Ui(() =>
        {
            _steps[i].Label.Text = $"{state}  {_steps[i].Title}" + (suffix is null ? "" : $" — {suffix}");
            _steps[i].Label.ForeColor = color;
        });

        void Run()
        {
            var notes = new List<string>();
            var i = 0;
            try
            {
                Step(i, "→", Theme.Accent);
                // Klasördeki kopya hangi rolle çalışıyorsa ona sinyal (rol değiştiren kurulumda da kapanır)
                var runningRol = AppConfig.LoadFrom(Path.Combine(_dir, "usbredirector.json")).Rol;
                if (!CloseRunning(Path.Combine(_dir, AppKey + ".exe"), runningRol, TimeSpan.FromSeconds(30)))
                    throw new SetupError("USBReDirector is still running. Exit it from the tray icon (Exit), then run setup again.");
                Step(i++, "✓", Theme.Green);

                if (Rol == "istemci")
                {
                    Step(i, "→", Theme.Accent);
                    if (File.Exists(UsbipdExe)) Step(i++, "✓", Theme.Green, "already installed");
                    else
                    {
                        Ui(() => _detail.Text = "Windows asks for administrator permission once: it is needed only to install usbipd-win.");
                        var restart = InstallUsbipd();
                        if (restart) notes.Add("usbipd-win asks for a restart; restart Windows before plugging in a USB device.");
                        Ui(() => _detail.Text = "");
                        Step(i++, "✓", Theme.Green, "installed");
                    }
                }

                Step(i, "→", Theme.Accent);
                var exe = CopyProgram();
                Step(i++, "✓", Theme.Green, _dir);

                Step(i, "→", Theme.Accent);
                var localPort = WriteSettings();
                Step(i++, "✓", Theme.Green, localPort is null ? null : $"local USB/IP port {localPort}");

                Step(i, "→", Theme.Accent);
                Register(exe);
                Step(i++, "✓", Theme.Green);

                if (Rol == "sunucu" && Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\usbip2_ude") is null)
                    notes.Add("usbip-win2 drivers are not installed. Install them from https://github.com/vadimgrn/usbip-win2/releases and restart Windows; USB devices can't open on this PC until then.");

                Step(i, "→", Theme.Accent);
                Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = _dir, UseShellExecute = true });
                Step(i++, "✓", Theme.Green);

                ExitCode = 0;
                var done = Rol == "istemci"
                    ? "Done. USBReDirector is running and connects to the server by itself; it starts with Windows from now on.\nOn the first connection the server PC must allow this PC (\"Allow\")."
                    : "Done. USBReDirector is running; it starts with Windows from now on."
                      + (localPort is null ? "" : $"\nLocal USB/IP port: {localPort} (127.0.0.1).");
                Finish(string.Join("\n", notes.Prepend(done)), notes.Count == 0);
            }
            catch (Exception e)
            {
                Step(i, "✗", Theme.Red);
                Finish("Setup did not finish: " + (e is SetupError ? e.Message : e.GetType().Name + ": " + e.Message), false);
            }
        }

        void Finish(string text, bool autoClose) => Ui(async () =>
        {
            _detail.Text = text; _detail.ForeColor = ExitCode == 0 ? Theme.Text : Theme.Red;
            _close.Enabled = true;
            if (!autoClose) return;
            for (var s = 10; s > 0 && !IsDisposed; s--) { _close.Text = $"Close ({s})"; await Task.Delay(1000); }
            if (!IsDisposed) Close();
        });

        /// <summary>Gömülü usbipd-win MSI'ını yönetici onayıyla sessiz kurar. true: Windows yeniden başlatma istiyor.</summary>
        static bool InstallUsbipd()
        {
            var tmp = Path.Combine(Path.GetTempPath(), "USBReDirector-setup"); Directory.CreateDirectory(tmp);
            var msi = Path.Combine(tmp, "usbipd-win_5.3.0_x64.msi");
            using (var r = typeof(Setup).Assembly.GetManifestResourceStream(UsbipdMsiResource) ?? throw new SetupError("usbipd-win is missing from this setup file."))
            using (var f = File.Create(msi)) r.CopyTo(f);
            Process p;
            try { p = Process.Start(new ProcessStartInfo("msiexec.exe", $"/i \"{msi}\" /qn /norestart") { UseShellExecute = true, Verb = "runas" })!; }
            catch (Win32Exception e) when (e.NativeErrorCode == 1223)
            { throw new SetupError("administrator permission was declined, so usbipd-win was not installed. Run setup again and select \"Yes\"."); }
            p.WaitForExit();
            try { File.Delete(msi); } catch (IOException) { }
            if (p.ExitCode is not (0 or 3010)) throw new SetupError($"usbipd-win setup failed (msiexec exit code {p.ExitCode}).");
            if (!File.Exists(UsbipdExe)) throw new SetupError("usbipd-win setup finished but usbipd.exe was not found.");
            return p.ExitCode == 3010;
        }

        string CopyProgram()
        {
            Directory.CreateDirectory(_dir);
            var self = Environment.ProcessPath!;
            var exe = Path.Combine(_dir, AppKey + ".exe");
            if (!string.Equals(Path.GetFullPath(self), exe, StringComparison.OrdinalIgnoreCase))
            {
                var (_, length) = ReadTrailer(self);
                var tmp = exe + ".new";
                using (var src = File.OpenRead(self)) using (var dst = File.Create(tmp)) CopyBytes(src, dst, length);
                for (var n = 0; ; n++)
                {
                    try { File.Move(tmp, exe, overwrite: true); break; }
                    catch (Exception e) when (n < 10 && e is IOException or UnauthorizedAccessException) { Thread.Sleep(1000); } // kapanan kopya dosyayı bırakıyor
                }
            }
            if (Rol == "sunucu")
            {
                // usbip-win2 istemci araçları (BSD-2): sunucu rolü cihazı bunlarla bağlar
                var asm = typeof(Setup).Assembly;
                Directory.CreateDirectory(Path.Combine(_dir, "usbip"));
                foreach (var name in asm.GetManifestResourceNames().Where(n => n.StartsWith("usbip/")))
                {
                    using var r = asm.GetManifestResourceStream(name)!;
                    using var f = File.Create(Path.Combine(_dir, "usbip", name["usbip/".Length..]));
                    r.CopyTo(f);
                }
            }
            return exe;
        }

        /// <summary>Ayarları yazar; sunucu rolünde tünelin yerel portunu döndürür (istemcide null).</summary>
        int? WriteSettings()
        {
            var path = Path.Combine(_dir, "usbredirector.json");
            var cfg = AppConfig.LoadFrom(path);
            if (Rol is "sunucu" or "istemci") cfg.Rol = Rol;
            if (Rol == "istemci" && _pkg?.Sunucu is not null) { cfg.Istemci.Sunucu = _pkg.Sunucu; cfg.Istemci.SunucuPin = _pkg.SunucuPin!; }
            int? port = null;
            if (Rol == "sunucu")
            {
                // Varsayılan 127.0.0.1:3240, aynı bilgisayardaki usbipd-win servisiyle ([::]:3240) çakışır. İlk kurulumda
                // (dosyada Yerel yok) 3241'den başlayan boş port seçilir; güncellemede elle/önceden yazılmış Yerel kullanılabiliyorsa korunur,
                // başka bir program tutuyorsa sonraki boş porta taşınır. Çalışan kopya bu adımdan önce kapatıldığı için
                // portu tutan dinleyici kendimiz değiliz.
                var explicitYerel = HasExplicitYerel(path);
                port = IPEndPoint.TryParse(cfg.Sunucu.Yerel, out var ep) ? ep.Port : 0;
                if (!explicitYerel || port == 0 || PortTaken(port.Value))
                {
                    port = FreeLocalPort(3241);
                    cfg.Sunucu.Yerel = $"127.0.0.1:{port}";
                }
            }
            cfg.SaveTo(path);
            return port;
        }

        static bool HasExplicitYerel(string path)
        {
            if (!File.Exists(path)) return false;
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(path));
                return doc.RootElement.ValueKind == JsonValueKind.Object
                    && doc.RootElement.TryGetProperty("Sunucu", out var s) && s.ValueKind == JsonValueKind.Object
                    && s.TryGetProperty("Yerel", out var y) && y.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(y.GetString());
            }
            catch (JsonException) { return false; }
        }

        /// <summary>
        /// Portu dinleyen herhangi bir TCP soketi var mı (adresten bağımsız: usbipd-win [::] üzerinde dinler). usbipd-win kuruluysa
        /// servisi o an dursa da 3240 dolu sayılır.
        /// </summary>
        static bool PortTaken(int port) =>
            (port == 3240 && File.Exists(UsbipdExe))
            || IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(l => l.Port == port);

        static int FreeLocalPort(int first)
        {
            for (var p = first; p < first + 100; p++) if (!PortTaken(p)) return p;
            throw new SetupError($"no free local port found in {first}–{first + 99}; set Sunucu.Yerel in usbredirector.json by hand.");
        }

        void Register(string exe)
        {
            using (var run = Registry.CurrentUser.CreateSubKey(RunKey)) run.SetValue(AppKey, $"\"{exe}\" --gizli");
            using (var u = Registry.CurrentUser.CreateSubKey(UninstallKey))
            {
                u.SetValue("DisplayName", AppKey);
                u.SetValue("DisplayVersion", typeof(Setup).Assembly.GetName().Version?.ToString(3) ?? "");
                u.SetValue("DisplayIcon", exe);
                u.SetValue("InstallLocation", _dir);
                u.SetValue("UninstallString", $"\"{exe}\" --kaldir");
                u.SetValue("NoModify", 1, RegistryValueKind.DWord);
                u.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                u.SetValue("EstimatedSize", (int)(new DirectoryInfo(_dir).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length) / 1024), RegistryValueKind.DWord);
            }
            // Kısayollar rol simgesini taşır (sunucu: mavi + ekran, istemci: yeşil + ok); simge dosyası program klasörüne çıkarılır
            var icon = exe;
            if (Rol is "sunucu" or "istemci")
            {
                icon = Path.Combine(_dir, Rol + ".ico");
                using var r = typeof(Setup).Assembly.GetManifestResourceStream(Rol + ".ico");
                if (r is not null) { using var f = File.Create(icon); r.CopyTo(f); } else icon = exe;
            }
            CreateShortcut(StartMenuLink, exe, _dir, icon);
            CreateShortcut(DesktopLink, exe, _dir, icon);
        }
    }

    sealed class SetupError(string message) : Exception(message);

    static void CreateShortcut(string link, string target, string workDir, string icon)
    {
        var type = Type.GetTypeFromProgID("WScript.Shell") ?? throw new SetupError("WScript.Shell is not available");
        dynamic shell = Activator.CreateInstance(type)!;
        try
        {
            dynamic sc = shell.CreateShortcut(link);
            sc.TargetPath = target; sc.WorkingDirectory = workDir; sc.IconLocation = icon + ",0"; sc.Description = "USB over the internet";
            sc.Save();
        }
        finally { System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell); }
    }

    // --- Kaldırma --------------------------------------------------------------------------------------------------

    /// <summary>
    /// --kaldir ("Uygulamalar" listesinden): çalışan kopyayı kapatır, otomatik başlatmayı, kısayolu ve kaldırma kaydını siler,
    /// program klasörünü (ayarlar ve sertifikalar dahil) program kapandıktan sonra siler. usbipd-win ve usbip-win2 ayrı
    /// ürünlerdir, dokunulmaz. Klasör yalnız kaldırma kaydındaki kurulum yeriyle aynıysa silinir.
    /// </summary>
    public static int Uninstall()
    {
        var dir = Path.GetFullPath(AppContext.BaseDirectory).TrimEnd('\\');
        if (MessageBox.Show($"Remove USBReDirector from this PC?\n\n{dir}\n\nSettings and certificates in this folder are deleted too; a new installation has to be allowed on the server again.",
                "USBReDirector", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return 1;
        if (!CloseRunning(Path.Combine(dir, AppKey + ".exe"), AppConfig.LoadFrom(Path.Combine(dir, "usbredirector.json")).Rol, TimeSpan.FromSeconds(30)))
        {
            MessageBox.Show("USBReDirector is still running. Exit it from the tray icon (Exit), then try again.", "USBReDirector");
            return 1;
        }
        var exe = Path.Combine(dir, AppKey + ".exe");
        string? installed;
        using (var u = Registry.CurrentUser.OpenSubKey(UninstallKey)) installed = (u?.GetValue("InstallLocation") as string)?.TrimEnd('\\');
        using (var run = Registry.CurrentUser.OpenSubKey(RunKey, writable: true))
            if (run?.GetValue(AppKey) is string v && v.Contains(exe, StringComparison.OrdinalIgnoreCase)) run.DeleteValue(AppKey);
        var ours = installed is not null && string.Equals(installed, dir, StringComparison.OrdinalIgnoreCase);
        if (ours)
        {
            Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, throwOnMissingSubKey: false);
            foreach (var link in new[] { StartMenuLink, DesktopLink }) try { File.Delete(link); } catch (IOException) { }
            // Program kendi klasörünü çalışırken silemez: kapandıktan sonra cmd siler
            Process.Start(new ProcessStartInfo("cmd.exe", $"/c ping -n 3 127.0.0.1 >nul & rmdir /s /q \"{dir}\"") { CreateNoWindow = true, UseShellExecute = false, WorkingDirectory = Path.GetTempPath() });
        }
        MessageBox.Show(ours ? "USBReDirector was removed. usbipd-win stays installed; remove it in Settings → Apps if it isn't needed."
                             : $"Autostart was removed. The folder was not deleted because it isn't the installed location:\n{dir}", "USBReDirector");
        return 0;
    }
}

namespace Redirector.App;

// USBReDirector [--ekran-goruntusu dosya.png] [--upnp-kapali] [--gizli] | --kapat | --kur [--hedef klasör] | --kaldir
//              | --paketle cikti.exe --rol sunucu|istemci [--kod usbredir://IP:PORT/PARMAKİZİ]
//   Rol usbredirector.json'dan okunur; yoksa ilk açılışta sorulur.
//   --ekran-goruntusu: pencere 6 sn sonra PNG'ye çizilir ve program düzgünce kapanır (yerleşim kontrolü).
//   --upnp-kapali: sunucu rolünde router'a eşleme açılmaz (deneme / ekran görüntüsü için).
//   --gorunum N: açılışta gösterilecek cihaz görünümü (0 harita, 1 liste, 2 paylaşılan portlar).
//   --gizli: pencere açılmaz, yalnız tepsi simgesi (oturum açılışında otomatik başlatma bunu kullanır).
//   --kapat [sunucu|istemci]: aynı oturumda çalışan kopyaya düzgün kapanış sinyali gönderir; rol verilmezse ikisine de
//   (güncelleme/kurulum betikleri için). Sunucu ve istemci aynı bilgisayarda ayrı ayrı açılabilir.
//   Kurulum (Setup.cs): exe'nin sonunda paket bilgisi varsa (ya da --kur ile) kurulum kipi açılır; --kaldir kaldırır;
//   --paketle bu exe'den rolü / bağlantı kodu gömülü bir kurulum dosyası üretir.
static class Program
{
    // Tek kopya kilidi ve kapat/göster sinyalleri role göredir: aynı bilgisayarda sunucu ve istemci ayrı programlar olarak
    // açılabilir (ör. istemci oturum açılışında tepside çalışırken sunucu açılır). Sunucu yerel USB/IP portunu usbipd-win'in
    // 3240'ından ayrı tutar (Setup.cs). LegacyQuitEventName: bu değişiklikten önceki sürümler.
    public const string LegacyQuitEventName = @"Local\USBReDirector.Kapat";
    public static readonly string[] Roles = ["sunucu", "istemci"];
    public static string QuitEventName(string rol) => @"Local\USBReDirector.Kapat." + rol;
    public static string ShowEventName(string rol) => @"Local\USBReDirector.Goster." + rol;

    /// <summary>Aynı oturumdaki çalışan kopyalara kapanış sinyali gönderir (rol verilmezse hepsine, eski sürümler dahil).</summary>
    public static bool SignalQuit(string? rol)
    {
        string[] names = rol is null ? [LegacyQuitEventName, .. Roles.Select(QuitEventName)] : [QuitEventName(rol), LegacyQuitEventName];
        var any = false;
        foreach (var n in names) if (EventWaitHandle.TryOpenExisting(n, out var ev)) using (ev) { ev.Set(); any = true; }
        return any;
    }

    [STAThread]
    static int Main(string[] args)
    {
        string? Arg(string name) { var i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
        // --kapat [sunucu|istemci]: rol verilmezse ikisi de kapanır (güncelleme/kurulum betikleri)
        if (args.Contains("--kapat")) return SignalQuit(Arg("--kapat") is "sunucu" or "istemci" ? Arg("--kapat") : null) ? 0 : 1;
        if (args.Contains("--paketle")) return Setup.Stamp(Arg("--paketle"), Arg("--rol"), Arg("--kod"));

        ApplicationConfiguration.Initialize();
        if (args.Contains("--kaldir")) return Setup.Uninstall();
        // Kurulum kipi: tek mutex alınmaz; kurulan kopya başlatılınca "zaten çalışıyor" demesin
        var package = Setup.ReadPackage(Environment.ProcessPath);
        if (args.Contains("--kur") || (package is not null && !Setup.RunningFromInstallDir(Arg("--hedef"))))
            return Setup.Install(package, Arg("--hedef"));

        var screenshot = Arg("--ekran-goruntusu");
        var noUpnp = args.Contains("--upnp-kapali");

        var cfg = AppConfig.Load();
        if (cfg.Rol is not ("sunucu" or "istemci"))
        {
            var rol = AskRole();
            if (rol is null) return 0;
            cfg.Rol = rol;
            cfg.Save();
        }

        // Aynı rolden iki kopya aynı portları dinleyemez; ikinci açılış çalışan kopyanın penceresini öne getirir.
        using var mutex = new Mutex(true, @"Local\USBReDirector." + cfg.Rol, out var first);
        if (!first)
        {
            if (EventWaitHandle.TryOpenExisting(ShowEventName(cfg.Rol), out var show)) { using (show) show.Set(); return 0; }
            MessageBox.Show($"USBReDirector ({(cfg.Rol == "sunucu" ? "server" : "client")}) is already running (check the system tray).", "USBReDirector");
            return 1;
        }
        ShellForm form = cfg.Rol == "sunucu" ? new ServerForm(cfg, screenshot, noUpnp) : new ClientForm(cfg, screenshot);
        if (int.TryParse(Arg("--gorunum"), out var view)) form.StartView = view; // 0 harita, 1 liste, 2 paylaşılan portlar (istemci)
        form.StartHidden = args.Contains("--gizli") && screenshot is null;
        Application.Run(form);
        return 0;
    }

    static string? AskRole()
    {
        string? result = null;
        using var f = new Form
        {
            Text = "USBReDirector — role of this PC", Size = new Size(620, 300), StartPosition = FormStartPosition.CenterScreen,
            BackColor = Theme.Background, ForeColor = Theme.Text, Font = Theme.Ui(10), FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false,
        };
        f.Controls.Add(new Label { Text = "Which side is this PC?", Font = Theme.Ui(16, FontStyle.Bold), AutoSize = true, Location = new Point(24, 20) });
        var server = Theme.MakeButton("Server — USB devices open on this PC; opens a port via UPnP", Theme.Green, 560); server.Location = new Point(24, 80);
        var client = Theme.MakeButton("Client — USB devices plug into this PC; connects to the server", Theme.Amber, 560); client.Location = new Point(24, 140);
        server.Click += (_, _) => { result = "sunucu"; f.Close(); };
        client.Click += (_, _) => { result = "istemci"; f.Close(); };
        f.Controls.AddRange([server, client]);
        f.Controls.Add(new Label { Text = "Your choice is saved to usbredirector.json.", ForeColor = Theme.Muted, AutoSize = true, Location = new Point(24, 200) });
        f.ShowDialog();
        return result;
    }
}

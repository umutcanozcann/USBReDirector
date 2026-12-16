using System.Net;
using System.Net.Sockets;
using Redirector.Tunnel;

namespace Redirector.App;

/// <summary>
/// Sunucu: USB bu bilgisayarda açılır. mTLS tünelini ve UPnP eşlemesini süreç içinde çalıştırır, istemcinin bağlanacağı
/// adresleri (internet + yerel ağ) ve tek satırlık bağlantı kodunu gösterir, yeni istemcileri onaylatır,
/// istemcideki cihazları listeler ve seçileni (ya da "Otomatik bağla" ile hepsini) bu bilgisayara bağlar.
/// </summary>
public sealed class ServerForm : ShellForm
{
    readonly AppConfig _cfg;
    readonly UsbIpClient _usbip;
    readonly CancellationTokenSource _cts = new();
    readonly TunnelServer? _server;
    readonly Task? _serverTask;
    readonly string? _startError;
    readonly int _localPort, _listenPort;
    readonly Button _attach, _detach, _auto, _copyInternet, _copyLocal, _approve, _reject;
    readonly Label _internetValue, _lanValue, _pinValue, _pendingLabel;
    readonly Dictionary<string, DateTimeOffset> _attachCooldown = new();
    /// <summary>Otomatik bağlamada art arda başarısızlık sayısı; 3'ten sonra 5 dk beklenir (cihazı yormamak ve günlüğü kirletmemek için).</summary>
    readonly Dictionary<string, int> _attachFailures = new();
    IReadOnlyList<RemoteDevice> _remote = [];
    IReadOnlyList<ImportedPort> _ports = [];
    string? _listError;
    readonly string? _lanIp;
    PendingClient? _pending;
    IReadOnlyList<TopoNode> _topoDevices = [];
    bool _refreshing, _acting;
    int _tick;

    public ServerForm(AppConfig cfg, string? screenshot, bool noUpnp)
        : base("Server", screenshot)
    {
        _cfg = cfg;
        _usbip = new UsbIpClient(AppConfig.Resolve(cfg.UsbipExe));
        _localPort = IPEndPoint.Parse(cfg.Sunucu.Yerel).Port;
        _listenPort = IPEndPoint.Parse(cfg.Sunucu.Dinle).Port;
        _lanIp = LanAddress();

        // Bağlantı şeridi: istemcinin bağlanacağı adresler ve bağlantı kodu
        (var internetPanel, _internetValue) = Theme.MakeField("Internet address (UPnP)", 240);
        (var lanPanel, _lanValue) = Theme.MakeField("Local network address", 200);
        (var pinPanel, _pinValue) = Theme.MakeField("Server fingerprint", 140);
        _copyInternet = Theme.MakeButton("Copy connection code", Theme.Green, 210, Theme.Glyph.Copy); _copyInternet.Margin = new Padding(0, 10, 8, 6); _copyInternet.Click += (_, _) => CopyCode(true);
        _copyLocal = Theme.MakeButton("Local code", Theme.Surface, 110, Theme.Glyph.Copy); _copyLocal.Margin = new Padding(0, 10, 8, 6); _copyLocal.Click += (_, _) => CopyCode(false);
        ConnectionBar.Controls.AddRange([internetPanel, lanPanel, pinPanel, _copyInternet, _copyLocal]);

        _attach = Theme.MakeButton("Attach to this PC", Theme.Green, 180, Theme.Glyph.Link); _attach.Click += async (_, _) => await AttachSelectedAsync();
        _detach = Theme.MakeButton("Detach", Theme.Amber, 90, Theme.Glyph.Cancel); _detach.Click += async (_, _) => await DetachSelectedAsync();
        _auto = Theme.MakeButton("", Theme.Surface, 200, Theme.Glyph.Sync); _auto.Click += (_, _) => ToggleAuto();
        var refresh = Theme.MakeButton("Refresh", Theme.Surface, 96, Theme.Glyph.Refresh); refresh.Click += async (_, _) => await RefreshDevicesAsync();
        _pendingLabel = new Label { AutoSize = false, Width = 230, Height = 40, ForeColor = Theme.Amber, Font = Theme.Ui(9, FontStyle.Bold), TextAlign = ContentAlignment.MiddleRight, Margin = new Padding(8, 4, 8, 4), Visible = false };
        _approve = Theme.MakeButton("Allow", Theme.Green, 100, Theme.Glyph.Check); _approve.Click += (_, _) => ApprovePending(); _approve.Visible = false;
        _reject = Theme.MakeButton("Deny", Theme.Amber, 90, Theme.Glyph.Cancel); _reject.Click += (_, _) => RejectPending(); _reject.Visible = false;
        Actions.Controls.AddRange([_attach, _detach, _auto, refresh, _pendingLabel, _approve, _reject]);

        SectionTitle.Text = "USB devices on the client";
        Theme.AddIconColumn(Grid);
        Grid.Columns.Add("bus", "Port"); Grid.Columns.Add("device", "Device"); Grid.Columns.Add("vidpid", "VID:PID");
        Grid.Columns.Add("kind", "Type"); Grid.Columns.Add("state", "Status");
        Grid.Columns["bus"]!.FillWeight = 40; Grid.Columns["device"]!.FillWeight = 170; Grid.Columns["vidpid"]!.FillWeight = 60; Grid.Columns["kind"]!.FillWeight = 85; Grid.Columns["state"]!.FillWeight = 150;
        // Haritada çift tıklama: bağlı değilse bağla, bağlıysa ayır
        Topology.DeviceActivated += async id => { SelectDevice(id); if (OurPorts.Any(p => p.BusId == id)) await DetachSelectedAsync(); else await AttachSelectedAsync(); };

        TrayMenu.Items.Add("Open window", null, (_, _) => ShowWindow());
        TrayMenu.Items.Add("Turn auto-attach on/off", null, (_, _) => ToggleAuto());
        TrayMenu.Items.Add("Open settings file", null, (_, _) =>
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("notepad.exe", $"\"{AppConfig.FilePath}\"") { UseShellExecute = true }));
        TrayMenu.Items.Add(new ToolStripSeparator());
        TrayMenu.Items.Add("Exit (detaches devices, removes the UPnP mapping)", null, async (_, _) => await QuitAsync());

        try
        {
            var cert = AppConfig.EnsureCertificate(cfg.Sunucu.Sertifika, $"usbredirector-sunucu-{Environment.MachineName}", Log);
            var opts = new ServerOptions(
                IPEndPoint.Parse(cfg.Sunucu.Dinle), IPEndPoint.Parse(cfg.Sunucu.Yerel), cert,
                cfg.Sunucu.IzinliIstemciler.Select(c => c.Pin),
                noUpnp ? 0 : cfg.Sunucu.UpnpDisPort, Path.Combine(AppContext.BaseDirectory, "telemetri-sunucu.json"), cfg.Sunucu.IsoDuzlestirme);
            _server = new TunnelServer(opts, Log);
            _serverTask = Task.Run(() => _server.RunAsync(_cts.Token));
            _serverTask.ContinueWith(t => { if (t.IsFaulted) Log("TUNNEL STOPPED: " + t.Exception?.GetBaseException().Message); });
        }
        catch (Exception e) { _startError = e.Message; Log("Couldn't start the tunnel: " + e.Message); }

        if (!_usbip.Exists) Log($"usbip.exe not found: {_usbip.Exe}");
        UpdateAuto(); UpdateActions();
    }

    /// <summary>Bu bilgisayarın yerel ağ IPv4 adresi (varsayılan rota). UDP connect paket göndermez.</summary>
    static string? LanAddress()
    {
        try
        {
            using var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            s.Connect("8.8.8.8", 53);
            return ((IPEndPoint)s.LocalEndPoint!).Address.ToString();
        }
        catch (SocketException) { return null; }
    }

    string? InternetAddress => _server?.Upnp is { ExternalIP: { } ip, Status: "open" } up ? $"{ip}:{up.ExternalPort}" : null;
    string? LanAddressPort => (_server?.Upnp?.Gateway?.LocalAddress?.ToString() ?? _lanIp) is { } ip ? $"{ip}:{_listenPort}" : null;

    void CopyCode(bool internet)
    {
        var hp = internet ? InternetAddress : LanAddressPort;
        if (hp is null || _server is null) return;
        var code = ConnectionCode.Format(hp, _server.CertificatePin);
        Clipboard.SetText(code);
        Log($"Connection code copied to clipboard ({(internet ? "internet" : "local network")}): {code}");
    }

    protected override void OnTick()
    {
        _tick++;
        var s = _server;
        var tel = s?.Telemetry.Current;
        _pending = s?.PendingClients.OrderByDescending(p => p.LastSeen).FirstOrDefault();

        if (_startError is not null || (_serverTask?.IsFaulted ?? false))
            SetHeadline("Tunnel isn't running", Theme.Red);
        else if (_pending is not null && s is not { IsClientConnected: true })
            SetHeadline($"New client wants to connect — {_pending.Name}", Theme.Amber, Theme.Glyph.Shield);
        else if (s is { IsClientConnected: true })
            SetHeadline($"Client connected — {s.ClientName}", Theme.Green, Theme.Glyph.Connect);
        else
            SetHeadline(s is { IsListening: true } ? "Waiting for client" : "Starting tunnel…", Theme.Amber);

        Detail.Text = _startError is not null ? _startError :
            s is { IsClientConnected: true }
                ? $"{s.ClientRemote}  ·  {Theme.Since(s.ClientSince)}  ·  RTT {Fmt(tel?.RttMsSon)} ms (avg. {Fmt(tel?.RttMsOrt)})  ·  {Theme.Rate(tel?.IstemciToSunucuBps ?? 0)}"
                : _pending is not null
                    ? $"{_pending.Remote}  ·  fingerprint {_pending.Pin[..16]}…  ·  if you recognize it, select \"Allow\"; the client connects within 5 s"
                    : "Send the connection code to the client; on the client, just select \"Paste code\" and \"Connect\"";

        // Bağlantı şeridi
        var up = s?.Upnp;
        _internetValue.Text = InternetAddress ?? (up is null ? "UPnP off" : up.Status.StartsWith("error") ? "UPnP error" : "Opening…");
        _internetValue.ForeColor = InternetAddress is null ? Theme.Amber : Theme.Text;
        _lanValue.Text = LanAddressPort ?? "—";
        _pinValue.Text = s is null ? "—" : s.CertificatePin[..8] + "…";
        _copyInternet.Enabled = InternetAddress is not null;
        _copyLocal.Enabled = LanAddressPort is not null && s is not null;

        _pendingLabel.Text = _pending is null ? "" : $"Awaiting approval: {_pending.Name}";
        SetPill(_cfg.Sunucu.OtomatikBagla ? "Auto-attach on" : "Auto-attach off", _cfg.Sunucu.OtomatikBagla ? Theme.Green : Theme.Muted);
        _pendingLabel.Visible = _approve.Visible = _reject.Visible = _pending is not null;

        Info.ForeColor = up is null || up.Status == "open" ? Theme.Muted : Theme.Amber;
        Info.Text = (up is null
                ? "UPnP off: the client can connect only through the local network address."
                : $"UPnP: {up.Status}" + (up.LastRenewed is null ? "" : $" — router {up.ExternalIP}:{up.ExternalPort} → this PC :{_listenPort} (lease {up.LeaseSeconds} s, last renewed {up.LastRenewed:HH:mm:ss})"));

        Footer.Text = $"Tunnel: {(s is { IsListening: true } ? "listening on " + _cfg.Sunucu.Dinle : "off")}   ·   Approved clients: {_cfg.Sunucu.IzinliIstemciler.Count}   ·   " +
                      $"Transferred: {Theme.Bytes(tel?.IstemciToSunucuBayt ?? 0)}   ·   Closing the window keeps the app running in the tray";
        Tray.Text = s is { IsClientConnected: true } ? "USBReDirector server — client connected" : "USBReDirector server — waiting for client";

        UpdateTopology();
        if (_tick % 3 == 1) _ = RefreshDevicesAsync();
    }

    void UpdateTopology()
    {
        var s = _server; var tel = s?.Telemetry.Current; var up = s?.Upnp;
        var connected = s is { IsClientConnected: true };
        var upOpen = InternetAddress is not null;
        Topology.Self = new TopoNode("self", Environment.MachineName, $"Server  ·  port {_listenPort}", Theme.Glyph.Pc, Theme.Accent, true);
        Topology.Internet = new TopoNode("inet", "Internet", upOpen ? "UPnP open" : up is null ? "UPnP off" : "UPnP " + up.Status, "\uE774", upOpen ? Theme.Green : Theme.Muted, upOpen || connected);
        Topology.InternetBadge = InternetAddress ?? LanAddressPort;
        Topology.PeerOnLeft = true;
        Topology.Peer = connected
            ? new TopoNode("peer", s!.ClientName ?? "Client", "Client  ·  " + ((s.ClientRemote as IPEndPoint)?.Address.ToString() ?? ""), Theme.Glyph.Laptop, Theme.Green, true)
            : _pending is not null ? new TopoNode("peer", _pending.Name, "Awaiting approval", Theme.Glyph.Laptop, Theme.Amber, false)
            : new TopoNode("peer", "Client", "Waiting for connection", Theme.Glyph.Laptop, Theme.Muted, false);
        Topology.PeerBadge = connected ? $"mTLS  ·  RTT {Fmt(tel?.RttMsSon)} ms" : null;
        Topology.Devices = _topoDevices;
        // Kamera tamponu (istemcinin bildirdiği): cihazın yanında çubuk ve süre
        Topology.Buffers = connected
            ? s!.ClientBuffers.ToDictionary(kv => kv.Key, kv => (kv.Value.DepthMs / 1000, kv.Value.LimitMs > 0 ? kv.Value.DepthMs / kv.Value.LimitMs : 0))
            : new Dictionary<string, (double, double)>();
        Topology.EmptyText = connected ? "No shared USB devices on the client" : "The client's devices appear here once it connects";
        Topology.SelectedId = SelectedBus;
        Topology.Invalidate();
    }

    static string Fmt(double? v) => v is null ? "—" : v.Value.ToString("0");

    void ApprovePending()
    {
        if (_pending is not { } p || _server is null) return;
        _server.Allow(p.Pin);
        _cfg.Sunucu.IzinliIstemciler.Add(new KnownClient { Ad = p.Name, Pin = p.Pin });
        try { _cfg.Save(); } catch (Exception e) { Log("Couldn't save settings: " + e.Message); }
        _pending = null; OnTick();
    }

    void RejectPending()
    {
        if (_pending is not { } p || _server is null) return;
        _server.Reject(p.Pin);
        _pending = null; OnTick();
    }

    async Task RefreshDevicesAsync()
    {
        if (_refreshing || Quitting || !_usbip.Exists) return;
        _refreshing = true;
        try
        {
            _ports = await _usbip.PortsAsync();
            if (_server is { IsClientConnected: true })
                (_remote, _listError) = await _usbip.ListAsync("127.0.0.1", _localPort);
            else { _remote = []; _listError = null; }
            RenderGrid();
            if (_cfg.Sunucu.OtomatikBagla && _server is { IsClientConnected: true }) await AutoAttachAsync();
        }
        catch (Exception e) { Log("List error: " + e.Message); }
        finally { _refreshing = false; }
    }

    IEnumerable<ImportedPort> OurPorts => _ports.Where(p => p.Host == "127.0.0.1" && p.TcpPort == _localPort);

    void RenderGrid()
    {
        var ours = OurPorts.ToDictionary(p => p.BusId);
        // Ad istemcinin bildirdiğinden (usbipd: "HD Webcam", "USB Mass Storage Device"); yoksa usbip'in VID/PID veritabanından
        var names = _server?.ClientDeviceNames ?? new Dictionary<string, string>();
        var rows = _remote.Select(d =>
        {
            if (!names.TryGetValue(d.BusId, out var name)) return (d.BusId, Name: $"{d.Product} — {d.Vendor}", VidPid: $"{d.Vid}:{d.Pid}", d.Kind, d.Faulty, d.Type.Glyph);
            var t = DeviceTypes.Classify(d.Vid, $"{name} {d.Vendor} {d.Product}", d.Interfaces.Append(d.ClassText));
            return (d.BusId, Name: name, VidPid: $"{d.Vid}:{d.Pid}", t.Kind, d.Faulty, t.Glyph);
        }).ToList();
        // Bağlı cihaz uzak listede görünmeyebilir: port listesinden tamamla
        foreach (var p in ours.Values.Where(p => rows.All(r => r.BusId != p.BusId)))
        {
            var name = names.GetValueOrDefault(p.BusId) ?? p.Name;
            var t = DeviceTypes.Classify("", name, []);
            rows.Add((p.BusId, name, "—", t.Kind, false, t.Glyph));
        }
        var topo = new List<TopoNode>();
        BeginGridRows();
        foreach (var r in rows.OrderBy(r => r.BusId))
        {
            string state; Color color;
            if (ours.TryGetValue(r.BusId, out var port)) { state = $"● On this PC  ·  port {port.Port}"; color = Theme.Green; }
            else if (r.Faulty) { state = "● Not recognized — unplug and plug back in on the client"; color = Theme.Red; }
            else if (_attachFailures.GetValueOrDefault(r.BusId) > 0) { state = $"● Couldn't attach ({_attachFailures[r.BusId]} attempts) — another app on the client may be using it"; color = Theme.Amber; }
            else { state = "● Ready to attach"; color = Theme.Amber; }
            var i = Grid.Rows.Add(r.Glyph, r.BusId, r.Name, r.VidPid, r.Kind, state);
            var attached = ours.ContainsKey(r.BusId);
            var failed = !attached && _attachFailures.GetValueOrDefault(r.BusId) > 0;
            topo.Add(new TopoNode(r.BusId, r.Name.Split([" — ", ","], StringSplitOptions.None)[0], attached ? "On this PC" : r.Faulty ? "Not recognized" : failed ? "Couldn't attach" : "Ready to attach",
                r.Glyph, attached ? Theme.Green : r.Faulty ? Theme.Red : failed ? Theme.Amber : Theme.Accent, attached));
            Grid.Rows[i].Tag = r.BusId;
            Grid.Rows[i].Cells["state"].Style.ForeColor = color;
            Grid.Rows[i].Cells["ikon"].Style.ForeColor = color == Theme.Green ? Theme.Green : Theme.Muted;
        }
        EndGridRows();
        _topoDevices = topo; UpdateTopology();
        if (rows.Count == 0)
            SectionTitle.Text = _server is { IsClientConnected: true }
                ? (_listError is null ? "No shared USB devices on the client" : "Couldn't get the client's device list: " + _listError)
                : "Client not connected — waiting for the device list";
        else SectionTitle.Text = "USB devices on the client  ·  double-click on the map to attach / detach";
        UpdateActions();
    }

    protected override void OnSelectionChanged() => UpdateActions();

    void UpdateActions()
    {
        var bus = SelectedBus;
        var attached = bus is not null && OurPorts.Any(p => p.BusId == bus);
        var faulty = bus is not null && _remote.Any(d => d.BusId == bus && d.Faulty);
        _attach.Enabled = !_acting && bus is not null && !attached && !faulty && _server is { IsClientConnected: true };
        _detach.Enabled = !_acting && attached;
    }

    void UpdateAuto()
    {
        // Durum rozetinde gösterilir; düğme yalnız açıp kapatır
        _auto.Text = _cfg.Sunucu.OtomatikBagla ? "Turn off auto-attach" : "Turn on auto-attach";
    }

    void ToggleAuto()
    {
        _cfg.Sunucu.OtomatikBagla = !_cfg.Sunucu.OtomatikBagla;
        try { _cfg.Save(); } catch (Exception e) { Log("Couldn't save settings: " + e.Message); }
        Log("Auto-attach turned " + (_cfg.Sunucu.OtomatikBagla ? "on" : "off"));
        UpdateAuto();
    }

    /// <summary>Otomatik bağla: istemcide görünüp bu bilgisayara bağlı olmayan sağlam cihazları bağlar; başarısızsa 10 sn bekler.</summary>
    async Task AutoAttachAsync()
    {
        var attached = OurPorts.Select(p => p.BusId).ToHashSet();
        foreach (var d in _remote.Where(d => !d.Faulty && !attached.Contains(d.BusId)))
        {
            if (_attachCooldown.TryGetValue(d.BusId, out var until) && until > DateTimeOffset.Now) continue;
            Log($"Auto-attaching: {d.BusId} {d.Product}");
            if (await AttachAsync(d.BusId)) { _attachFailures.Remove(d.BusId); continue; }
            var n = _attachFailures[d.BusId] = _attachFailures.GetValueOrDefault(d.BusId) + 1;
            _attachCooldown[d.BusId] = DateTimeOffset.Now.Add(n >= 3 ? TimeSpan.FromMinutes(5) : TimeSpan.FromSeconds(10));
            if (n == 3) Log($"{d.BusId} {d.Product}: couldn't attach 3 times; retrying in 5 min. Another app on the client may be holding the device open (e.g. Apple Mobile Device Service, Phone Link).");
        }
    }

    async Task<bool> AttachAsync(string bus)
    {
        _acting = true; UpdateActions();
        try
        {
            var r = await _usbip.AttachAsync("127.0.0.1", _localPort, bus);
            Log(r.Ok ? $"{bus} attached (port {r.Output.Trim()})" : $"Couldn't attach {bus}: {r.Message}");
            return r.Ok;
        }
        finally { _acting = false; _ports = await _usbip.PortsAsync(); RenderGrid(); }
    }

    async Task AttachSelectedAsync() { if (SelectedBus is { } b) await AttachAsync(b); }

    async Task DetachSelectedAsync()
    {
        var port = OurPorts.FirstOrDefault(p => p.BusId == SelectedBus);
        if (port is null) return;
        // Otomatik bağla açıksa elle ayrılan cihaz hemen geri bağlanmasın
        _attachCooldown[port.BusId] = DateTimeOffset.Now.AddMinutes(_cfg.Sunucu.OtomatikBagla ? 10 : 0);
        _acting = true; UpdateActions();
        try
        {
            var r = await _usbip.DetachAsync(port.Port);
            Log(r.Ok ? $"{port.BusId} detached" + (_cfg.Sunucu.OtomatikBagla ? " (auto-attach will skip this device for 10 min)" : "") : $"Couldn't detach {port.BusId}: {r.Message}");
        }
        finally { _acting = false; _ports = await _usbip.PortsAsync(); RenderGrid(); }
    }

    protected override async Task ShutdownAsync()
    {
        foreach (var p in OurPorts.ToList())
        {
            var r = await _usbip.DetachAsync(p.Port);
            Log($"Shutdown: {p.BusId} " + (r.Ok ? "detached" : "couldn't be detached: " + r.Message));
        }
        _cts.Cancel();
        if (_serverTask is not null) try { await _serverTask.WaitAsync(TimeSpan.FromSeconds(10)); } catch { }
    }
}

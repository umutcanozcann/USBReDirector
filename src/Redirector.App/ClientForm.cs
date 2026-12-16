using Redirector.Tunnel;

namespace Redirector.App;

/// <summary>
/// İstemci: USB bu bilgisayara takılır. Sunucunun verdiği adrese (ya da bağlantı koduna) dışarı doğru bağlanır,
/// bu bilgisayardaki USB cihazlarının durumunu teknik bilgisi olmayan kullanıcıya sade biçimde gösterir.
/// Port paylaşımı (usbipd AutoBind) tek seferlik yönetici işidir.
/// </summary>
public sealed class ClientForm : ShellForm
{
    readonly AppConfig _cfg;
    readonly UsbipdHost _usbipd;
    readonly VBoxUsbHighSpeed _highSpeed;
    readonly System.Security.Cryptography.X509Certificates.X509Certificate2? _cert;
    readonly Button _share, _unshare, _force, _paste, _connect;
    readonly TextBox _address;
    readonly Label _pinInfo;
    // "Paylaşılan portlar" görünümü: bu porta takılan paylaşılsın kuralları (usbipd AutoBind)
    readonly ComboBox _portPick;
    readonly DataGridView _portGrid;
    readonly FluentButton _portAdd, _portRemove;
    string _portItemsKey = "";
    CancellationTokenSource _cts = new();
    TunnelClient? _client;
    Task? _clientTask;
    string? _startError;
    IReadOnlyList<LocalDevice> _devices = [];
    IReadOnlyList<PolicyRule> _rules = [];
    string? _listError, _pastedPin;
    bool _refreshing, _acting;
    IReadOnlyList<TopoNode> _topoDevices = [];
    int _tick;

    public ClientForm(AppConfig cfg, string? screenshot)
        : base("Client", screenshot)
    {
        _cfg = cfg;
        _usbipd = new UsbipdHost(cfg.UsbipdExe);

        // Bağlantı şeridi: sunucu adresi + bağlantı kodu
        var caption = new Panel { Width = 300, Height = 56, Margin = new Padding(0, 0, 12, 0), BackColor = Color.Transparent };
        caption.Controls.Add(new Label { Text = "Server address (IP:port)", ForeColor = Theme.Muted, Font = Theme.Ui(8.5f), AutoSize = true, Location = new Point(0, 3), BackColor = Color.Transparent });
        _address = new TextBox
        {
            Text = cfg.Istemci.Sunucu, Location = new Point(0, 22), Width = 290, Font = Theme.Ui(12),
            BackColor = Theme.Surface, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, PlaceholderText = "203.0.113.10:47240",
        };
        caption.Controls.Add(_address);
        _paste = Theme.MakeButton("Paste code", Theme.Surface, 140, Theme.Glyph.Paste); _paste.Margin = new Padding(0, 14, 8, 6); _paste.Click += (_, _) => PasteCode();
        _connect = Theme.MakeButton("Connect", Theme.Green, 110, Theme.Glyph.Link); _connect.Margin = new Padding(0, 14, 8, 6); _connect.Click += (_, _) => ApplyAndConnect();
        _pinInfo = new Label { AutoSize = false, Width = 400, Height = 50, ForeColor = Theme.Muted, Font = Theme.Ui(8.5f), TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(12, 4, 0, 0), BackColor = Color.Transparent };
        ConnectionBar.Controls.AddRange([caption, _paste, _connect, _pinInfo]);

        _share = Theme.MakeButton("Share this port", Theme.Green, 160, Theme.Glyph.Usb); _share.Click += async (_, _) => await ShareSelectedAsync();
        _force = Theme.MakeButton("Force share", Theme.Surface, 140, Theme.Glyph.Lock); _force.Click += async (_, _) => await ForceSelectedAsync();
        _unshare = Theme.MakeButton("Stop sharing", Theme.Amber, 160, Theme.Glyph.Cancel); _unshare.Click += async (_, _) => await UnshareSelectedAsync();
        var refresh = Theme.MakeButton("Refresh", Theme.Surface, 96, Theme.Glyph.Refresh); refresh.Click += async (_, _) => await RefreshDevicesAsync();
        Actions.Controls.AddRange([_share, _force, _unshare, refresh]);

        SectionTitle.Text = "USB devices on this PC";
        Theme.AddIconColumn(Grid);
        Grid.Columns.Add("bus", "Port"); Grid.Columns.Add("device", "Device"); Grid.Columns.Add("vidpid", "VID:PID"); Grid.Columns.Add("state", "Status");
        Grid.Columns["bus"]!.FillWeight = 40; Grid.Columns["device"]!.FillWeight = 170; Grid.Columns["vidpid"]!.FillWeight = 55; Grid.Columns["state"]!.FillWeight = 200;

        // Paylaşılan portlar görünümü
        var portsView = new Panel { BackColor = Theme.Surface, Padding = new Padding(4, 0, 4, 0) };
        var portInfo = new Label
        {
            Dock = DockStyle.Top, Height = 40, ForeColor = Theme.Muted, Font = Theme.Ui(9f), BackColor = Theme.Surface,
            Text = "Any device plugged into a port with a rule goes to the server and can't be used on this PC while attached. Don't add keyboard, mouse or camera ports.\n" +
                   "Pick a port from the list of plugged-in devices, or type the number of an empty port (e.g. 2-1).",
        };
        var addRow = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 46, WrapContents = false, BackColor = Theme.Surface };
        var portLabel = new Label { Text = "Port", AutoSize = true, ForeColor = Theme.Muted, Font = Theme.Ui(9.5f), Margin = new Padding(0, 14, 8, 0), BackColor = Theme.Surface };
        // Standart kenarlıklı kutu: beyaz kart üzerinde düz (Flat) stil görünmüyordu
        _portPick = new ComboBox { Width = 380, Font = Theme.Ui(10f), FlatStyle = FlatStyle.System, Margin = new Padding(0, 9, 8, 0), DropDownStyle = ComboBoxStyle.DropDown };
        _portAdd = Theme.MakeButton("Add port rule", Theme.Green, 160, Theme.Glyph.Usb); _portAdd.Click += async (_, _) => await AddPortRuleAsync();
        _portRemove = Theme.MakeButton("Remove rule", Theme.Amber, 140, Theme.Glyph.Cancel); _portRemove.Click += async (_, _) => await RemovePortRuleAsync();
        addRow.Controls.AddRange([portLabel, _portPick, _portAdd, _portRemove]);
        _portGrid = Theme.MakeGrid();
        _portGrid.Columns.Add("port", "Port"); _portGrid.Columns.Add("device", "Currently plugged in"); _portGrid.Columns.Add("state", "Status");
        _portGrid.Columns["port"]!.FillWeight = 40; _portGrid.Columns["device"]!.FillWeight = 160; _portGrid.Columns["state"]!.FillWeight = 180;
        _portGrid.SelectionChanged += (_, _) => _portRemove.Enabled = !_acting && _portGrid.SelectedRows.Count == 1;
        portsView.Controls.Add(_portGrid); portsView.Controls.Add(addRow); portsView.Controls.Add(portInfo);
        AddView("Shared ports", Theme.Glyph.Usb, portsView, 170);

        TrayMenu.Items.Add("Open window", null, (_, _) => ShowWindow());
        TrayMenu.Items.Add(new ToolStripSeparator());
        TrayMenu.Items.Add("Exit (USB redirection stops)", null, async (_, _) => await QuitAsync());

        try { _cert = AppConfig.EnsureCertificate(cfg.Istemci.Sertifika, $"usbredirector-istemci-{Environment.MachineName}", Log); }
        catch (Exception e) { _startError = "Certificate: " + e.Message; Log(_startError); }

        if (!_usbipd.Exists) Log($"usbipd not found: {_usbipd.Exe} (install usbipd-win)");
        // usbipd-win USB 2.0 yüksek hızlı aygıtlarda ISO'yu 1/8 hızla gönderiyor; VBoxUsbHighSpeed açıklamasına bakın
        _highSpeed = new VBoxUsbHighSpeed(Log);
        StartClient();
        UpdateActions();
    }

    static (string, int) SplitHostPort(string s) { var i = s.LastIndexOf(':'); return (s[..i], int.Parse(s[(i + 1)..])); }

    void StartClient()
    {
        if (_cert is null) return;
        if (string.IsNullOrWhiteSpace(_cfg.Istemci.Sunucu) || string.IsNullOrWhiteSpace(_cfg.Istemci.SunucuPin))
        {
            _startError = null; _client = null; _clientTask = null;
            Log("No server address or fingerprint: paste the connection code from the server");
            return;
        }
        try
        {
            var (sh, sp) = SplitHostPort(_cfg.Istemci.Sunucu); var (th, tp) = SplitHostPort(_cfg.Istemci.Hedef);
            var opts = new ClientOptions(sh, sp, th, tp, _cert, _cfg.Istemci.SunucuPin, _cfg.Istemci.Ad, 0,
                Path.Combine(AppContext.BaseDirectory, "telemetri-istemci.json"), _cfg.Istemci.IsoOnOkuma);
            _cts = new CancellationTokenSource();
            _client = new TunnelClient(opts, Log);
            var token = _cts.Token;
            _clientTask = Task.Run(() => _client.RunAsync(token));
            _clientTask.ContinueWith(t => { if (t.IsFaulted) Log("TUNNEL STOPPED: " + t.Exception?.GetBaseException().Message); });
            _startError = null;
        }
        catch (Exception e) { _startError = e.Message; Log("Couldn't start the tunnel: " + e.Message); }
    }

    async Task StopClientAsync()
    {
        _cts.Cancel();
        if (_clientTask is not null) try { await _clientTask.WaitAsync(TimeSpan.FromSeconds(5)); } catch { }
        _client = null; _clientTask = null;
    }

    void PasteCode()
    {
        var text = Clipboard.ContainsText() ? Clipboard.GetText() : "";
        if (!ConnectionCode.TryParse(text, out var hp, out var pin))
        {
            MessageBox.Show(this, "The clipboard doesn't contain a valid connection code.\nThe code from \"Copy connection code\" in the server window looks like this:\nusbredir://203.0.113.10:47240/1A2B3C4D…",
                "USBReDirector", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        _address.Text = hp;
        _pastedPin = pin;
        Log($"Connection code pasted: {hp}" + (pin is null ? " (no fingerprint)" : $" (fingerprint {pin[..12]}…)"));
    }

    async void ApplyAndConnect()
    {
        var text = _address.Text.Trim();
        if (!ConnectionCode.TryParse(text, out var hp, out var pinInText))
        {
            MessageBox.Show(this, "Enter the address as IP:PORT (e.g. 203.0.113.10:47240), or paste a connection code.", "USBReDirector");
            return;
        }
        var pin = pinInText ?? _pastedPin ?? (hp == _cfg.Istemci.Sunucu ? _cfg.Istemci.SunucuPin : null);
        if (string.IsNullOrEmpty(pin))
        {
            MessageBox.Show(this, "The server's fingerprint for this address is unknown. Copy the connection code in the server window, then select \"Paste code\".", "USBReDirector");
            return;
        }
        _connect.Enabled = false;
        try
        {
            _cfg.Istemci.Sunucu = hp; _cfg.Istemci.SunucuPin = pin; _pastedPin = null;
            try { _cfg.Save(); } catch (Exception e) { Log("Couldn't save settings: " + e.Message); }
            Log($"Connecting: {hp}");
            await StopClientAsync();
            StartClient();
            _address.Text = hp;
        }
        finally { _connect.Enabled = true; }
    }

    protected override void OnTick()
    {
        _tick++;
        _highSpeed.Apply();   // bildirim kaçarsa yedek: yalnız yeni VBoxUSB aygıtlarında ioctl çağırır
        var c = _client;
        if (c is not null) c.DeviceNames = _devices.Select(d => KeyValuePair.Create(d.BusId, d.Description)).ToList(); // sunucu bu adları gösterir
        var tel = c?.Telemetry.Current;
        var inUse = _devices.Where(d => d.InUse).ToList();
        var faulty = _devices.Where(d => d.Faulty).ToList();
        var configured = !string.IsNullOrWhiteSpace(_cfg.Istemci.Sunucu) && !string.IsNullOrWhiteSpace(_cfg.Istemci.SunucuPin);

        if (_startError is not null || (_clientTask?.IsFaulted ?? false)) SetHeadline("Connection service isn't running", Theme.Red);
        else if (!configured) SetHeadline("No server address entered", Theme.Amber);
        else if (faulty.Count > 0) SetHeadline("Plugged-in USB device wasn't recognized — unplug it and plug it back in", Theme.Red);
        else if (c is { Connected: true } && inUse.Count > 0) SetHeadline("USB device in use on the server — don't unplug it", Theme.Green, Theme.Glyph.Usb);
        else if (c is { Connected: true }) SetHeadline("Connected to server", Theme.Green, Theme.Glyph.Connect);
        else SetHeadline("Connecting to server…", Theme.Amber);

        Detail.Text = _startError ?? (!configured
            ? "Paste the code from \"Copy connection code\" in the server window here, then select \"Connect\"."
            : c is { Connected: true }
                ? $"Server {_cfg.Istemci.Sunucu}  ·  {Theme.Since(c.ConnectedSince)}  ·  {Theme.Rate(tel?.IstemciToSunucuBps ?? 0)}" +
                  (inUse.Count > 0 ? $"  ·  in use: {string.Join(", ", inUse.Select(d => d.Description))}" : "")
                : $"Server {_cfg.Istemci.Sunucu}" + (c?.LastError is { } err ? $"  ·  {err}" : "") +
                  (c?.NextAttempt is { } next && next > DateTimeOffset.Now ? $"  ·  retrying in {(int)(next - DateTimeOffset.Now).TotalSeconds} s" : ""));

        var selfPin = _cert is null ? "—" : Certificates.Pin(_cert)[..8] + "…";
        _pinInfo.Text = (string.IsNullOrEmpty(_cfg.Istemci.SunucuPin) ? "Server fingerprint: none (connection code needed)" : $"Server fingerprint: {_cfg.Istemci.SunucuPin[..8]}…") +
                        $"\nThis client's fingerprint: {selfPin}  (check it when approving)";

        Info.ForeColor = faulty.Count > 0 ? Theme.Red : Theme.Muted;
        Info.Text = faulty.Count > 0
            ? "This PC couldn't recognize the plugged-in device (\"Device Descriptor Request Failed\"). Unplug it, wait 5 seconds, and plug it back into the same port."
            : "A USB device plugged into a shared port opens on the server PC. Don't unplug it while it's in use.\n" +
              "\"Share this port\" is a one-time setup step and needs administrator permission; don't choose the port of a keyboard, mouse or camera.";

        Footer.Text = $"Tunnel: {(c is { Connected: true } ? "connected" : "waiting")}   ·   usbipd: {(_usbipd.Exists ? (_listError is null ? "running" : "error") : "not installed")}   ·   " +
                      $"This PC's name: {_cfg.Istemci.Ad}   ·   Closing the window keeps the app running in the tray";
        var sharedPorts = _rules.Where(r => r.Operation.Equals("AutoBind", StringComparison.OrdinalIgnoreCase)).Select(r => r.BusId).ToList();
        SetPill(sharedPorts.Count == 0 ? "No shared ports" : "Shared ports: " + string.Join(", ", sharedPorts), sharedPorts.Count == 0 ? Theme.Amber : Theme.Accent);
        Tray.Text = c is { Connected: true } ? "USBReDirector client — connected to server" : "USBReDirector client — connecting";

        UpdateTopology(c, configured);
        if (_tick % 3 == 1) _ = RefreshDevicesAsync();
    }

    void UpdateTopology(TunnelClient? c, bool configured)
    {
        var connected = c is { Connected: true };
        Topology.Self = new TopoNode("self", _cfg.Istemci.Ad, "Client  ·  USB plugs in here", Theme.Glyph.Laptop, Theme.Accent, true);
        Topology.Internet = new TopoNode("inet", "Internet", connected ? "Connected" : "Connecting", "\uE774", connected ? Theme.Green : Theme.Muted, connected);
        Topology.InternetBadge = null;
        Topology.PeerOnLeft = false;
        Topology.Peer = !configured
            ? new TopoNode("peer", "Server", "No address entered", Theme.Glyph.Pc, Theme.Muted, false)
            : new TopoNode("peer", "Server", _cfg.Istemci.Sunucu, Theme.Glyph.Pc, connected ? Theme.Green : Theme.Amber, connected);
        Topology.PeerBadge = connected ? "mTLS" : c?.LastError is { } e ? e : null;
        Topology.Devices = _topoDevices;
        // Kamera tamponu: cihazın yanında çubuk ve süre
        Topology.Buffers = (c?.BufferStatus ?? []).ToDictionary(b => b.BusId, b => (b.DepthMs / 1000, b.LimitMs > 0 ? b.DepthMs / b.LimitMs : 0));
        Topology.EmptyText = "No USB devices found on this PC";
        Topology.SelectedId = SelectedBus;
        Topology.Invalidate();
    }

    async Task RefreshDevicesAsync()
    {
        if (_refreshing || Quitting || !_usbipd.Exists) return;
        _refreshing = true;
        try
        {
            (_devices, _listError) = await _usbipd.ListAsync();
            _rules = await _usbipd.PoliciesAsync();
            RenderGrid();
        }
        catch (Exception e) { Log("List error: " + e.Message); }
        finally { _refreshing = false; }
    }

    void RenderGrid()
    {
        var allowedPorts = _rules.Where(r => r.Operation.Equals("AutoBind", StringComparison.OrdinalIgnoreCase)).Select(r => r.BusId).ToHashSet();
        var topo = new List<TopoNode>();
        BeginGridRows();
        foreach (var d in _devices.OrderBy(d => d.BusId))
        {
            string state; Color color;
            if (d.Faulty) { state = "● Not recognized — unplug and plug back in"; color = Theme.Red; }
            else if (d.InUse) { state = "● In use on the server — don't unplug"; color = Theme.Green; }
            else if (d.Forced) { state = "● Force shared — unavailable on this PC, server can attach"; color = Theme.Accent; }
            else if (d.Shared || d.Allowed || allowedPorts.Contains(d.BusId)) { state = "● Shared — server can attach"; color = Theme.Accent; }
            else { state = "On this PC (not shared)"; color = Theme.Muted; }
            var i = Grid.Rows.Add(d.Type.Glyph, d.BusId, d.Description, d.VidPid, state);
            topo.Add(new TopoNode(d.BusId, d.Description.Split(',')[0],
                d.Faulty ? "Not recognized" : d.InUse ? "In use on server" : d.Forced ? "Force shared" : color == Theme.Accent ? "Shared" : "Not shared",
                d.Type.Glyph, color, d.InUse));
            Grid.Rows[i].Tag = d.BusId;
            Grid.Rows[i].Cells["state"].Style.ForeColor = color;
            Grid.Rows[i].Cells["ikon"].Style.ForeColor = color == Theme.Muted ? Theme.Muted : color;
        }
        EndGridRows();
        _topoDevices = topo;
        RenderPorts();
        SectionTitle.Text = _listError is not null ? "Couldn't get the USB device list: " + _listError : "USB devices on this PC";
        UpdateActions();
    }

    protected override void OnSelectionChanged() => UpdateActions();

    void UpdateActions()
    {
        var bus = SelectedBus;
        var allowed = bus is not null && _rules.Any(r => r.BusId == bus);
        var dev = _devices.FirstOrDefault(d => d.BusId == bus);
        _share.Enabled = !_acting && bus is not null && !allowed;
        _force.Enabled = !_acting && dev is { Faulty: false, InUse: false, Forced: false };
        _unshare.Enabled = !_acting && bus is not null && (allowed || dev is { Shared: true }) && dev is not { InUse: true };
    }

    async Task ShareSelectedAsync()
    {
        if (SelectedBus is not { } bus) return;
        var dev = _devices.FirstOrDefault(d => d.BusId == bus);
        if (MessageBox.Show(this, $"Share port {bus}?\n\n{dev?.Description}\n\nAny device plugged into this port can go to the server and can't be used on this PC while attached. " +
                "Don't choose a keyboard, mouse or camera port.", "USBReDirector", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        await Run($"Sharing port {bus}", () => _usbipd.AllowPortAsync(bus));
    }

    /// <summary>Port kuralları tablosu ve port seçme listesi.</summary>
    void RenderPorts()
    {
        var rules = _rules.Where(r => r.Operation.Equals("AutoBind", StringComparison.OrdinalIgnoreCase)).ToList();
        var selectedGuid = _portGrid.SelectedRows.Count == 1 ? (_portGrid.SelectedRows[0].Tag as PolicyRule)?.Guid : null;
        _portGrid.Rows.Clear();
        foreach (var r in rules.OrderBy(r => r.BusId))
        {
            var dev = r.BusId.Length > 0 ? _devices.FirstOrDefault(d => d.BusId == r.BusId) : _devices.FirstOrDefault(d => d.VidPid.Equals(r.VidPid, StringComparison.OrdinalIgnoreCase));
            string state; Color color;
            if (dev is null) { state = "Empty — a device plugged in here will be shared"; color = Theme.Muted; }
            else if (dev.Faulty) { state = "● Plugged-in device not recognized"; color = Theme.Red; }
            else if (dev.InUse) { state = "● In use on the server"; color = Theme.Green; }
            else if (dev.Forced) { state = "● Force shared"; color = Theme.Accent; }
            else { state = "● Shared — server can attach"; color = Theme.Accent; }
            var i = _portGrid.Rows.Add(r.BusId.Length > 0 ? r.BusId : "device " + r.VidPid, dev?.Description ?? "—", state);
            _portGrid.Rows[i].Tag = r;
            _portGrid.Rows[i].Cells["state"].Style.ForeColor = color;
            if (r.Guid == selectedGuid) _portGrid.Rows[i].Selected = true;
        }
        if (selectedGuid is null) _portGrid.ClearSelection();
        _portRemove.Enabled = !_acting && _portGrid.SelectedRows.Count == 1;

        // Seçme listesi: kuralı olmayan portlardaki takılı cihazlar (yalnız değiştiğinde yenilenir; yazılan metin korunur)
        var ruled = rules.Select(r => r.BusId).ToHashSet();
        var items = _devices.Where(d => !ruled.Contains(d.BusId)).OrderBy(d => d.BusId).Select(d => $"{d.BusId}   ·   {d.Description}").ToList();
        var key = string.Join("|", items);
        if (key != _portItemsKey)
        {
            var text = _portPick.Text;
            _portPick.Items.Clear(); _portPick.Items.AddRange([.. items]);
            _portPick.Text = text; _portItemsKey = key;
        }
    }

    async Task AddPortRuleAsync()
    {
        var m = System.Text.RegularExpressions.Regex.Match(_portPick.Text, @"^\s*(\d+-\d+(?:\.\d+)*)\b");
        if (!m.Success)
        {
            MessageBox.Show(this, "No port number found. Pick a device from the list, or type the number in the form 2-1.", "USBReDirector");
            return;
        }
        var bus = m.Groups[1].Value;
        if (_rules.Any(r => r.BusId == bus)) { Log($"Port {bus} already has a rule"); return; }
        var dev = _devices.FirstOrDefault(d => d.BusId == bus);
        var risky = dev is not null && dev.Type.Kind is "Keyboard" or "Mouse" or "Keyboard/mouse" or "Camera" or "Bluetooth";
        var msg = $"Any device plugged into port {bus} can go to the server and can't be used on this PC while attached." +
                  (dev is null ? "\n\nThis port is currently empty." : $"\n\nCurrently plugged in: {dev.Description} ({dev.Type.Kind}).") +
                  (risky ? "\n\nCAUTION: The device on this port may be one this PC uses itself; if shared, it will disconnect here." : "") +
                  "\n\nAdd the rule? (Administrator permission required)";
        if (MessageBox.Show(this, msg, "USBReDirector", MessageBoxButtons.YesNo, risky ? MessageBoxIcon.Warning : MessageBoxIcon.Question) != DialogResult.Yes) return;
        await Run($"Adding a rule for port {bus}", () => _usbipd.AllowPortAsync(bus));
        _portPick.Text = "";
    }

    async Task RemovePortRuleAsync()
    {
        if (_portGrid.SelectedRows.Count != 1 || _portGrid.SelectedRows[0].Tag is not PolicyRule rule) return;
        var dev = rule.BusId.Length > 0 ? _devices.FirstOrDefault(d => d.BusId == rule.BusId) : null;
        if (dev is { InUse: true })
        {
            MessageBox.Show(this, $"{dev.Description} is in use on the server. Detach it on the server first.", "USBReDirector");
            return;
        }
        if (MessageBox.Show(this, $"Remove the rule for {(rule.BusId.Length > 0 ? "port " + rule.BusId : "this device")}?" +
                (dev is { Shared: true, Forced: false } ? $"\n\nThe currently plugged-in {dev.Description} will also stop being shared." : "") +
                (dev is { Forced: true } ? $"\n\n{dev.Description} is force shared; that setting belongs to the device, so it stays as is." : ""),
                "USBReDirector", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        await Run($"Removing the rule for {rule.BusId}", async () =>
        {
            var code = await Tool.RunElevatedAsync(_usbipd.Exe, $"policy remove --guid {rule.Guid}");
            if (code == 0 && dev is { Shared: true, Forced: false }) code = await _usbipd.UnbindAsync(dev.BusId);
            return code;
        });
    }

    async Task ForceSelectedAsync()
    {
        if (SelectedBus is not { } bus) return;
        var dev = _devices.FirstOrDefault(d => d.BusId == bus);
        if (MessageBox.Show(this,
                $"Force share {dev?.Description} ({bus})?\n\n" +
                "The device is never handed to this PC's drivers: apps here (iTunes, Apple services, Photos, Phone Link, etc.) " +
                "can't open it and block the transfer, but the device can't be used on this PC either.\n\n" +
                "You usually need to unplug the device and plug it back in for this to take effect. To undo, select \"Stop sharing\".",
                "USBReDirector", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        await Run($"Force sharing {bus}", () => _usbipd.ForceBindAsync(bus));
        if (_devices.FirstOrDefault(d => d.BusId == bus) is { Forced: true })
            Log($"{bus} is force shared. If the device is still open on this PC, unplug it and plug it back into the same port.");
        else
            Log($"Couldn't force share {bus}; the device may be attaching to the server right now. Try again in a few seconds.");
    }

    async Task UnshareSelectedAsync()
    {
        if (SelectedBus is not { } bus) return;
        await Run($"Stopping sharing for {bus}", async () =>
        {
            var code = await _usbipd.DisallowPortAsync(bus);
            if (_devices.Any(d => d.BusId == bus && d.Shared)) code = await _usbipd.UnbindAsync(bus);
            return code;
        });
    }

    async Task Run(string what, Func<Task<int>> action)
    {
        _acting = true; UpdateActions(); Log(what + " (administrator permission required)");
        try
        {
            var code = await action();
            Log(code == 0 ? what + ": done" : code == -1223 ? what + ": administrator permission denied" : $"{what}: error code {code}");
        }
        catch (Exception e) { Log(what + ": " + e.Message); }
        finally { _acting = false; await RefreshDevicesAsync(); }
    }

    protected override Task ShutdownAsync() { _highSpeed.Dispose(); return StopClientAsync(); }
}

using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace Redirector.App;

/// <summary>Windows 11 Fluent açık tema: açık gri zemin, beyaz yuvarlak kartlar, mavi vurgu, Segoe Fluent Icons.</summary>
public static class Theme
{
    public static readonly Color Background = Color.FromArgb(243, 243, 243);
    public static readonly Color Surface = Color.White;
    public static readonly Color Border = Color.FromArgb(229, 229, 229);
    public static readonly Color ControlBorder = Color.FromArgb(209, 209, 209);
    public static readonly Color Text = Color.FromArgb(27, 27, 27);
    public static readonly Color Muted = Color.FromArgb(97, 97, 97);
    public static readonly Color Accent = Color.FromArgb(15, 108, 189);
    public static readonly Color AccentHover = Color.FromArgb(17, 94, 163);
    public static readonly Color AccentPressed = Color.FromArgb(12, 59, 94);
    public static readonly Color AccentBg = Color.FromArgb(235, 243, 252);
    // Anlam renkleri (metin) ve açık zeminleri
    public static readonly Color Green = Color.FromArgb(16, 124, 16);
    public static readonly Color GreenBg = Color.FromArgb(223, 246, 221);
    public static readonly Color Amber = Color.FromArgb(157, 93, 0);
    public static readonly Color AmberBg = Color.FromArgb(255, 244, 206);
    public static readonly Color Red = Color.FromArgb(196, 43, 28);
    public static readonly Color RedBg = Color.FromArgb(253, 231, 233);
    public static readonly Color Selection = AccentBg;

    public static Color TintFor(Color c) =>
        c == Green ? GreenBg : c == Amber ? AmberBg : c == Red ? RedBg : c == Accent ? AccentBg : Color.FromArgb(240, 240, 240);

    static readonly string UiFamily = Installed("Segoe UI Variable Text") ? "Segoe UI Variable Text" : "Segoe UI";
    static readonly string DisplayFamily = Installed("Segoe UI Variable Display Semib") ? "Segoe UI Variable Display Semib" : "Segoe UI Semibold";
    static readonly string IconFamily = Installed("Segoe Fluent Icons") ? "Segoe Fluent Icons" : "Segoe MDL2 Assets";

    static bool Installed(string family)
    {
        using var fonts = new InstalledFontCollection();
        return fonts.Families.Any(f => f.Name.Equals(family, StringComparison.OrdinalIgnoreCase));
    }

    public static Font Ui(float size, FontStyle style = FontStyle.Regular) =>
        style.HasFlag(FontStyle.Bold) ? new(DisplayFamily, size, style & ~FontStyle.Bold) : new(UiFamily, size, style);
    public static Font Display(float size) => new(DisplayFamily, size);
    public static Font Icon(float size) => new(IconFamily, size);

    /// <summary>Segoe Fluent Icons kod noktaları.</summary>
    public static class Glyph
    {
        public const string Usb = "", Camera = "", Drive = "", Connect = "", Link = "",
            Copy = "", Check = "", Warning = "", Error = "", Sync = "", Lock = "",
            Pc = "", Laptop = "", Keyboard = "", Print = "", Info = "", Cancel = "",
            Refresh = "", Paste = "", Shield = "";

        /// <summary>Cihaz türüne göre simge (sunucudaki "TÜR" metni ya da istemcideki aygıt açıklamasından).</summary>
        public static string ForDevice(string text) =>
            text.Contains("kamera", StringComparison.OrdinalIgnoreCase) || text.Contains("cam", StringComparison.OrdinalIgnoreCase) ? Camera :
            text.Contains("Depolama", StringComparison.OrdinalIgnoreCase) || text.Contains("Storage", StringComparison.OrdinalIgnoreCase) || text.Contains("Flash", StringComparison.OrdinalIgnoreCase) ? Usb :
            text.Contains("klavye", StringComparison.OrdinalIgnoreCase) || text.Contains("Keyboard", StringComparison.OrdinalIgnoreCase) || text.Contains("HID", StringComparison.OrdinalIgnoreCase) ? Keyboard :
            text.Contains("Yazıcı", StringComparison.OrdinalIgnoreCase) || text.Contains("Print", StringComparison.OrdinalIgnoreCase) ? Print :
            text.Contains("Bluetooth", StringComparison.OrdinalIgnoreCase) ? "" : Connect;
    }

    /// <summary>Birincil (mavi dolgu) ya da ikincil (beyaz, ince kenarlık) Fluent düğme. Ikincil renk parametresi geriye uyumluluk içindir.</summary>
    public static FluentButton MakeButton(string title, Color color, int width, string? glyph = null) =>
        new() { Text = title, Width = width, Primary = color == Green, Glyph = glyph };

    public static DataGridView MakeGrid()
    {
        var g = new DataGridView
        {
            Dock = DockStyle.Fill, BackgroundColor = Surface, BorderStyle = BorderStyle.None, ReadOnly = true,
            AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false, RowHeadersVisible = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = false, EnableHeadersVisualStyles = false, GridColor = Color.FromArgb(240, 240, 240), Margin = Padding.Empty,
            CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal, ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None,
            ColumnHeadersHeight = 34, ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
        };
        g.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = Surface, ForeColor = Muted, Font = Ui(8.5f), Padding = new Padding(8, 0, 0, 0),
            SelectionBackColor = Surface, SelectionForeColor = Muted,
        };
        g.DefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = Surface, ForeColor = Text, SelectionBackColor = Selection, SelectionForeColor = Text,
            Padding = new Padding(8, 0, 0, 0), Font = Ui(9.5f),
        };
        g.RowTemplate.Height = 40;
        return g;
    }

    /// <summary>Tablonun başına cihaz simgesi sütunu ekler.</summary>
    public static void AddIconColumn(DataGridView g)
    {
        var col = new DataGridViewTextBoxColumn { Name = "ikon", HeaderText = "", FillWeight = 14, MinimumWidth = 34 };
        col.DefaultCellStyle = new DataGridViewCellStyle(g.DefaultCellStyle) { Font = Icon(13), Alignment = DataGridViewContentAlignment.MiddleCenter, Padding = Padding.Empty };
        g.Columns.Add(col);
    }

    /// <summary>Bağlantı kartındaki başlık + değer çifti (ör. "İnternet adresi" / "203.0.113.10:47240").</summary>
    public static (Panel Panel, Label Value) MakeField(string caption, int width)
    {
        var panel = new Panel { Width = width, Height = 50, Margin = new Padding(0, 0, 16, 0), BackColor = Color.Transparent };
        panel.Controls.Add(new Label { Text = caption, ForeColor = Muted, Font = Ui(8.5f), AutoSize = true, Location = new Point(0, 3), BackColor = Color.Transparent });
        var value = new Label { Text = "—", ForeColor = Text, Font = Display(13), AutoSize = true, Location = new Point(0, 21), BackColor = Color.Transparent };
        panel.Controls.Add(value);
        return (panel, value);
    }

    public static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var p = new GraphicsPath(); var d = radius * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure(); return p;
    }

    public static string Rate(double bytesPerSecond) =>
        bytesPerSecond >= 1e6 ? $"{bytesPerSecond / 1e6:0.00} MB/s" : bytesPerSecond >= 1e3 ? $"{bytesPerSecond / 1e3:0} KB/s" : $"{bytesPerSecond:0} B/s";

    public static string Bytes(long b) =>
        b >= 1L << 30 ? $"{b / (double)(1L << 30):0.00} GB" : b >= 1 << 20 ? $"{b / (double)(1 << 20):0.0} MB" : $"{b / 1024.0:0} KB";

    public static string Since(DateTimeOffset? t)
    {
        if (t is null) return "—";
        var d = DateTimeOffset.Now - t.Value;
        return d.TotalHours >= 1 ? $"{(int)d.TotalHours} h {d.Minutes} min" : d.TotalMinutes >= 1 ? $"{(int)d.TotalMinutes} min {d.Seconds} s" : $"{d.Seconds} s";
    }
}

/// <summary>Beyaz, 8 px yuvarlak köşeli, ince kenarlıklı kart. İçindeki denetimler saydam zeminle çizilir.</summary>
public class Card : Panel
{
    public Card()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Background; Padding = new Padding(14, 10, 14, 10); Margin = new Padding(0, 0, 0, 10);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = Theme.Rounded(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 8);
        using var fill = new SolidBrush(Theme.Surface); using var pen = new Pen(Theme.Border);
        e.Graphics.FillPath(fill, path); e.Graphics.DrawPath(pen, path);
    }
}

/// <summary>Fluent düğme: birincil = mavi dolgu + beyaz yazı; ikincil = beyaz + ince gri kenarlık. Devre dışı hali soluk.</summary>
public sealed class FluentButton : Button
{
    bool _hover, _down, _primary;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool Primary { get => _primary; set { _primary = value; Invalidate(); } }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public string? Glyph { get; set; }

    public FluentButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0; Cursor = Cursors.Hand;
        Height = 34; Margin = new Padding(0, 6, 8, 6); Font = Theme.Ui(9.5f);
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = _down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor is { A: > 0 } pb ? pb : Theme.Surface);
        if (Parent is Card) g.Clear(Theme.Surface);
        Color fill, border, text;
        if (!Enabled) { fill = Color.FromArgb(245, 245, 245); border = Theme.Border; text = Color.FromArgb(160, 160, 160); }
        else if (Primary) { fill = _down ? Theme.AccentPressed : _hover ? Theme.AccentHover : Theme.Accent; border = fill; text = Color.White; }
        else { fill = _down ? Color.FromArgb(240, 240, 240) : _hover ? Color.FromArgb(249, 249, 249) : Color.White; border = Theme.ControlBorder; text = Theme.Text; }
        using (var path = Theme.Rounded(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 4))
        using (var b = new SolidBrush(fill)) using (var p = new Pen(border)) { g.FillPath(b, path); g.DrawPath(p, path); }

        var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
        if (Glyph is null) { TextRenderer.DrawText(g, Text, Font, ClientRectangle, text, flags | TextFormatFlags.HorizontalCenter); return; }
        using var icon = Theme.Icon(10.5f);
        var tw = TextRenderer.MeasureText(g, Text, Font, Size, flags).Width; const int gw = 16, gap = 7;
        var x = (Width - (gw + gap + tw)) / 2;
        TextRenderer.DrawText(g, Glyph, icon, new Rectangle(x, 0, gw, Height), text, flags | TextFormatFlags.HorizontalCenter);
        TextRenderer.DrawText(g, Text, Font, new Rectangle(x + gw + gap, 0, tw + 4, Height), text, flags);
    }
}

/// <summary>Yuvarlak, açık zeminli durum rozeti (ör. "Otomatik bağla açık").</summary>
public sealed class Pill : Control
{
    Color _tone = Theme.Green;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Color Tone { get => _tone; set { _tone = value; Invalidate(); } }

    public Pill()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        Font = Theme.Ui(9f); Height = 26; BackColor = Color.Transparent;
    }

    protected override void OnTextChanged(EventArgs e) { Width = TextRenderer.MeasureText(Text, Font).Width + 24; Visible = Text.Length > 0; Invalidate(); base.OnTextChanged(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = Theme.Rounded(new RectangleF(0, 0, Width - 1, Height - 1), (Height - 1) / 2f);
        using var b = new SolidBrush(Theme.TintFor(_tone));
        e.Graphics.FillPath(b, path);
        TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, _tone, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
    }
}

/// <summary>Açık renkli daire içinde simge (durum kartının solundaki işaret).</summary>
public sealed class IconCircle : Control
{
    Color _tone = Theme.Amber; string _glyph = Theme.Glyph.Sync;
    public void Set(Color tone, string glyph) { if (tone == _tone && glyph == _glyph) return; _tone = tone; _glyph = glyph; Invalidate(); }

    public IconCircle()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
        Size = new Size(44, 44); BackColor = Color.Transparent;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var b = new SolidBrush(Theme.TintFor(_tone));
        e.Graphics.FillEllipse(b, 0, 0, Width - 1, Height - 1);
        using var f = Theme.Icon(15);
        TextRenderer.DrawText(e.Graphics, _glyph, f, ClientRectangle, _tone, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
}

/// <summary>
/// Ortak pencere iskeleti (Fluent): başlık, durum kartı, bağlantı kartı, işlem düğmeleri, cihaz kartı, bilgi, günlük kartı, alt bilgi.
/// Kapat düğmesi pencereyi tepsiye gizler; çıkış tepsi menüsünden ya da --kapat ile yapılır.
/// </summary>
public abstract class ShellForm : Form
{
    protected readonly Label Headline, Detail, Info, Footer, SectionTitle;
    protected readonly FlowLayoutPanel Actions;
    /// <summary>Bağlantı kartı içeriği: sunucuda adresler + bağlantı kodu; istemcide adres girişi.</summary>
    protected readonly FlowLayoutPanel ConnectionBar;
    protected readonly DataGridView Grid;
    /// <summary>Cihaz kartındaki bağlantı haritası (varsayılan görünüm); "Liste" ile tabloya geçilir.</summary>
    protected readonly TopologyView Topology;
    /// <summary>Cihaz kartındaki görünümler (Harita, Liste ve alt sınıfların eklediği): düğme + içerik.</summary>
    readonly List<(FluentButton Button, Control View)> _views = [];
    readonly FlowLayoutPanel _viewToggle;
    readonly Card _deviceCard;
    protected readonly TextBox LogBox;
    protected readonly NotifyIcon Tray;
    protected readonly ContextMenuStrip TrayMenu = new();
    protected readonly Pill StatusPill;
    readonly IconCircle _statusIcon;
    protected bool Quitting;
    readonly string? _screenshot;
    readonly System.Collections.Concurrent.ConcurrentQueue<string> _logQueue = new();

    protected ShellForm(string title, string? screenshot)
    {
        _screenshot = screenshot;
        Text = "USBReDirector — " + title; Size = new Size(1100, 860); MinimumSize = new Size(920, 720);
        StartPosition = FormStartPosition.CenterScreen; BackColor = Theme.Background; ForeColor = Theme.Text;
        Font = Theme.Ui(9.5f); AutoScaleMode = AutoScaleMode.Dpi; DoubleBuffered = true; Icon = RoleIcon();

        // Pencere içi logo başlığı yok: uygulama adı ve rol simgesi başlık çubuğunda
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(20, 14, 20, 10), ColumnCount = 1, RowCount = 7, BackColor = Theme.Background };
        foreach (var h in new[] { 86f, 74f, 50f }) root.RowStyles.Add(new RowStyle(SizeType.Absolute, h));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        foreach (var h in new[] { 46f, 100f, 24f }) root.RowStyles.Add(new RowStyle(SizeType.Absolute, h));
        Controls.Add(root);


        // Durum kartı: simge dairesi + başlık/ayrıntı + rozet
        var status = new Card { Dock = DockStyle.Fill, Padding = new Padding(16, 12, 16, 12) };
        var statusGrid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, BackColor = Color.Transparent, Margin = Padding.Empty };
        statusGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 58)); statusGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); statusGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        statusGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); // simge ve rozet dikeyde ortalanır, kesilmez
        _statusIcon = new IconCircle { Anchor = AnchorStyles.Left, Margin = Padding.Empty };
        var texts = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent, Margin = new Padding(0, 4, 0, 0) };
        Headline = new Label { Text = "Starting…", Font = Theme.Display(14), ForeColor = Theme.Text, AutoSize = false, Dock = DockStyle.Top, Height = 30, BackColor = Color.Transparent, AutoEllipsis = true };
        Detail = new Label { Text = "", ForeColor = Theme.Muted, Font = Theme.Ui(9.5f), Dock = DockStyle.Top, Height = 24, BackColor = Color.Transparent, AutoEllipsis = true };
        texts.Controls.Add(Detail); texts.Controls.Add(Headline);
        StatusPill = new Pill { Anchor = AnchorStyles.Right, Margin = new Padding(8, 0, 0, 0), Visible = false };
        statusGrid.Controls.Add(_statusIcon, 0, 0); statusGrid.Controls.Add(texts, 1, 0); statusGrid.Controls.Add(StatusPill, 2, 0);
        status.Controls.Add(statusGrid);
        root.Controls.Add(status, 0, 0);

        // Bağlantı kartı
        var conn = new Card { Dock = DockStyle.Fill, Padding = new Padding(16, 8, 12, 6) };
        ConnectionBar = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, BackColor = Color.Transparent, Margin = Padding.Empty };
        conn.Controls.Add(ConnectionBar);
        root.Controls.Add(conn, 0, 1);

        Actions = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty };
        root.Controls.Add(Actions, 0, 2);

        // Cihaz kartı: başlık + Harita/Liste geçişi + içerik
        var devices = new Card { Dock = DockStyle.Fill, Padding = new Padding(10, 6, 10, 8) };
        Grid = Theme.MakeGrid();
        Topology = new TopologyView { Dock = DockStyle.Fill };
        var head = new Panel { Dock = DockStyle.Top, Height = 38, BackColor = Color.Transparent };
        SectionTitle = new Label { ForeColor = Theme.Text, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = Theme.Display(10.5f), BackColor = Color.Transparent, Padding = new Padding(4, 0, 0, 0) };
        _viewToggle = new FlowLayoutPanel { Dock = DockStyle.Right, Width = 0, WrapContents = false, BackColor = Color.Transparent, Margin = Padding.Empty };
        head.Controls.Add(SectionTitle); head.Controls.Add(_viewToggle);
        _deviceCard = devices;
        devices.Controls.Add(head);
        root.Controls.Add(devices, 0, 3);
        AddView("Map", "", Topology, 100);
        AddView("List", "", Grid, 100);
        Grid.SelectionChanged += (_, _) => OnGridSelectionChanged();
        Topology.DeviceSelected += SelectDevice;
        ShowView(0);

        Info = new Label { Dock = DockStyle.Fill, ForeColor = Theme.Muted, Font = Theme.Ui(9f), Padding = new Padding(2, 4, 0, 0) };
        root.Controls.Add(Info, 0, 4);

        // Günlük kartı
        var logCard = new Card { Dock = DockStyle.Fill, Padding = new Padding(12, 8, 6, 8) };
        LogBox = new TextBox
        {
            Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BackColor = Theme.Surface,
            ForeColor = Theme.Muted, BorderStyle = BorderStyle.None, Font = new Font("Cascadia Mono", 8.5f), WordWrap = false,
        };
        if (LogBox.Font.Name != "Cascadia Mono") LogBox.Font = new Font("Consolas", 8.5f);
        logCard.Controls.Add(LogBox);
        root.Controls.Add(logCard, 0, 5);

        Footer = new Label { Dock = DockStyle.Fill, ForeColor = Theme.Muted, Font = Theme.Ui(8.5f), TextAlign = ContentAlignment.MiddleLeft };
        root.Controls.Add(Footer, 0, 6);

        Tray = new NotifyIcon { Text = "USBReDirector", Icon = RoleIcon(), ContextMenuStrip = TrayMenu, Visible = screenshot is null };
        Tray.DoubleClick += (_, _) => ShowWindow();
        FormClosing += (_, e) => { if (!Quitting && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); } };
        FormClosed += (_, _) => { Tray.Visible = false; Tray.Dispose(); };

        var uiTimer = new System.Windows.Forms.Timer { Interval = 1000 };
        uiTimer.Tick += (_, _) => { DrainLog(); OnTick(); };
        Shown += (_, _) => { ShowView(Math.Clamp(StartView, 0, _views.Count - 1)); uiTimer.Start(); OnTick(); if (_screenshot is not null) _ = TakeScreenshotAsync(); };

        // "USBReDirector --kapat [rol]" bu olayı tetikler: düzgün kapanış (cihazlar ayrılır, UPnP eşlemesi silinir).
        // Olaylar role göredir: aynı bilgisayardaki öteki rolün kopyası etkilenmez.
        var rol = GetType().Name == "ServerForm" ? "sunucu" : "istemci";
        var quitSignal = new EventWaitHandle(false, EventResetMode.AutoReset, Program.QuitEventName(rol));
        var watcher = new Thread(() => { quitSignal.WaitOne(); try { BeginInvoke(async () => await QuitAsync()); } catch (InvalidOperationException) { } })
            { IsBackground = true, Name = "kapat-sinyali" };
        watcher.Start();
        // İkinci açılış (ör. Başlat menüsü kısayolu, program tepsideyken) bu olayla pencereyi öne getirir
        var showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, Program.ShowEventName(rol));
        var showWatcher = new Thread(() => { while (true) { showSignal.WaitOne(); try { BeginInvoke(ShowWindow); } catch (InvalidOperationException) { return; } } })
            { IsBackground = true, Name = "goster-sinyali" };
        showWatcher.Start();
        // --gizli (oturum açılışında otomatik başlatma): pencere bir kez gösterilip hemen gizlenir; zamanlayıcı Shown'da
        // başladığı için hiç gösterilmeyen form çalışmaz. Opacity 0 görünür bir parlamayı önler.
        Load += (_, _) => { if (StartHidden) Opacity = 0; };
        Shown += (_, _) => { if (StartHidden) BeginInvoke(() => { Hide(); Opacity = 1; }); };
    }

    /// <summary>Açılışta pencereyi gösterme, yalnız tepsi simgesi (oturum açılışında otomatik başlatma).</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool StartHidden { get; set; }

    /// <summary>Rol simgesi (gömülü kaynak): sunucu = mavi + ekran rozeti, istemci = yeşil + yukarı ok rozeti.</summary>
    Icon RoleIcon()
    {
        var name = GetType().Name == "ServerForm" ? "sunucu.ico" : GetType().Name == "ClientForm" ? "istemci.ico" : "usbredirector.ico";
        using var stream = typeof(ShellForm).Assembly.GetManifestResourceStream(name);
        return stream is null ? SystemIcons.Application : new Icon(stream);
    }

    /// <summary>Saniyede bir UI iş parçacığında çağrılır.</summary>
    protected abstract void OnTick();

    protected bool MapVisible => Topology.Visible;

    // Seçili cihaz (port) listeden ayrı tutulur: gizli, hiç gösterilmemiş DataGridView satır seçimini tutmuyor;
    // harita varsayılan görünüm olunca haritada tıklanan cihaz seçilmiyordu.
    string? _selectedBus;
    bool _syncingGrid;
    protected string? SelectedBus => _selectedBus;

    /// <summary>Seçim değişince çağrılır (düğmelerin etkinliği).</summary>
    protected virtual void OnSelectionChanged() { }

    protected void SelectDevice(string? id)
    {
        _selectedBus = id;
        SyncGridSelection();
        Topology.SelectedId = id; Topology.Invalidate();
        OnSelectionChanged();
    }

    /// <summary>Liste satırlarını yeniden yazmadan önce: satırları siler, aradaki seçim olaylarını yok sayar.</summary>
    protected void BeginGridRows()
    {
        _syncingGrid = true;
        Grid.Rows.Clear();
    }

    /// <summary>Satırlar yazıldıktan sonra: seçim korunur, seçili cihaz artık yoksa seçim kalkar.</summary>
    protected void EndGridRows()
    {
        _syncingGrid = false;
        if (_selectedBus is not null && Grid.Rows.Cast<DataGridViewRow>().All(r => (string?)r.Tag != _selectedBus)) _selectedBus = null;
        SyncGridSelection();
        Topology.SelectedId = _selectedBus;
    }

    void SyncGridSelection()
    {
        _syncingGrid = true;
        try
        {
            // Her satıra Selected = false atanmaz: tek seçimli listede seçili satırdan sonraki satıra false atamak seçimi siliyor
            Grid.ClearSelection();
            if (_selectedBus is not null && Grid.Rows.Cast<DataGridViewRow>().FirstOrDefault(r => (string?)r.Tag == _selectedBus) is { } row) row.Selected = true;
        }
        finally { _syncingGrid = false; }
    }

    void OnGridSelectionChanged()
    {
        if (_syncingGrid || !Grid.Visible) return;
        var id = Grid.SelectedRows.Count == 1 ? Grid.SelectedRows[0].Tag as string : null;
        if (id == _selectedBus) return;
        _selectedBus = id;
        Topology.SelectedId = id; Topology.Invalidate();
        OnSelectionChanged();
    }

    /// <summary>Cihaz kartına yeni bir görünüm ve onu açan düğmeyi ekler (ör. istemcide "Paylaşılan portlar").</summary>
    protected void AddView(string title, string glyph, Control view, int width)
    {
        var index = _views.Count;
        var btn = new FluentButton { Text = title, Glyph = glyph, Width = width, Height = 30, Margin = new Padding(index == 0 ? 0 : 6, 4, 0, 0) };
        btn.Click += (_, _) => ShowView(index);
        _viewToggle.Controls.Add(btn);
        _viewToggle.Width += width + (index == 0 ? 0 : 6);
        view.Dock = DockStyle.Fill; view.Visible = false;
        _deviceCard.Controls.Add(view);
        view.BringToFront(); // başlık şeridinin altını doldursun
        _views.Add((btn, view));
    }

    /// <summary>Açılışta gösterilecek görünüm (0 = Harita); --gorunum ile değiştirilir.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public int StartView { get; set; }

    protected void ShowView(int index)
    {
        // Liste ilk kez görünürken kendiliğinden ilk satırı seçebilir; o seçim yok sayılır, haritadaki seçim gösterilir
        _syncingGrid = true;
        try { for (var i = 0; i < _views.Count; i++) { _views[i].View.Visible = i == index; _views[i].Button.Primary = i == index; } }
        finally { _syncingGrid = false; }
        SyncGridSelection();
    }

    /// <summary>Herhangi bir iş parçacığından güvenle çağrılabilir; satırlar zamanlayıcıda yazılır.</summary>
    protected void Log(string line) => _logQueue.Enqueue($"{DateTime.Now:HH:mm:ss} {line}");

    void DrainLog()
    {
        var sb = new System.Text.StringBuilder();
        while (_logQueue.TryDequeue(out var l)) sb.AppendLine(l);
        if (sb.Length == 0) return;
        LogBox.AppendText(sb.ToString());
        if (LogBox.Lines.Length > 400) LogBox.Lines = LogBox.Lines[^300..];
        LogBox.SelectionStart = LogBox.TextLength; LogBox.ScrollToCaret();
    }

    protected void ShowWindow() { Opacity = 1; Show(); WindowState = FormWindowState.Normal; Activate(); }

    /// <summary>Durum kartı: başlık koyu metin; anlam (yeşil/sarı/kırmızı) soldaki simge dairesinde gösterilir.</summary>
    protected void SetHeadline(string text, Color tone, string? glyph = null)
    {
        Headline.Text = text;
        _statusIcon.Set(tone, glyph ?? (tone == Theme.Green ? Theme.Glyph.Check : tone == Theme.Red ? Theme.Glyph.Error : Theme.Glyph.Sync));
    }

    protected void SetPill(string text, Color tone) { StatusPill.Tone = tone; StatusPill.Text = text; }

    async Task TakeScreenshotAsync()
    {
        await Task.Delay(6000);
        using var bmp = new Bitmap(Width, Height);
        DrawToBitmap(bmp, new Rectangle(0, 0, Width, Height));
        bmp.Save(_screenshot!, System.Drawing.Imaging.ImageFormat.Png);
        await QuitAsync();
    }

    /// <summary>Düzgün kapanış: alt sınıf kaynaklarını bırakır (UPnP eşlemesi silinir), sonra uygulama kapanır.</summary>
    protected async Task QuitAsync()
    {
        if (Quitting) return;
        Quitting = true;
        SetHeadline("Shutting down…", Theme.Amber);
        try { await ShutdownAsync().WaitAsync(TimeSpan.FromSeconds(15)); } catch { }
        Close();
    }

    protected abstract Task ShutdownAsync();
}

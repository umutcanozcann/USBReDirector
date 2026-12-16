using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace Redirector.App;

/// <summary>Haritadaki bir uç (İnternet, karşı bilgisayar) ya da cihaz.</summary>
public sealed record TopoNode(string Id, string Title, string Subtitle, string Glyph, Color Tone, bool Active);

/// <summary>
/// Bağlantı haritası (router arayüzlerindeki topoloji görünümü gibi): ortada bu bilgisayar (mavi kutu), üstte İnternet,
/// yanda karşı bilgisayar, altta USB cihazları. Hatlar etkinse yeşil düz, değilse gri kesikli; hat üstünde simgeli rozet.
/// Cihaz dairesine tıklamak onu seçer (DeviceSelected), çift tıklamak DeviceActivated olayını tetikler.
/// </summary>
public sealed class TopologyView : Control
{
    static readonly Color ActiveLine = Color.FromArgb(156, 204, 101);
    static readonly Color IdleLine = Color.FromArgb(200, 212, 226);
    static readonly Color BoxFill = Color.FromArgb(78, 160, 232);

    public static Color FillFor(Color tone) =>
        tone == Theme.Green ? Color.FromArgb(118, 186, 64) :
        tone == Theme.Accent ? Color.FromArgb(58, 142, 230) :
        tone == Theme.Red ? Color.FromArgb(224, 83, 74) :
        tone == Theme.Amber ? Color.FromArgb(232, 163, 61) : Color.FromArgb(189, 189, 189);

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public TopoNode? Self { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public TopoNode? Internet { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public string? InternetBadge { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public TopoNode? Peer { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public string? PeerBadge { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public bool PeerOnLeft { get; set; } = true;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public IReadOnlyList<TopoNode> Devices { get; set; } = [];
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public string? SelectedId { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public string EmptyText { get; set; } = "No devices";
    /// <summary>Kamera tamponu olan cihazlar: cihaz kimliği (port) → (tampondaki süre sn, doluluk 0..1).</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public IReadOnlyDictionary<string, (double Seconds, double Fraction)> Buffers { get; set; } = new Dictionary<string, (double, double)>();

    public event Action<string?>? DeviceSelected;
    public event Action<string>? DeviceActivated;

    readonly List<(string Id, RectangleF Hit)> _hits = [];
    string? _hover;

    public TopologyView()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Surface; Font = Theme.Ui(9f);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var id = HitTest(e.Location);
        if (id != _hover) { _hover = id; Cursor = id is null ? Cursors.Default : Cursors.Hand; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e) { _hover = null; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        SelectedId = HitTest(e.Location);
        Invalidate(); DeviceSelected?.Invoke(SelectedId);
        base.OnMouseClick(e);
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        if (HitTest(e.Location) is { } id) DeviceActivated?.Invoke(id);
        base.OnMouseDoubleClick(e);
    }

    string? HitTest(Point p) => _hits.FirstOrDefault(h => h.Hit.Contains(p)).Id;

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        g.Clear(BackColor); _hits.Clear();
        if (Self is null) return;

        float w = Width, h = Height;
        var boxW = Math.Min(300f, w * 0.42f); const float boxH = 78;
        var box = new RectangleF((w - boxW) / 2, Math.Max(108, h * 0.30f), boxW, boxH);
        var inetC = new PointF(w / 2, 40);
        var peerC = new PointF(PeerOnLeft ? Math.Max(70, box.Left - 150) : Math.Min(w - 70, box.Right + 150), box.Top + boxH / 2);

        // İnternet ↔ bu bilgisayar (üstten dik)
        if (Internet is not null)
        {
            DrawLine(g, Internet.Active, new PointF(inetC.X, inetC.Y + 28), new PointF(inetC.X, box.Top));
            if (InternetBadge is not null) Badge(g, new PointF(inetC.X, (inetC.Y + 28 + box.Top) / 2), Theme.Glyph.Link, Internet.Active, InternetBadge, labelRight: true);
            Circle(g, inetC, 27, Internet, labelBelow: false, labelLeft: !PeerOnLeft);
        }

        // Karşı bilgisayar ↔ İnternet (köşeli hat: yatay sonra dik)
        if (Peer is not null)
        {
            var corner = new PointF(peerC.X, inetC.Y);
            DrawPolyline(g, Peer.Active, [new PointF(peerC.X, peerC.Y - 28), corner, new PointF(inetC.X + (PeerOnLeft ? -27 : 27), inetC.Y)]);
            if (PeerBadge is not null) Badge(g, new PointF(peerC.X, (inetC.Y + peerC.Y - 28) / 2), Theme.Glyph.Lock, Peer.Active, PeerBadge, labelRight: PeerOnLeft);
            Circle(g, peerC, 28, Peer, labelBelow: true);
        }

        // Bu bilgisayar: mavi yuvarlak kutu
        using (var path = Theme.Rounded(box, 12)) using (var b = new SolidBrush(BoxFill)) g.FillPath(b, path);
        using (var vents = new Pen(Color.FromArgb(120, 255, 255, 255), 2))
            for (var i = 0; i < 4; i++) { var y = box.Top + 22 + i * 10; g.DrawLine(vents, box.Left + 6, y, box.Left + 14, y); g.DrawLine(vents, box.Right - 14, y, box.Right - 6, y); }
        using (var icon = Theme.Icon(20)) TextRenderer.DrawText(g, Self.Glyph, icon, Rectangle.Round(new RectangleF(box.Left + 22, box.Top, 40, boxH)), Color.White, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
        using (var tf = Theme.Display(12)) TextRenderer.DrawText(g, Self.Title, tf, Rectangle.Round(new RectangleF(box.Left + 66, box.Top + 14, boxW - 80, 26)), Color.White, TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
        using (var sf = Theme.Ui(8.5f)) TextRenderer.DrawText(g, Self.Subtitle, sf, Rectangle.Round(new RectangleF(box.Left + 66, box.Top + 42, boxW - 80, 20)), Color.FromArgb(230, 242, 255), TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);

        // Cihazlar: kutunun altından ortak bir hatta, oradan her cihaza dik
        if (Devices.Count == 0)
        {
            using var ef = Theme.Ui(9f);
            TextRenderer.DrawText(g, EmptyText, ef, Rectangle.Round(new RectangleF(0, box.Bottom + 40, w, 24)), Theme.Muted, TextFormatFlags.HorizontalCenter);
            return;
        }
        var n = Devices.Count;
        var spacing = Math.Min(170f, (w - 60) / n);
        var startX = w / 2 - spacing * (n - 1) / 2;
        var busY = box.Bottom + Math.Max(22, (h - box.Bottom) * 0.18f);
        var devY = Math.Min(h - 74, busY + 52); // altında iki satır etiket için yer kalır
        for (var i = 0; i < n; i++)
        {
            var d = Devices[i]; var x = startX + spacing * i;
            var portX = box.Left + boxW * (i + 1) / (n + 1);
            DrawPolyline(g, d.Active, [new PointF(portX, box.Bottom), new PointF(portX, busY), new PointF(x, busY), new PointF(x, devY - 27)]);
            Circle(g, new PointF(x, devY), 26, d, labelBelow: true, maxLabel: spacing - 10, selectable: true);
            if (Buffers.TryGetValue(d.Id, out var buf)) BufferBar(g, new PointF(x, devY), 26, buf.Seconds, buf.Fraction);
        }
    }

    /// <summary>
    /// Kamera tamponu: dairenin sağında dikey doluluk çubuğu ve süre. Doluluk tamponun üst sınırına göre (laptop: 30 sn);
    /// renk yeşil (&lt;%30), sarı (&lt;%70), kırmızı.
    /// </summary>
    static void BufferBar(Graphics g, PointF c, float r, double seconds, double fraction)
    {
        var f = (float)Math.Clamp(fraction, 0, 1);
        var bar = new RectangleF(c.X + r + 9, c.Y - r, 8, 2 * r);
        var tone = f < 0.3f ? Theme.Green : f < 0.7f ? Theme.Amber : Theme.Red;
        using (var path = Theme.Rounded(bar, 3)) using (var bg = new SolidBrush(Color.FromArgb(235, 235, 235))) g.FillPath(bg, path);
        if (f > 0)
        {
            var fill = new RectangleF(bar.X, bar.Bottom - Math.Max(2, bar.Height * f), bar.Width, Math.Max(2, bar.Height * f));
            using var path = Theme.Rounded(fill, 3); using var fb = new SolidBrush(tone); g.FillPath(fb, path);
        }
        using (var path = Theme.Rounded(bar, 3)) using (var pen = new Pen(Theme.Border)) g.DrawPath(pen, path);
        using var lf = Theme.Ui(8.5f);
        var text = seconds < 10 ? $"{seconds:0.0} s" : $"{seconds:0} s";
        var size = TextRenderer.MeasureText(text, lf);
        TextRenderer.DrawText(g, text, lf, new Point((int)(bar.Right + 4), (int)(c.Y - size.Height / 2f)), f > 0 ? tone : Theme.Muted);
    }

    void DrawLine(Graphics g, bool active, PointF a, PointF b) => DrawPolyline(g, active, [a, b]);

    static void DrawPolyline(Graphics g, bool active, PointF[] pts)
    {
        using var pen = new Pen(active ? ActiveLine : IdleLine, active ? 2.4f : 2f) { LineJoin = LineJoin.Round };
        if (!active) pen.DashPattern = [4, 3];
        g.DrawLines(pen, pts);
    }

    void Badge(Graphics g, PointF c, string glyph, bool active, string label, bool labelRight)
    {
        const float r = 12;
        using (var b = new SolidBrush(active ? ActiveLine : IdleLine)) g.FillEllipse(b, c.X - r, c.Y - r, 2 * r, 2 * r);
        using (var f = Theme.Icon(8.5f)) TextRenderer.DrawText(g, glyph, f, Rectangle.Round(new RectangleF(c.X - r, c.Y - r, 2 * r, 2 * r)), Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        using var lf = Theme.Ui(8.5f);
        var size = TextRenderer.MeasureText(label, lf);
        var x = labelRight ? c.X + r + 8 : c.X - r - 8 - size.Width;
        TextRenderer.DrawText(g, label, lf, new Point((int)x, (int)(c.Y - size.Height / 2f)), active ? Theme.Green : Theme.Muted);
    }

    void Circle(Graphics g, PointF c, float r, TopoNode node, bool labelBelow, float maxLabel = 170, bool selectable = false, bool labelLeft = false)
    {
        var hot = selectable && (_hover == node.Id || SelectedId == node.Id);
        if (hot)
        {
            using var ring = new Pen(SelectedId == node.Id ? Theme.Accent : Color.FromArgb(180, Theme.Accent), 2.5f);
            g.DrawEllipse(ring, c.X - r - 5, c.Y - r - 5, 2 * (r + 5), 2 * (r + 5));
        }
        using (var b = new SolidBrush(FillFor(node.Tone))) g.FillEllipse(b, c.X - r, c.Y - r, 2 * r, 2 * r);
        using (var f = Theme.Icon(r * 0.62f)) TextRenderer.DrawText(g, node.Glyph, f, Rectangle.Round(new RectangleF(c.X - r, c.Y - r, 2 * r, 2 * r)), Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        if (selectable) _hits.Add((node.Id, new RectangleF(c.X - r - 6, c.Y - r - 6, 2 * r + 12, 2 * r + 46)));

        using var tf = Theme.Ui(9.5f); using var sf = Theme.Ui(8.5f);
        if (labelBelow)
        {
            var rect = new RectangleF(c.X - maxLabel / 2, c.Y + r + 6, maxLabel, 20);
            TextRenderer.DrawText(g, node.Title, tf, Rectangle.Round(rect), Theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
            rect.Offset(0, 19);
            TextRenderer.DrawText(g, node.Subtitle, sf, Rectangle.Round(rect), node.Tone == Theme.Muted ? Theme.Muted : node.Tone, TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
        }
        else
        {
            var tw = Math.Max(TextRenderer.MeasureText(node.Title, tf).Width, TextRenderer.MeasureText(node.Subtitle, sf).Width);
            var x = labelLeft ? c.X - r - 10 - tw : c.X + r + 10;
            TextRenderer.DrawText(g, node.Title, tf, new Point((int)x, (int)(c.Y - 19)), Theme.Text);
            TextRenderer.DrawText(g, node.Subtitle, sf, new Point((int)x, (int)(c.Y + 1)), Theme.Muted);
        }
    }
}

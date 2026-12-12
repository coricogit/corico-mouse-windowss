using System.ComponentModel;
using System.Drawing.Drawing2D;
using DareuMouse.Core;

namespace DareuMouse;

/// <summary>
/// The battery over the last six days, with a dashed line from now to where
/// this charge's pace leads, like the chart in the Omarchy panel.
/// </summary>
internal sealed class BatteryChart : Drawn
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public IReadOnlyList<BatterySample> Points { get; set; } = [];

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public BatteryForecast? Ahead { get; set; }

    public BatteryChart()
    {
        AccessibleRole = AccessibleRole.Chart;
        TabStop = false;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var pts = Points.Where(p => p.Time >= now - 6 * 86400).ToList();
        if (pts.Count < 2) return;
        var pixel = Theme.Kind == ThemeKind.Pixel;
        g.SmoothingMode = pixel ? SmoothingMode.None : SmoothingMode.AntiAlias;

        var t0 = pts[0].Time;
        var last = pts[^1];
        var reach = Ahead is { HoursLeft: > 0 } a ? Math.Min(a.HoursLeft * 3600, Math.Max(3600, last.Time - t0)) : 0;
        var t1 = Math.Max(t0 + 3600, last.Time + reach);
        float X(double t) => (float)((t - t0) / (t1 - t0) * (Width - 1));
        float Y(int p) => Height - 2 - p / 100f * (Height - 4);

        using (var fill = new GraphicsPath())
        {
            fill.AddLine(X(pts[0].Time), Height, X(pts[0].Time), Y(pts[0].Percent));
            for (var i = 1; i < pts.Count; i++) fill.AddLine(X(pts[i - 1].Time), Y(pts[i - 1].Percent), X(pts[i].Time), Y(pts[i].Percent));
            fill.AddLine(X(last.Time), Y(last.Percent), X(last.Time), Height);
            fill.CloseFigure();
            using var brush = new SolidBrush(Color.FromArgb(46, Theme.Accent));
            g.FillPath(brush, fill);
        }

        using var line = new Pen(Theme.Accent, Px(2));
        for (var j = 1; j < pts.Count; j++)
        {
            // A gap of more than three hours is the mouse asleep: lift the pen.
            if (pts[j].Time - pts[j - 1].Time > 3 * 3600) continue;
            g.DrawLine(line, X(pts[j - 1].Time), Y(pts[j - 1].Percent), X(pts[j].Time), Y(pts[j].Percent));
        }

        if (reach > 0 && Ahead is not null)
        {
            // Toward empty, as far as the chart shows of it.
            var end = last.Time + reach;
            var endLevel = (int)Math.Round(last.Percent * (1 - reach / (Ahead.HoursLeft * 3600)));
            using var dash = new Pen(Color.FromArgb(150, Theme.Text), Math.Max(1, Px(1))) { DashPattern = [4f, 4f] };
            g.DrawLine(dash, X(last.Time), Y(last.Percent), X(end), Y(endLevel));
        }
    }
}

/// <summary>
/// The DPI stages on a dial, on a log scale so each doubling is an equal step.
/// The lit arc swings to the active stage, or to the value being edited.
/// </summary>
internal sealed class StageDial : Drawn
{
    private readonly System.Windows.Forms.Timer _anim = new() { Interval = 15 };
    private IReadOnlyList<int> _stages = [];
    private int _active = -1;
    private int? _live;
    private double _needle;
    private double _from;
    private double _to;
    private DateTime _start;

    public StageDial()
    {
        AccessibleRole = AccessibleRole.Graphic;
        TabStop = false;
        _anim.Tick += (_, _) =>
        {
            var t = Math.Min(1, (DateTime.UtcNow - _start).TotalMilliseconds / 220);
            var eased = 1 - Math.Pow(1 - t, 3);
            _needle = _from + (_to - _from) * eased;
            if (t >= 1) _anim.Stop();
            Invalidate();
        };
    }

    /// <summary>Sets the stages, the active one and the DPI being edited (null when not editing).</summary>
    public void Set(IReadOnlyList<int> stages, int active, int? live)
    {
        var changed = !_stages.SequenceEqual(stages) || _active != active || _live != live;
        _stages = stages.ToList();
        _active = active;
        _live = live;
        if (!changed) return;
        var target = Target();
        if (Math.Abs(target - _to) > 1e-6 || !_anim.Enabled)
        {
            _from = _needle;
            _to = target;
            _start = DateTime.UtcNow;
            if (Visible && IsHandleCreated && SystemInformation.UIEffectsEnabled) _anim.Start();
            else { _needle = target; Invalidate(); }
        }
        AccessibleName = Shown is int dpi ? $"{dpi} DPI" : "";
        Invalidate();
    }

    private int? Shown => _live ?? (_active >= 0 && _active < _stages.Count ? _stages[_active] : null);

    private double Lo => _stages.Count > 0 ? Math.Max(Protocol.DpiMin, _stages.Min() / 2.0) : 100;

    private double Hi => _stages.Count > 0 ? Math.Max(Lo * 2, _stages.Max() * 2.0) : 1000;

    private double Pos(int dpi) => Math.Clamp(Math.Log(dpi / Lo) / Math.Log(Hi / Lo), 0, 1);

    private double Target() => Shown is int dpi ? Pos(dpi) : 0;

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        if (_stages.Count == 0) return;
        var pixel = Theme.Kind == ThemeKind.Pixel;
        g.SmoothingMode = pixel ? SmoothingMode.None : SmoothingMode.AntiAlias;

        var thick = Px(6);
        var cx = Width / 2f;
        var cy = Height - Px(6) - thick / 2f;
        var r = Math.Min(Width / 2f - Px(10), cy - Px(4));
        var box = new RectangleF(cx - r, cy - r, r * 2, r * 2);
        double Ang(double p) => Math.PI + p * Math.PI;
        PointF At(double p) => new((float)(cx + Math.Cos(Ang(p)) * r), (float)(cy + Math.Sin(Ang(p)) * r));

        var cap = pixel ? LineCap.Square : LineCap.Round;
        using (var track = new Pen(Color.FromArgb(40, Theme.Text), thick) { StartCap = cap, EndCap = cap })
            g.DrawArc(track, box, 180, 180);
        if (_needle > 0.001)
        {
            using var lit = new Pen(Theme.Accent, thick) { StartCap = cap, EndCap = cap };
            g.DrawArc(lit, box, 180, (float)(_needle * 180));
        }

        for (var i = 0; i < _stages.Count; i++)
        {
            var on = i == _active;
            var p = At(Pos(_stages[i]));
            var size = Px(on ? 5 : 3);
            using var brush = new SolidBrush(on ? Theme.Accent : Color.FromArgb(140, Theme.Text));
            if (pixel) g.FillRectangle(brush, p.X - size, p.Y - size, size * 2, size * 2);
            else g.FillEllipse(brush, p.X - size, p.Y - size, size * 2, size * 2);
        }

        // The tip of the lit arc, travelling with it.
        var tip = At(_needle);
        var t = Px(3);
        using (var tipBrush = new SolidBrush(Theme.Text))
        {
            if (pixel) g.FillRectangle(tipBrush, tip.X - t, tip.Y - t, t * 2, t * 2);
            else g.FillEllipse(tipBrush, tip.X - t, tip.Y - t, t * 2, t * 2);
        }

        if (Shown is int dpi)
        {
            var text = dpi.ToString("N0", System.Globalization.CultureInfo.CurrentCulture);
            var area = new Rectangle(0, (int)(cy - r * 0.62f), Width, (int)(r * 0.62f));
            PaintText(g, text, Theme.Display, area, _live is null ? Theme.Text : Theme.Accent,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.Bottom | TextFormatFlags.SingleLine);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _anim.Dispose();
        base.Dispose(disposing);
    }
}

/// <summary>
/// A short notice on screen when the DPI stage changes, from the mouse's button
/// or a rule, like the OSD on Omarchy. It never takes the focus or the clicks.
/// </summary>
internal sealed class StageOsd : Form
{
    private readonly System.Windows.Forms.Timer _hide = new() { Interval = 1400 };
    private string _text = "";
    private int _index;
    private int _count;

    public StageOsd()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        DoubleBuffered = true;
        _hide.Tick += (_, _) => { _hide.Stop(); Hide(); };
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x08000000 | 0x00000080 | 0x00000020 | 0x00000008; // NOACTIVATE | TOOLWINDOW | TRANSPARENT | TOPMOST
            cp.ClassStyle |= 0x00020000; // CS_DROPSHADOW
            return cp;
        }
    }

    public void ShowChange(string text, int index, int count)
    {
        _text = text;
        _index = index;
        _count = count;
        BackColor = Theme.Surface;
        var font = Theme.Kind == ThemeKind.Pixel ? Theme.Display : Theme.Title;
        var textSize = TextRenderer.MeasureText(text, font);
        var pad = LogicalToDeviceUnits(18);
        var dots = LogicalToDeviceUnits(10);
        Size = new Size(Math.Max(textSize.Width + pad * 2, LogicalToDeviceUnits(180)), textSize.Height + pad + dots + LogicalToDeviceUnits(8));
        var area = Screen.FromPoint(Cursor.Position).WorkingArea;
        Location = new Point(area.Left + (area.Width - Width) / 2, area.Bottom - Height - LogicalToDeviceUnits(72));
        if (!Visible) Show();
        if (IsHandleCreated) WindowsLook.SetCorners(Handle, rounded: Theme.Kind != ThemeKind.Pixel);
        Invalidate();
        _hide.Stop();
        _hide.Start();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Surface);
        var font = Theme.Kind == ThemeKind.Pixel ? Theme.Display : Theme.Title;
        var pad = LogicalToDeviceUnits(9);
        var dot = LogicalToDeviceUnits(6);
        var gap = LogicalToDeviceUnits(6);
        var textArea = new Rectangle(0, pad, Width, Height - pad - dot - LogicalToDeviceUnits(14));
        TextRenderer.DrawText(g, _text, font, textArea, Theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        var total = _count * dot + (_count - 1) * gap;
        var x = (Width - total) / 2;
        var y = Height - pad - dot;
        g.SmoothingMode = Theme.Kind == ThemeKind.Pixel ? SmoothingMode.None : SmoothingMode.AntiAlias;
        for (var i = 0; i < _count; i++)
        {
            using var brush = new SolidBrush(i == _index ? Theme.Accent : Color.FromArgb(70, Theme.Text));
            if (Theme.Kind == ThemeKind.Pixel) g.FillRectangle(brush, x, y, dot, dot);
            else g.FillEllipse(brush, x, y, dot, dot);
            x += dot + gap;
        }
        if (Theme.Kind == ThemeKind.Pixel)
        {
            using var frame = new Pen(Color.Black, LogicalToDeviceUnits(2)) { Alignment = PenAlignment.Inset };
            g.DrawRectangle(frame, 0, 0, Width - 1, Height - 1);
        }
        else if (Environment.OSVersion.Version.Build < 22000)
        {
            using var border = new Pen(Theme.Border);
            g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _hide.Dispose();
        base.Dispose(disposing);
    }
}

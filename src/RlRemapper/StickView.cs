using System.Drawing.Drawing2D;

namespace RlRemapper;

internal static class Theme
{
    public static readonly Color Back = Color.FromArgb(30, 31, 34);
    public static readonly Color Panel = Color.FromArgb(43, 45, 49);
    public static readonly Color PanelHover = Color.FromArgb(56, 58, 64);
    public static readonly Color Line = Color.FromArgb(70, 73, 80);
    public static readonly Color Text = Color.FromArgb(232, 234, 237);
    public static readonly Color Muted = Color.FromArgb(154, 160, 166);
    public static readonly Color Accent = Color.FromArgb(76, 141, 255);
    public static readonly Color Good = Color.FromArgb(59, 165, 93);
    public static readonly Color Warn = Color.FromArgb(240, 178, 50);
    public static readonly Color Stop = Color.FromArgb(218, 76, 76);
    public static readonly Font Body = new("Segoe UI", 9.75f);
    public static readonly Font Small = new("Segoe UI", 8.75f);
    public static readonly Font Heading = new("Segoe UI Semibold", 11f);
    public static readonly Font Title = new("Segoe UI Semibold", 16f);

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    /// <summary>Dark title bar (Windows 10 2004+ / 11) and dark colors for a window.</summary>
    /// <summary>The app's logo, taken from the exe so every window and the tray use it.</summary>
    public static readonly Icon? AppIcon = LoadIcon();
    static Icon? LoadIcon() { try { return Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { return null; } }

    public static void Apply(Form form)
    {
        form.BackColor = Back; form.ForeColor = Text; form.Font = Body;
        if (AppIcon != null) form.Icon = AppIcon;
        void Dark() { int on = 1; try { DwmSetWindowAttribute(form.Handle, 20, ref on, sizeof(int)); } catch { } }
        if (form.IsHandleCreated) Dark(); else form.HandleCreated += (_, _) => Dark();
    }

    /// <summary>Dark hover tips, wrapped into short lines (at most about 320 px wide).</summary>
    public static ToolTip Tips()
    {
        var tips = new ToolTip { AutoPopDelay = 20000, InitialDelay = 400, ReshowDelay = 100, OwnerDraw = true };
        const int MaxWidth = 320, Pad = 8;
        const TextFormatFlags Flags = TextFormatFlags.WordBreak | TextFormatFlags.Left | TextFormatFlags.NoPrefix;
        tips.Popup += (_, e) => {
            string text = tips.GetToolTip(e.AssociatedControl);
            var size = TextRenderer.MeasureText(text, Small, new Size(MaxWidth, 0), Flags);
            e.ToolTipSize = new Size(size.Width + 2 * Pad, size.Height + 2 * Pad - 2);
        };
        tips.Draw += (_, e) => {
            using (var back = new SolidBrush(Panel)) e.Graphics.FillRectangle(back, e.Bounds);
            using (var border = new Pen(Line)) e.Graphics.DrawRectangle(border, 0, 0, e.Bounds.Width - 1, e.Bounds.Height - 1);
            TextRenderer.DrawText(e.Graphics, e.ToolTipText, Small, new Rectangle(Pad, Pad - 1, e.Bounds.Width - 2 * Pad, e.Bounds.Height - 2 * Pad + 2), Text, Flags);
        };
        return tips;
    }

    /// <summary>Dark drop-down: Windows ignores colors on plain drop-downs, so draw the items ourselves.</summary>
    public static void Style(ComboBox combo)
    {
        combo.FlatStyle = FlatStyle.Flat; combo.BackColor = Panel; combo.ForeColor = Text;
        combo.DrawMode = DrawMode.OwnerDrawFixed; combo.ItemHeight = 20;
        combo.DrawItem += (_, e) => {
            if (e.Index < 0) return;
            bool selected = (e.State & DrawItemState.Selected) != 0 && (e.State & DrawItemState.ComboBoxEdit) == 0;
            using (var back = new SolidBrush(selected ? Accent : Panel)) e.Graphics.FillRectangle(back, e.Bounds);
            TextRenderer.DrawText(e.Graphics, combo.GetItemText(combo.Items[e.Index]), combo.Font, new Rectangle(e.Bounds.X + 4, e.Bounds.Y, e.Bounds.Width - 4, e.Bounds.Height),
                selected ? Color.White : Text, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        };
    }

    public static Button Button(string text, bool primary = false)
    {
        var button = new Button {
            Text = text, AutoSize = true, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand,
            BackColor = primary ? Accent : Panel, ForeColor = primary ? Color.White : Text,
            Padding = new Padding(10, 4, 10, 4), Margin = new Padding(0, 0, 8, 0), UseVisualStyleBackColor = false
        };
        button.FlatAppearance.BorderColor = primary ? Accent : Line;
        button.FlatAppearance.MouseOverBackColor = primary ? ControlPaint.Light(Accent, .15f) : PanelHover;
        return button;
    }
}

/// <summary>
/// Live picture of the left stick: gray = where your thumb pushes (raw),
/// blue = what the game receives after rotation and mapping. Each can be hidden
/// with the checkboxes underneath.
/// </summary>
internal sealed class StickView : Control
{
    readonly System.Windows.Forms.Timer timer = new() { Interval = 16 };
    /// <summary>How long the fading trail lasts. At 1000 Hz this is one point per remapped input.</summary>
    const int TrailPoints = 500; // half a second at 1000 Hz
    readonly List<PointF> trail = new();
    long seen;
    (double RawX, double RawY, double OutX, double OutY)? sample;
    readonly CheckBox thumb = Toggle(Theme.Muted), game = Toggle(Theme.Accent), zones = Toggle(Theme.Warn);
    readonly Func<Settings> settings;
    readonly FlowLayoutPanel legend = new() { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(8, 0, 0, 6) };

    static CheckBox Toggle(Color color) => new() { AutoSize = true, ForeColor = color, Font = Theme.Body, Margin = new Padding(0, 2, 0, 2), Cursor = Cursors.Hand };

    readonly Button zonesGame = Switch("Game"), zonesThumb = Switch("Thumb");
    bool zonesFollowThumb;
    FlowLayoutPanel zonesRow = null!;
    Settings? drawnSettings; // redraw when settings change, even while remapping is off

    static Button Switch(string text)
    {
        var b = Theme.Button(text);
        b.Font = Theme.Small; b.Padding = new Padding(4, 0, 4, 0); b.Margin = new Padding(0, 0, 2, 0); b.MinimumSize = new Size(0, 22);
        return b;
    }

    public StickView(Func<Settings> settings, bool showThumb, bool showGame, bool showZones, bool followThumb, Action<bool, bool, bool, bool> changed)
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        BackColor = Theme.Panel;
        this.settings = settings;
        thumb.Checked = showThumb; game.Checked = showGame; zones.Checked = showZones;
        zones.Text = "Deadzone and snap zones";
        zonesFollowThumb = followThumb;
        void Changed() { changed(thumb.Checked, game.Checked, zones.Checked, zonesFollowThumb); StyleSwitch(); Invalidate(); }
        foreach (var box in new[] { thumb, game, zones }) box.CheckedChanged += (_, _) => Changed();
        zonesGame.Click += (_, _) => { zonesFollowThumb = false; Changed(); };
        zonesThumb.Click += (_, _) => { zonesFollowThumb = true; Changed(); };
        var tips = Theme.Tips();
        tips.SetToolTip(zonesGame, "Draw the zones straight, as they're applied: lined up with the blue dot (what the game sees).");
        tips.SetToolTip(zonesThumb, "Draw the zones turned by your rotation correction: lined up with the gray dot (where your thumb has to go).");
        Disposed += (_, _) => tips.Dispose();
        zonesRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(18, 0, 0, 0) };
        zonesRow.Controls.AddRange([new Label { Text = "Line up with:", AutoSize = true, ForeColor = Theme.Muted, Font = Theme.Small, Margin = new Padding(0, 4, 6, 0) }, zonesGame, zonesThumb]);
        legend.Controls.AddRange([thumb, game, zones, zonesRow]);
        StyleSwitch();
        Controls.Add(legend);
        UpdateLegend();
        timer.Tick += (_, _) => {
            var next = LiveStick.Read();
            if (next != null) {
                seen = LiveStick.ReadOutputs(seen, trail);
                if (trail.Count > TrailPoints) trail.RemoveRange(0, trail.Count - TrailPoints);
            } else { trail.Clear(); seen = LiveStick.Count; }
            var shown = settings();
            bool settingsChanged = !ReferenceEquals(shown, drawnSettings);
            drawnSettings = shown;
            // Game and Thumb only differ when rotation correction is on.
            bool showSwitch = shown.RotationCorrection && zones.Checked;
            if (zonesRow.Visible != showSwitch) zonesRow.Visible = showSwitch;
            if (next != null || sample != null || settingsChanged) { sample = next; UpdateLegend(); Invalidate(); }
        };
        VisibleChanged += (_, _) => timer.Enabled = Visible;
        timer.Enabled = true;
    }

    void StyleSwitch()
    {
        foreach (var (button, on) in new[] { (zonesGame, !zonesFollowThumb), (zonesThumb, zonesFollowThumb) })
        {
            button.BackColor = on ? Color.FromArgb(90, Theme.Warn) : Theme.Back;
            button.ForeColor = on ? Theme.Text : Theme.Muted;
            button.FlatAppearance.BorderColor = on ? Theme.Warn : Theme.Line;
            button.Enabled = zones.Checked;
        }
    }

    void UpdateLegend()
    {
        string thumbText = "Your thumb" + (sample is { } s ? "   " + Describe(s.RawX, s.RawY) : "");
        string gameText = "Game sees" + (sample is { } t ? "   " + Describe(t.OutX, t.OutY) : "");
        if (thumb.Text != thumbText) thumb.Text = thumbText;
        if (game.Text != gameText) game.Text = gameText;
    }

    /// <summary>Compass angle: 0° = straight up, positive = clockwise.</summary>
    static double Compass(double x, double y) => Math.Atan2(x, -y) * 180 / Math.PI;
    static string Describe(double x, double y) =>
        Math.Sqrt(x * x + y * y) < 0.2 ? "—" : $"{Compass(x, y):+0.0;-0.0;0.0}°";

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        int area = Height - legend.Height;
        float size = Math.Max(40, Math.Min(Width - 24, area - 24));
        float radius = size / 2, cx = Width / 2f, cy = 12 + radius;
        var circle = new RectangleF(cx - radius, cy - radius, size, size);
        var cfg = settings();
        // With Square output on, the game receives a square range, so draw a square.
        bool square = cfg.MappingMode == StickMappingMode.Angular ? cfg.AngularSquareOutput : cfg.SquareStick;
        double strength = square ? cfg.SquareStrength : 0;
        using var boundary = Boundary(cx, cy, radius, strength, cfg.Sensitivity);
        using (var fill = new SolidBrush(Theme.Back)) g.FillPath(fill, boundary);
        using (var pen = new Pen(Theme.Line, 1.5f)) g.DrawPath(pen, boundary);
        using (var guide = new Pen(Theme.Line, 1) { DashStyle = DashStyle.Dot })
        {
            g.DrawLine(guide, cx - radius, cy, cx + radius, cy);
            g.DrawLine(guide, cx, cy - radius, cx, cy + radius);
            float d = radius * 0.7071f * (float)(strength >= 1 ? Math.Sqrt(2) : Transform.SquircleRadius(0.7071, 0.7071, strength));
            g.DrawLine(guide, cx - d, cy - d, cx + d, cy + d);
            g.DrawLine(guide, cx - d, cy + d, cx + d, cy - d);
        }
        PointF At(double x, double y) => new(cx + (float)Math.Clamp(x, -1.2, 1.2) * radius, cy + (float)Math.Clamp(y, -1.2, 1.2) * radius);
        if (zones.Checked) DrawZones(g, cfg, boundary, cx, cy, radius, zonesFollowThumb);
        if (sample is not { } s)
        {
            using var muted = new SolidBrush(Theme.Muted);
            var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString("Start remapping to see\nyour stick live", Theme.Body, muted, circle, format);
            return;
        }
        if (game.Checked)
        {
            // Every recorded input, connected so fast flicks show no gaps and fading with age.
            // Drawn as a few connected runs (one per brightness level) instead of one line per input.
            if (trail.Count > 1)
            {
                var points = new PointF[trail.Count];
                for (int i = 0; i < points.Length; i++) points[i] = At(trail[i].X, trail[i].Y);
                const int levels = 16;
                using var pen = new Pen(Theme.Accent, 3) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
                for (int level = 0; level < levels; level++)
                {
                    int from = level * (points.Length - 1) / levels, to = (level + 1) * (points.Length - 1) / levels;
                    if (to <= from) continue;
                    pen.Color = Color.FromArgb(4 + 46 * (level + 1) / levels, Theme.Accent); // subtle: ~28% at its newest
                    g.DrawLines(pen, points[from..(to + 1)]);
                }
            }
            var output = At(s.OutX, s.OutY);
            using (var line = new Pen(Color.FromArgb(160, Theme.Accent), 2)) g.DrawLine(line, cx, cy, output.X, output.Y);
            if (thumb.Checked) DrawThumb();
            using var outBrush = new SolidBrush(Theme.Accent);
            g.FillEllipse(outBrush, output.X - 6, output.Y - 6, 12, 12);
        }
        else if (thumb.Checked) DrawThumb();

        void DrawThumb()
        {
            var raw = At(s.RawX, s.RawY);
            using var rawBrush = new SolidBrush(Theme.Muted);
            g.FillEllipse(rawBrush, raw.X - 7, raw.Y - 7, 14, 14);
        }
    }

    /// <summary>
    /// Faint overlay of where the deadzone and snapping act. "Game": drawn straight, as they apply
    /// after rotation correction. "Thumb": turned by the rotation so they line up with your raw input.
    /// </summary>
    static Settings? reachFor; static bool reachRaw; static PointF[]? reachCache;
    /// <summary>For each direction, the smallest input push that already gives full output. Null when that is the very edge everywhere.</summary>
    static PointF[]? FullTiltReach(Settings s, bool raw = false)
    {
        if (ReferenceEquals(s, reachFor) && raw == reachRaw) return reachCache;
        // raw: measured on your thumb's raw input, through calibration and rotation correction.
        double[]? profile = raw ? s.ParseOuterProfile() : null;
        double limit = raw ? 1.5 : 1;
        const int steps = 180;
        var pts = new PointF[steps]; bool any = false;
        // Full tilt = the game's output touches the edge of its output shape (circle, squircle or square).
        double strength = s.SquareOutputStrength;
        bool Full(double x, double y)
        {
            if (raw) (x, y) = Transform.CorrectStick(x, y, s, profile);
            var (ox, oy) = Transform.ApplyStick(x, y, s);
            (ox, oy) = Transform.SnapDiagonals(ox, oy, s.DiagonalSnapDeg, strength);
            (ox, oy) = Transform.Sensitivity(ox, oy, s.Sensitivity);
            double m = Math.Sqrt(ox * ox + oy * oy);
            if (m < 1e-6) return false;
            double ux = Math.Abs(ox / m), uy = Math.Abs(oy / m);
            double edge = OutputEdge(ux, uy, strength, s.Sensitivity);
            return m >= edge * 0.985;
        }
        for (int i = 0; i < steps; i++)
        {
            double a = i * 2 * Math.PI / steps, dx = Math.Cos(a), dy = Math.Sin(a);
            double lo = 0, hi = limit;
            if (!Full(dx * limit, dy * limit)) { pts[i] = new PointF((float)dx * 1.5f, (float)dy * 1.5f); continue; }
            for (int k = 0; k < 18; k++) { double m = (lo + hi) / 2; if (Full(dx * m, dy * m)) hi = m; else lo = m; }
            if (hi < limit * 0.985) any = true;
            pts[i] = new PointF((float)(dx * hi), (float)(dy * hi));
        }
        reachFor = s; reachRaw = raw; reachCache = any ? pts : null;
        return reachCache;
    }

    /// <summary>The stick's physical edge in raw input: the calibrated outline, or a plain circle without one.</summary>
    static PointF[] PhysicalEdge(Settings s)
    {
        var profile = s.ParseOuterProfile();
        var pts = new PointF[180];
        for (int i = 0; i < pts.Length; i++)
        {
            double a = i * 2 * Math.PI / pts.Length;
            double r = profile is { Length: > 0 } ? Transform.OuterRadius(profile, a) / StickCalibration.EdgeMargin : 1;
            double ox = profile is { Length: > 0 } ? s.StickCenterX : 0, oy = profile is { Length: > 0 } ? s.StickCenterY : 0;
            pts[i] = new PointF((float)(ox + Math.Cos(a) * r), (float)(oy + Math.Sin(a) * r));
        }
        return pts;
    }

    static void DrawZones(Graphics g, Settings s, GraphicsPath boundary, float cx, float cy, float radius, bool followThumb)
    {
        var state = g.Save();
        g.SetClip(boundary);
        g.TranslateTransform(cx, cy);
        // Thumb view: turn the zones back by the rotation so they line up with the raw (gray) input.
        if (followThumb && s.RotationCorrection && s.StickRotationDeg != 0) g.RotateTransform((float)-s.StickRotationDeg);
        using var fill = new SolidBrush(Color.FromArgb(28, Theme.Warn));
        using var edge = new Pen(Color.FromArgb(70, Theme.Warn), 1);
        switch (s.MappingMode)
        {
            case StickMappingMode.Axial:
                float xs = (float)s.XSnapWidth * radius, ys = (float)s.YSnapWidth * radius;
                g.FillRectangle(fill, -xs, -radius, 2 * xs, 2 * radius); // snaps to straight up/down
                g.FillRectangle(fill, -radius, -ys, 2 * radius, 2 * ys); // snaps to straight left/right
                break;
            case StickMappingMode.Angular:
                float inner = (float)s.OuterRingThreshold * radius, angle = (float)s.SnapAngleDeg;
                if (angle > 0)
                    for (int k = 0; k < 4; k++)
                    {
                        using var wedge = new GraphicsPath();
                        float start = k * 90 - angle;
                        wedge.AddArc(-radius, -radius, 2 * radius, 2 * radius, start, 2 * angle);
                        if (inner > 0) wedge.AddArc(-inner, -inner, 2 * inner, 2 * inner, start + 2 * angle, -2 * angle);
                        else wedge.AddLine(0, 0, 0, 0);
                        wedge.CloseFigure();
                        g.FillPath(fill, wedge);
                    }
                break;
        }
        if (s.DiagonalSnapDeg > 0) // wedges that snap onto the 45° diagonals
        {
            float d = (float)s.DiagonalSnapDeg, far = radius * 1.5f;
            for (int k = 0; k < 4; k++)
                g.FillPie(fill, -far, -far, 2 * far, 2 * far, 45 + k * 90 - d, 2 * d);
        }
        // Outer deadzone: where the game already sees full tilt. Measured from the real
        // pipeline (mode, square, diagonal snap), so it matches every mode exactly. Kept very faint.
        // Always measured on the raw thumb input (the gray dot), through center, calibration,
        // rotation and mode, so the gray dot enters the shading exactly when the game hits full tilt.
        // Lined up like the other zones: with Game (or no correction) it is drawn straight, as the
        // game sees it; with Thumb it is measured on the raw input, so it turns with Angle.
        bool thumbSpace = followThumb || !s.RotationCorrection; // Native: raw and game input are the same
        var reach = FullTiltReach(s, raw: thumbSpace);
        PointF[] edgePts = thumbSpace ? PhysicalEdge(s)
            : Enumerable.Range(0, 180).Select(i => new PointF((float)Math.Cos(i * Math.PI / 90) * 1.03f, (float)Math.Sin(i * Math.PI / 90) * 1.03f)).ToArray();
        if (reach != null && followThumb && s.RotationCorrection && s.StickRotationDeg != 0)
        {
            // Measured in raw space already; undo the zone rotation applied above.
            double t = s.StickRotationDeg * Math.PI / 180, c = Math.Cos(t), si = Math.Sin(t);
            PointF Turn(PointF p) => new((float)(p.X * c - p.Y * si), (float)(p.X * si + p.Y * c));
            reach = reach.Select(Turn).ToArray(); edgePts = edgePts.Select(Turn).ToArray();
        }
        if (reach != null)
        {
            // Just a faint dotted line where full tilt starts; the deadzones stay the focus.
            // Skips directions that never reach full tilt, and stops at the stick's real edge.
            var clip = g.Clip; g.ResetClip();
            using (var reachable = new GraphicsPath())
            {
                reachable.AddPolygon(edgePts.Select(p => new PointF(p.X * radius * 1.01f, p.Y * radius * 1.01f)).ToArray());
                g.SetClip(reachable);
            }
            using var outerEdge = new Pen(Color.FromArgb(45, Theme.Text), 1) { DashStyle = DashStyle.Dot };
            static bool Hit(PointF p) => p.X * p.X + p.Y * p.Y < 1.4f * 1.4f;
            for (int i = 0; i < reach.Length; i++)
            {
                PointF p = reach[i], q = reach[(i + 1) % reach.Length];
                if (Hit(p) && Hit(q)) g.DrawLine(outerEdge, p.X * radius, p.Y * radius, q.X * radius, q.Y * radius);
            }
            g.Clip = clip;
        }
        float dz = (float)s.InnerDeadzone * radius;
        if (dz > 0)
        {
            using var center = new SolidBrush(Color.FromArgb(55, Theme.Warn));
            g.FillEllipse(center, -dz, -dz, 2 * dz, 2 * dz);
            g.DrawEllipse(edge, -dz, -dz, 2 * dz, 2 * dz);
        }
        g.Restore(state);
    }

    /// <summary>
    /// Outline of the range the game receives: circle (strength 0), square (1), or the squircle
    /// in between, using the same outline as Transform.Square at full tilt.
    /// </summary>
    /// <summary>Edge of the game's output range in one direction: the output shape, scaled by sensitivity, capped by the square.</summary>
    static double OutputEdge(double ux, double uy, double strength, double gain)
    {
        ux = Math.Abs(ux); uy = Math.Abs(uy);
        double square = 1 / Math.Max(ux, uy);
        double shape = strength >= 1 ? square : Transform.SquircleRadius(ux, uy, strength);
        return Math.Min(shape * gain, square);
    }

    static GraphicsPath Boundary(float cx, float cy, float radius, double strength, double gain = 1)
    {
        var path = new GraphicsPath();
        if (gain > 1 && strength < 1)
        {
            var pts = new PointF[360];
            for (int i = 0; i < pts.Length; i++)
            {
                double a = i * Math.PI / 180, c = Math.Cos(a), s = Math.Sin(a), r = OutputEdge(c, s, strength, gain);
                pts[i] = new PointF(cx + (float)(c * r) * radius, cy + (float)(s * r) * radius);
            }
            path.AddPolygon(pts);
        }
        else if (strength <= 0) path.AddEllipse(cx - radius, cy - radius, 2 * radius, 2 * radius);
        else if (strength >= 1) path.AddRectangle(new RectangleF(cx - radius, cy - radius, 2 * radius, 2 * radius));
        else
        {
            var points = new PointF[360];
            for (int i = 0; i < points.Length; i++)
            {
                double a = i * Math.PI / 180, c = Math.Cos(a), s = Math.Sin(a);
                double r = Transform.SquircleRadius(c, s, strength);
                points[i] = new PointF(cx + (float)(c * r) * radius, cy + (float)(s * r) * radius);
            }
            path.AddPolygon(points);
        }
        return path;
    }

    protected override void Dispose(bool disposing) { if (disposing) timer.Dispose(); base.Dispose(disposing); }
}

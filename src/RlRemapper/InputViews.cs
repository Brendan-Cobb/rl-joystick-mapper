using System.Drawing.Drawing2D;

namespace RlRemapper;

/// <summary>Live picture for the calibration window: the measured edge fills in as you circle.</summary>
internal sealed class CalibrationView : Control
{
    double x, y, cx, cy; IReadOnlyList<double>? outline; string phase = "idle"; int tick;
    public CalibrationView() { DoubleBuffered = true; BackColor = Theme.Panel; SetStyle(ControlStyles.ResizeRedraw, true); }
    public void SetState(double rawX, double rawY, double centerX, double centerY, IReadOnlyList<double> edge, string step)
    { x = rawX; y = rawY; cx = centerX; cy = centerY; outline = edge; phase = step; tick++; Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        float size = Math.Min(Width, Height) - 24, r = size / 2, ox = Width / 2f, oy = Height / 2f;
        PointF P(double px, double py) => new(ox + (float)px * r, oy + (float)py * r);
        using var line = new Pen(Theme.Line, 1);
        g.DrawEllipse(line, ox - r, oy - r, size, size);
        g.DrawLine(line, ox - r, oy, ox + r, oy); g.DrawLine(line, ox, oy - r, ox, oy + r);
        // Measured edge: green where measured, faint red gaps where the stick hasn't been yet.
        if (outline != null && (phase == "outline" || outline.Any(v => v > 0)))
        {
            int n = outline.Count; float sweep = 360f / n;
            using var miss = new Pen(Color.FromArgb(90, Theme.Stop), 6);
            using var got = new Pen(Theme.Good, 6);
            var cP = P(cx, cy);
            for (int i = 0; i < n; i++)
            {
                double rr = outline[i];
                float start = i * sweep - sweep / 2;
                if (rr <= 0) { g.DrawArc(miss, ox - r * 1.02f, oy - r * 1.02f, size * 1.02f, size * 1.02f, start, sweep); continue; }
                float rad = (float)rr * r;
                g.DrawArc(got, cP.X - rad, cP.Y - rad, rad * 2, rad * 2, start, sweep + 0.5f);
            }
        }
        // Center: pulsing ring while measuring, then a small cross at the measured center.
        if (phase == "center")
        {
            float pr = 10 + (tick % 30) * 0.8f;
            using var ring = new Pen(Color.FromArgb(160, Theme.Warn), 2);
            g.DrawEllipse(ring, ox - pr, oy - pr, pr * 2, pr * 2);
        }
        if (cx != 0 || cy != 0)
        {
            var c = P(cx, cy);
            using var cross = new Pen(Theme.Warn, 2);
            g.DrawLine(cross, c.X - 6, c.Y, c.X + 6, c.Y); g.DrawLine(cross, c.X, c.Y - 6, c.X, c.Y + 6);
        }
        // The stick itself.
        var s = P(x, y);
        using (var arm = new Pen(Color.FromArgb(120, Theme.Accent), 2)) g.DrawLine(arm, ox, oy, s.X, s.Y);
        using (var dot = new SolidBrush(Theme.Accent)) g.FillEllipse(dot, s.X - 7, s.Y - 7, 14, 14);
        using (var rim = new Pen(Theme.Text, 2)) g.DrawEllipse(rim, s.X - 7, s.Y - 7, 14, 14);
    }
}

/// <summary>Picture of everything the controller reports: both sticks, triggers, every button and axis.</summary>
internal sealed class InputsView : Control
{
    double lx, ly, rx, ry, lt, rt; double[] axes = []; bool[] buttons = []; int hat;
    public InputsView() { DoubleBuffered = true; BackColor = Theme.Panel; SetStyle(ControlStyles.ResizeRedraw, true); }
    public void SetState(double leftX, double leftY, double rightX, double rightY, double leftTrigger, double rightTrigger, double[] allAxes, bool[] allButtons, int dpad)
    { lx = leftX; ly = leftY; rx = rightX; ry = rightY; lt = leftTrigger; rt = rightTrigger; axes = allAxes; buttons = allButtons; hat = dpad; Invalidate(); }

    static readonly Font Small = new("Segoe UI", 8f), Label = new("Segoe UI Semibold", 8.5f);
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        using var muted = new SolidBrush(Theme.Muted); using var text = new SolidBrush(Theme.Text);
        using var line = new Pen(Theme.Line, 1.5f);
        int pad = 16, top = 14, stick = 120;
        // Triggers above the sticks.
        Trigger(g, "LT", lt, pad, top, stick); Trigger(g, "RT", rt, Width - pad - stick, top, stick);
        int sy = top + 34;
        Stick(g, "Left stick", lx, ly, pad, sy, stick);
        Stick(g, "Right stick", rx, ry, Width - pad - stick, sy, stick);
        // D-pad in the middle.
        float dx = Width / 2f, dy = sy + stick / 2f, a = 14;
        void Arm(int bit, float ax, float ay)
        {
            using var b = new SolidBrush((hat & bit) != 0 ? Theme.Accent : Theme.PanelHover);
            g.FillRectangle(b, dx + ax - a / 2, dy + ay - a / 2, a, a);
        }
        Arm(1, 0, -a); Arm(2, a, 0); Arm(4, 0, a); Arm(8, -a, 0);
        using (var hub = new SolidBrush(Theme.PanelHover)) g.FillRectangle(hub, dx - a / 2, dy - a / 2, a, a);
        g.DrawString("D-pad", Small, muted, dx - g.MeasureString("D-pad", Small).Width / 2, dy + a * 1.8f);
        // Buttons: numbered circles, lit while held (same numbers as Remap buttons).
        int by = sy + stick + 50;
        g.DrawString("BUTTONS", Label, muted, pad, by - 20);
        int d = 30, gap = 8, perRow = Math.Max(1, (Width - pad * 2 + gap) / (d + gap));
        for (int i = 0; i < buttons.Length; i++)
        {
            int bx = pad + i % perRow * (d + gap), byy = by + i / perRow * (d + gap);
            using var fill = new SolidBrush(buttons[i] ? Theme.Accent : Theme.PanelHover);
            g.FillEllipse(fill, bx, byy, d, d);
            string n = (i + 1).ToString(); var sz = g.MeasureString(n, Label);
            g.DrawString(n, Label, buttons[i] ? Brushes.White : muted, bx + (d - sz.Width) / 2, byy + (d - sz.Height) / 2);
        }
        int ay0 = by + ((buttons.Length + perRow - 1) / perRow) * (d + gap) + 22;
        g.DrawString("ALL AXES", Label, muted, pad, ay0 - 20);
        int colW = (Width - pad * 2 - 12) / 2;
        for (int i = 0; i < axes.Length; i++)
        {
            int col = i % 2, row = i / 2; float ax = pad + col * (colW + 12), ayy = ay0 + row * 22;
            g.DrawString($"Axis {i + 1}", Small, muted, ax, ayy);
            float bx = ax + 50, bw = colW - 50 - 46, mid = bx + bw / 2;
            using (var bg = new SolidBrush(Theme.PanelHover)) g.FillRectangle(bg, bx, ayy + 4, bw, 8);
            float v = (float)Math.Clamp(axes[i], -1, 1) * bw / 2;
            using (var fg = new SolidBrush(Theme.Accent)) g.FillRectangle(fg, Math.Min(mid, mid + v), ayy + 4, Math.Abs(v), 8);
            g.DrawLine(line, mid, ayy + 2, mid, ayy + 14);
            g.DrawString(axes[i].ToString("+0.00;-0.00;0.00"), Small, text, bx + bw + 6, ayy);
        }
    }
    void Trigger(Graphics g, string name, double v, int x, int y, int w)
    {
        using var muted = new SolidBrush(Theme.Muted);
        g.DrawString(name, Label, muted, x, y);
        int bx = x + 26, bw = w - 26;
        using (var bg = new SolidBrush(Theme.PanelHover)) g.FillRectangle(bg, bx, y + 4, bw, 10);
        using (var fg = new SolidBrush(Theme.Accent)) g.FillRectangle(fg, bx, y + 4, (float)(Math.Clamp(v, 0, 1) * bw), 10);
    }
    void Stick(Graphics g, string name, double x, double y, int left, int top, int size)
    {
        using var line = new Pen(Theme.Line, 1.5f);
        g.DrawEllipse(line, left, top, size, size);
        float cx = left + size / 2f, cy = top + size / 2f, r = size / 2f;
        g.DrawLine(line, left, cy, left + size, cy); g.DrawLine(line, cx, top, cx, top + size);
        float px = cx + (float)Math.Clamp(x, -1, 1) * r, py = cy + (float)Math.Clamp(y, -1, 1) * r;
        using (var dot = new SolidBrush(Theme.Accent)) g.FillEllipse(dot, px - 7, py - 7, 14, 14);
        using (var rim = new Pen(Theme.Text, 2)) g.DrawEllipse(rim, px - 7, py - 7, 14, 14);
        using var muted = new SolidBrush(Theme.Muted);
        var sz = g.MeasureString(name, Small);
        g.DrawString(name, Small, muted, cx - sz.Width / 2, top + size + 4);
    }
}

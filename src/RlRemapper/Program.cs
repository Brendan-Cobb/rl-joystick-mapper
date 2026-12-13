using System.Text;

namespace RlRemapper;

internal static class Program
{
    [STAThread]
    static void Main() { ApplicationConfiguration.Initialize(); Application.Run(new MainForm()); }
}
internal sealed class MainForm : Form
{
    Settings current;
    readonly PropertyGrid grid = new() { Dock = DockStyle.Fill, HelpVisible = true, PropertySort = PropertySort.Categorized, ToolbarVisible = false };
    readonly Label state = new() { AutoSize = true, Text = "● Remapping off", ForeColor = Theme.Muted, Margin = new Padding(0, 4, 0, 0) };
    readonly Label controller = new() { AutoSize = true, Text = "Controller: connect a controller", Margin = new Padding(0, 6, 6, 0) };
    readonly Label notice = new() { AutoSize = true, Margin = new Padding(8, 6, 0, 0) };
    readonly Button start = Theme.Button("Start remapping", primary: true);
    readonly Button save = Theme.Button("Apply changes");
    readonly Button remap = Theme.Button("Remap buttons");
    readonly Button select = Theme.Button("Change…");
    readonly Button troubleshooting = Theme.Button("Troubleshooting ▾");
    readonly Button calibrate = Theme.Button("Calibrate stick…");
    // Simple page controls.
    readonly ComboBox setups = new NoWheelComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, Width = 170 };
    const string NoSetup = "Pick one…";
    readonly CheckBox squareToggle = new() { Text = "Square output", AutoSize = true, Margin = new Padding(0, 7, 0, 5), Cursor = Cursors.Hand };
    readonly CheckBox rotationSwitch = new() { Text = "Roundness + rotation correction", AutoSize = true, Margin = new Padding(0, 6, 0, 4), Cursor = Cursors.Hand };
    readonly Label shapeStatus = new() { AutoSize = true };
    readonly Label rotationWarning = new() { AutoSize = true, ForeColor = Theme.Warn, Margin = new Padding(0, 2, 0, 6) };
    readonly List<SettingSlider> sliders = [];
    SettingSlider rotation = null!, squareStrength = null!;
    Control axialSettings = null!, angularSettings = null!, rotationSettings = null!;
    readonly System.Windows.Forms.Timer pendingSave = new() { Interval = 700 };
    bool syncing;
    bool busy, closeRequested, allowClose;
    CancellationTokenSource? cancellation;
    Task? task;
    readonly VirtualController output = new();
    readonly Func<string, Task<string?>> restoreVisibility;
    sealed record ProfileChoice(StickMappingMode Mode, string Label, string Help) { public override string ToString() => Label; }
    static readonly ProfileChoice[] Profiles = [
        new(StickMappingMode.Axial, "Axial", "Axial (recommended): snaps to straight lines using snap strips; diagonals stay clean."),
        new(StickMappingMode.Radial, "Radial", "Radial: keeps your exact direction and only shapes how far you push. No snapping."),
        new(StickMappingMode.Angular, "Angular", "Angular (classic): snaps directions within an angle of straight up, down, left or right.") ];
    public MainForm() : this(true) { }
    internal MainForm(bool refreshDevices) : this(refreshDevices, RestoreVisibility) { }
    internal MainForm(bool refreshDevices, Func<string, Task<string?>> restoreVisibility)
    {
        this.restoreVisibility = restoreVisibility;
        Text = "RL Remapper"; Width = 800; Height = 790;
        Theme.Apply(this);
        try { current = Settings.Load(); current.Validate(); }
        catch (Exception e) { current = Settings.CreateDefault(); MessageBox.Show("Your saved settings couldn't be read, so the defaults are used.\n\n" + e.Message, "RL Remapper"); }
        grid.SelectedObject = new SettingsView(current);
        MinimumSize = new Size(760, 770);
        StyleGrid();
        grid.PropertyValueChanged += (_, _) => { save.Enabled = true; notice.Text = "Unapplied changes"; ShowSection(); };
        save.Enabled = false;
        save.Click += (_, _) => {
            try { grid.Focus(); current.Save(); Volatile.Write(ref active, current.Snapshot()); notice.Text = "Changes applied"; save.Enabled = false; SyncSimple(); }
            catch (Exception e) { MessageBox.Show(e.Message, "Invalid settings"); }
        };
        remap.Click += (_, _) => {
            if (task is { IsCompleted: false }) { MessageBox.Show(this, "Stop remapping first, then open Remap buttons.", "RL Remapper"); return; }
            using var editor = new ControlMappingForm(current);
            if (editor.ShowDialog(this) != DialogResult.OK) return;
            try { editor.Result.Save(); current = editor.Result; grid.SelectedObject = new SettingsView(current); ShowSection(); Volatile.Write(ref active, current.Snapshot()); notice.Text = "Control mappings saved"; save.Enabled = false; SyncSimple(); }
            catch (Exception error) { MessageBox.Show(error.Message, "Could not save mappings"); }
        };
        select.Click += (_, _) => SelectDevice();
        start.Click += (_, _) => { if (busy) Stop(); else Start(); };
        calibrate.Click += (_, _) => CalibrateStick();
        var menu = new ContextMenuStrip { BackColor = Theme.Panel, ForeColor = Theme.Text, ShowImageMargin = false, Renderer = new ToolStripProfessionalRenderer(new DarkColors()) };
        menu.Items.Add("Fix Player 2 assignment", null, (_, _) => {
            if (string.IsNullOrWhiteSpace(current.DevicePath) && !SelectDevice()) return;
            FixPlayerTwo();
        });
        menu.Items.Add("Calibrate left stick…", null, (_, _) => CalibrateStick());
        menu.Items.Add("View controller inputs…", null, (_, _) => Inspect());
        menu.Items.Add("Restore controller visibility…", null, async (_, _) => await RestoreControllerVisibility());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Reset stick settings to defaults…", null, (_, _) => ResetStickSettings());
        troubleshooting.Click += (_, _) => menu.Show(troubleshooting, new Point(0, troubleshooting.Height));

        // Header: title, controller, status, big start button.
        var header = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, Padding = new Padding(16, 14, 16, 8) };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var info = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = Padding.Empty };
        var title = new Label { Text = "RL Remapper", Font = Theme.Title, AutoSize = true, Margin = Padding.Empty };
        var deviceRow = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 4, 0, 0), WrapContents = false };
        controller.ForeColor = Theme.Muted;
        select.Padding = new Padding(4, 0, 4, 0);
        deviceRow.Controls.AddRange([controller, select]);
        info.Controls.AddRange([title, deviceRow, state]);
        start.Font = Theme.Heading; start.Padding = new Padding(18, 8, 18, 8); start.Anchor = AnchorStyles.Right; start.Margin = Padding.Empty;
        header.Controls.Add(info, 0, 0); header.Controls.Add(start, 1, 0);
        var actions = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, Padding = new Padding(16, 2, 16, 12) };
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var leftActions = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        leftActions.Controls.AddRange([remap, troubleshooting]);
        actions.Controls.Add(leftActions, 0, 0);
        actions.Controls.Add(BuildSetupBar(), 1, 0);

        // Page switcher.
        var tabs = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(12, 0, 16, 0) };
        var simpleTab = Theme.Button("Simple"); var advancedTab = Theme.Button("Advanced"); var appTab = Theme.Button("App");
        Control? activePage = null;
        foreach (var tab in new[] { simpleTab, advancedTab, appTab })
        {
            tab.Margin = new Padding(0, 0, 4, 0); tab.Padding = new Padding(10, 4, 10, 8); tab.Font = Theme.Heading;
            tab.FlatAppearance.BorderSize = 0; tab.FlatAppearance.MouseOverBackColor = Theme.Back; tab.FlatAppearance.MouseDownBackColor = Theme.Back;
        }
        tabs.Controls.AddRange([simpleTab, advancedTab, appTab]);
        var tabLine = new Panel { Dock = DockStyle.Top, Height = 1, BackColor = Theme.Line, Margin = Padding.Empty };
        var body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(16, 12, 16, 8) };
        var simple = BuildSimplePage();
        var advanced = BuildAdvancedPage();
        var app = BuildAppPage();
        app.Visible = false;
        body.Controls.Add(app); body.Controls.Add(advanced); body.Controls.Add(simple);
        var pages = new[] { (Tab: simpleTab, Page: (Control)simple), (Tab: advancedTab, Page: advanced), (Tab: appTab, Page: app) };
        void Show(Control page) {
            foreach (var (tab, shown) in pages) {
                bool on = shown == page;
                shown.Visible = on;
                save.Visible = page == advanced; // Simple and App apply instantly
                tab.BackColor = Theme.Back; tab.ForeColor = on ? Theme.Text : Theme.Muted;
                tab.Tag = on; tab.Invalidate();
            }
            activePage = page;
        }
        foreach (var (tab, _) in pages)
            tab.Paint += (_, e) => { if (tab.Tag is true) using (var b = new SolidBrush(Theme.Accent)) e.Graphics.FillRectangle(b, 10, tab.Height - 3, tab.Width - 20, 3); };
        simpleTab.Click += (_, _) => { Show(simple); SyncSimple(); };
        advancedTab.Click += (_, _) => { Show(advanced); ShowSection(); };
        appTab.Click += (_, _) => Show(app);
        Show(simple);

        var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(16, 2, 16, 6) };
        notice.ForeColor = Theme.Muted;
        footer.Controls.AddRange([save, notice]);
        Controls.Add(body); Controls.Add(footer); Controls.Add(tabLine); Controls.Add(tabs); Controls.Add(actions); Controls.Add(header);
        void FitLabels() {
            int width = Math.Max(200, ClientSize.Width - 70);
            controller.MaximumSize = new Size(Math.Max(120, width - select.Width - start.Width - 20), 0);
            state.MaximumSize = new Size(Math.Max(120, width - start.Width), 0);
            notice.MaximumSize = new Size(Math.Max(120, width - save.Width), 0);
        }
        Resize += (_, _) => FitLabels();
        FitLabels();
        pendingSave.Tick += (_, _) => {
            pendingSave.Stop();
            try { current.Save(); notice.Text = "Saved"; } catch (Exception e) { notice.Text = "Not saved: " + e.Message; }
        };
        active = current.Snapshot();
        SetBusy(false);
        SyncSimple();
        if (refreshDevices) Shown += (_, _) => {
            RefreshController();
            if (current.AutoStartRemapping) Start();
        };
        tray.Icon = Icon ?? SystemIcons.Application;
        tray.Text = "RL Remapper";
        tray.DoubleClick += (_, _) => RestoreFromTray();
        var trayMenu = new ContextMenuStrip();
        trayMenu.Items.Add("Open RL Remapper", null, (_, _) => RestoreFromTray());
        trayMenu.Items.Add("Quit", null, (_, _) => { RestoreFromTray(); Close(); });
        tray.ContextMenuStrip = trayMenu;
        Resize += (_, _) => {
            if (WindowState == FormWindowState.Minimized && current.MinimizeToTray) { tray.Visible = true; Hide(); }
        };
        FormClosed += (_, _) => { tray.Visible = false; tray.Dispose(); trayMenu.Dispose(); };
        FormClosed += (_, _) => {
            if (pendingSave.Enabled) { pendingSave.Stop(); try { current.Save(); } catch { } }
            pendingSave.Dispose(); menu.Dispose(); cancellation?.Dispose(); output.Dispose();
        };
    }

    /// <summary>One compact settings line: name, −, slider, +, value. Longer help appears on hover.</summary>
    sealed class SettingSlider
    {
        public readonly TableLayoutPanel Panel = new() { ColumnCount = 5, RowCount = 1, Height = 32, Margin = Padding.Empty };
        public readonly TrackBar Bar = new NoWheelTrackBar { AutoSize = false, Height = 26, TickStyle = TickStyle.None, BackColor = Theme.Panel, Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(4, 0, 4, 0) };
        public readonly Label Value = new() { AutoSize = false, Dock = DockStyle.Fill, ForeColor = Theme.Accent, TextAlign = ContentAlignment.MiddleRight, Margin = Padding.Empty };
        readonly double step;
        readonly Label name;
        readonly Func<Settings, double> get;
        /// <summary>Puts a small icon at the end of the name, inside the same column.</summary>
        public void AddIcon(Control icon)
        {
            name.AutoSize = true; name.Dock = DockStyle.None; name.Margin = Padding.Empty;
            var cell = new FlowLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, WrapContents = false, Padding = new Padding(0, 8, 0, 0) };
            icon.Margin = new Padding(2, 1, 0, 0);
            Panel.Controls.Remove(name);
            cell.Controls.AddRange([name, icon]);
            Panel.Controls.Add(cell, 0, 0);
        }
        readonly Func<double, string> format;
        public SettingSlider(MainForm form, string title, string help, double min, double max, double step,
            Func<Settings, double> get, Action<Settings, double> set, Func<double, string> format)
        {
            this.step = step; this.get = get; this.format = format;
            Bar.Minimum = (int)Math.Round(min / step); Bar.Maximum = (int)Math.Round(max / step);
            Bar.SmallChange = 1; Bar.LargeChange = Math.Max(1, (Bar.Maximum - Bar.Minimum) / 20);
            Panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 116));
            Panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 26));
            Panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 26));
            Panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 56));
            name = new Label { Text = title, AutoSize = false, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Margin = Padding.Empty, Cursor = Cursors.Help };
            var less = Theme.Button("−"); var more = Theme.Button("+");
            foreach (var b in new[] { less, more }) { b.AutoSize = false; b.Size = new Size(26, 24); b.Padding = Padding.Empty; b.Margin = Padding.Empty; b.Anchor = AnchorStyles.None; b.Font = new Font("Segoe UI", 10f); b.TextAlign = ContentAlignment.MiddleCenter; b.UseCompatibleTextRendering = true; }
            less.Click += (_, _) => Bar.Value = Math.Max(Bar.Minimum, Bar.Value - 1);
            more.Click += (_, _) => Bar.Value = Math.Min(Bar.Maximum, Bar.Value + 1);
            Panel.Controls.Add(name, 0, 0); Panel.Controls.Add(less, 1, 0); Panel.Controls.Add(Bar, 2, 0); Panel.Controls.Add(more, 3, 0); Panel.Controls.Add(Value, 4, 0);
            foreach (Control c in new Control[] { name, Bar, Value }) form.tips.SetToolTip(c, help);
            Bar.ValueChanged += (_, _) => {
                double value = Bar.Value * step;
                Value.Text = format(value);
                form.ApplyQuick(s => set(s, value));
            };
        }
        public void Sync(Settings s)
        {
            double value = get(s);
            Bar.Value = Math.Clamp((int)Math.Round(value / step), Bar.Minimum, Bar.Maximum);
            Value.Text = format(value);
        }
    }

    readonly ToolTip tips = Theme.Tips();
    readonly List<(StickMappingMode Mode, Button Button)> modeButtons = [];
    readonly Label modeHelp = new() { AutoSize = true, ForeColor = Theme.Muted, Font = Theme.Small, Margin = new Padding(0, 4, 0, 0) };

    static readonly Font SectionFont = new("Segoe UI Semibold", 8.25f);
    static Label SectionTitle(string text, int top = 12) => new() { Text = text.ToUpperInvariant(), Font = SectionFont, ForeColor = Theme.Muted, AutoSize = true, Margin = new Padding(0, top, 0, 4) };

    Control BuildSimplePage()
    {
        var page = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44));
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56));
        var stickCard = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Panel, Margin = new Padding(0, 0, 6, 0), Padding = new Padding(8, 12, 8, 6) };
        var stickTitle = new Label { Text = "LEFT STICK  ·  LIVE", Font = SectionFont, ForeColor = Theme.Muted, Dock = DockStyle.Top, Height = 22, Padding = new Padding(8, 0, 0, 0) };
        stickCard.Controls.Add(new StickView(() => Volatile.Read(ref active), current.ShowThumbDot, current.ShowGameDot, current.ShowZones, current.ZonesFollowThumb, (thumb, game, zones, followThumb) => {
            current.ShowThumbDot = thumb; current.ShowGameDot = game; current.ShowZones = zones; current.ZonesFollowThumb = followThumb;
            pendingSave.Stop(); pendingSave.Start();
        }) { Dock = DockStyle.Fill });
        stickCard.Controls.Add(stickTitle);

        FlowLayoutPanel Group(params Control[] controls) {
            var group = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = Padding.Empty };
            group.Controls.AddRange(controls); return group;
        }
        static string Percent(double v) => $"{v * 100:0.0}%";

        // --- Stick mode: three big buttons, the active one highlighted ---
        var modes = new TableLayoutPanel { ColumnCount = 3, RowCount = 1, Height = 42, Margin = Padding.Empty };
        foreach (var choice in Profiles)
        {
            modes.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.3f));
            var button = Theme.Button(choice.Label);
            button.AutoSize = false; button.Dock = DockStyle.Fill; button.Font = Theme.Heading; button.Margin = new Padding(0, 0, choice.Mode == Profiles[^1].Mode ? 0 : 6, 0);
            tips.SetToolTip(button, choice.Help);
            button.Click += (_, _) => { ApplyQuick(s => s.MappingMode = choice.Mode); ShowProfileSettings(); };
            modes.Controls.Add(button);
            modeButtons.Add((choice.Mode, button));
        }

        // --- Tuning ---
        var deadzone = new SettingSlider(this, "Deadzone", "Center deadzone: how far you must push before anything happens.",
            0, 0.2, 0.001, s => s.InnerDeadzone, (s, v) => s.InnerDeadzone = v, Percent);
        var outer = new SettingSlider(this, "Outer deadzone", "How far you push before it counts as full tilt (the max zone). 100% = only at the very edge. Lower = full tilt sooner.",
            0.5, 1, 0.005, s => s.MappingMode switch { StickMappingMode.Angular => s.AngularMaxZone, StickMappingMode.Radial => s.RadialMaxZone, _ => s.XMaxZone },
            (s, v) => { switch (s.MappingMode) { case StickMappingMode.Angular: s.AngularMaxZone = v; break; case StickMappingMode.Radial: s.RadialMaxZone = v; break; default: s.XMaxZone = s.YMaxZone = v; break; } },
            Percent);
        var xSnap = new SettingSlider(this, "X snap width", "Locks to straight up/down: sideways movement smaller than this is ignored.",
            0, 0.6, 0.005, s => s.XSnapWidth, (s, v) => s.XSnapWidth = v, Percent);
        var ySnap = new SettingSlider(this, "Y snap width", "Locks to straight left/right: up/down movement smaller than this is ignored.",
            0, 0.6, 0.005, s => s.YSnapWidth, (s, v) => s.YSnapWidth = v, Percent);
        var snapAngle = new SettingSlider(this, "Snap angle", "Directions this close to straight up, down, left or right snap onto them.",
            0, 44.5, 0.5, s => s.SnapAngleDeg, (s, v) => s.SnapAngleDeg = v, v => $"{v:0.0}°");
        var diagonalSnap = new SettingSlider(this, "Diagonal snap", "Directions this close to a perfect 45° diagonal become exactly 45°, so clean diagonals are easier. 0° = off. Straight directions are unchanged.",
            0, 20, 0.5, s => s.DiagonalSnapDeg, (s, v) => s.DiagonalSnapDeg = v, v => v == 0 ? "Off" : $"{v:0.0}°");
        // X and Y snap width with a link button beside them: when linked, moving one moves both.
        Label LinkIcon() => new() { Text = "\uE71B", Font = new Font("Segoe MDL2 Assets", 8f), AutoSize = false, Size = new Size(16, 16),
            TextAlign = ContentAlignment.MiddleCenter, Cursor = Cursors.Hand };
        Label[] links = [LinkIcon(), LinkIcon()];
        void StyleLink() {
            bool on = current.LinkSnapWidths;
            foreach (var l in links) {
                l.ForeColor = on ? Theme.Accent : Color.FromArgb(95, 100, 108);
                tips.SetToolTip(l, on ? "Linked: X and Y snap width move together. Click to adjust them separately." : "Not linked. Click to make X and Y snap width move together.");
            }
        }
        bool linking = false;
        void Follow(SettingSlider from, SettingSlider to) => from.Bar.ValueChanged += (_, _) => {
            if (linking || syncing || !current.LinkSnapWidths || to.Bar.Value == from.Bar.Value) return;
            linking = true; try { to.Bar.Value = from.Bar.Value; } finally { linking = false; }
        };
        Follow(xSnap, ySnap); Follow(ySnap, xSnap);
        void ToggleLink() {
            current.LinkSnapWidths = !current.LinkSnapWidths; pendingSave.Stop(); pendingSave.Start();
            if (current.LinkSnapWidths && ySnap.Bar.Value != xSnap.Bar.Value) ySnap.Bar.Value = xSnap.Bar.Value;
            StyleLink();
        }
        StyleLink();
        foreach (var l in links) l.Click += (_, _) => ToggleLink();
        xSnap.AddIcon(links[0]); ySnap.AddIcon(links[1]);
        axialSettings = Group(xSnap.Panel, ySnap.Panel);
        angularSettings = Group(snapAngle.Panel);
        squareToggle.ForeColor = Theme.Text;
        tips.SetToolTip(squareToggle, "Stretches the round stick into a square, so diagonals reach full tilt on both axes at once.");
        squareToggle.CheckedChanged += (_, _) => {
            bool on = squareToggle.Checked;
            ApplyQuick(s => { if (s.MappingMode == StickMappingMode.Angular) s.AngularSquareOutput = on; else s.SquareStick = on; });
            squareStrength.Panel.Visible = on;
        };
        squareStrength = new SettingSlider(this, "Square strength", "How far Square output reaches into the corners. 100% = full square (the original behavior). " +
            "Lower = a square with rounded corners: straight directions stay the same, diagonals reach partway (50% ≈ 84% into the corner). 0% = plain circle.",
            0, 1, 0.01, s => s.SquareStrength, (s, v) => s.SquareStrength = v, v => $"{v * 100:0}%");
        var sensitivity = new SettingSlider(this, "Sensitivity", "Another way to reach the corners: scales the whole stick up by the same amount in every direction, so nothing gets stretched, then caps it at the square's edges. " +
            "141% = a full push into a diagonal reaches the corner; straight directions are then full at about 71% of the push. 100% = off. Works with or without Square output.",
            1, 1.5, 0.01, s => s.Sensitivity, (s, v) => s.Sensitivity = v, v => $"{v * 100:0}%");

        // --- Optional rotation correction ---
        rotation = new SettingSlider(this, "Angle", "Only with Perfect circle. Corrects the angle of a turned grip. Push straight up. If the gray dot leans left of the top line, press + (clockwise) until the blue dot points straight up.",
            -20, 20, 0.5, s => s.StickRotationDeg, (s, v) => s.StickRotationDeg = v, v => v == 0 ? "0°" : $"{v:+0.0;-0.0}°");
        rotationSwitch.ForeColor = Theme.Text;
        tips.SetToolTip(rotationSwitch, "Makes your stick perfectly round (using your calibration) and fixes inputs that come out turned because of how you hold the controller. " +
            "Most sticks reach a bit further in the diagonals than straight up; this evens that out. Set Angle to 0 for roundness only. " +
            "Runs before the mode: center → make round → rotate → mode → game, so your deadzone and snapping stay lined up.");
        rotationSwitch.CheckedChanged += (_, _) => {
            if (syncing) return;
            bool on = rotationSwitch.Checked;
            ApplyQuick(s => s.RotationCorrection = on);
            ShowRotationSettings();
            if (on && !current.ShapeCalibrated)
                MessageBox.Show(this, "Before rotation works properly, calibrate your stick:\n\n" +
                    "click \"Calibrate…\", let go of the stick to measure the center,\nthen circle it slowly along the edge.\n\n" +
                    "This centers and rounds your inputs first, so rotating them keeps an even shape.",
                    "Calibrate first", MessageBoxButtons.OK, MessageBoxIcon.Information);
        };
        var calibrateHere = Theme.Button("Calibrate…");
        calibrateHere.Padding = new Padding(6, 1, 6, 1); calibrateHere.Margin = new Padding(8, 1, 0, 0);
        calibrateHere.Click += (_, _) => CalibrateStick();
        tips.SetToolTip(calibrateHere, "Measures your stick's center and outline so rotation keeps an even shape.");
        shapeStatus.Margin = new Padding(8, 5, 0, 0);
        // Shown as a two-way choice; the hidden checkbox keeps the existing on/off logic.
        rotationSwitch.Visible = false;
        Button ShapeChoice(string text, bool circle, string tip)
        {
            var b = Theme.Button(text); b.Padding = new Padding(8, 1, 8, 1); b.Margin = new Padding(0, 1, 2, 0);
            b.Click += (_, _) => rotationSwitch.Checked = circle;
            tips.SetToolTip(b, tip);
            return b;
        }
        var rawShape = ShapeChoice("Native", false, "Native: your controller's own outline, exactly as it reports it. Most sticks reach a bit further in the diagonals than straight up.");
        var roundShape = ShapeChoice("Perfect circle", true, "Perfect circle: made round from your calibration, so every direction reaches the same distance. Also lets you correct the angle of a turned grip.");
        void StyleShape()
        {
            foreach (var (b, on) in new[] { (rawShape, !rotationSwitch.Checked), (roundShape, rotationSwitch.Checked) })
            { b.BackColor = on ? Theme.Accent : Theme.Back; b.ForeColor = on ? Color.White : Theme.Muted; b.FlatAppearance.BorderColor = on ? Theme.Accent : Theme.Line; }
        }
        rotationSwitch.CheckedChanged += (_, _) => StyleShape();
        StyleShape();
        var rotationHeader = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 4, 0, 4) };
        rotationHeader.Controls.AddRange([rawShape, roundShape, shapeStatus, calibrateHere, rotationSwitch]);
        rotationSettings = Group(rotationWarning, rotation.Panel);
        // The calibration controls only matter while rotation is on.
        calibrationControls = [shapeStatus, calibrateHere];

        sliders.AddRange([deadzone, outer, xSnap, ySnap, snapAngle, diagonalSnap, squareStrength, sensitivity, rotation]);
        var divider = new Label { AutoSize = false, Height = 1, BackColor = Theme.Line, Margin = new Padding(0, 12, 0, 0) };
        var content = Group(
            SectionTitle("Stick mode", 0),
            modes, modeHelp,
            SectionTitle("Tuning"),
            deadzone.Panel, outer.Panel, axialSettings, angularSettings, diagonalSnap.Panel, squareToggle, squareStrength.Panel, sensitivity.Panel,
            divider,
            SectionTitle("Circularity"),
            rotationHeader, rotationSettings);
        // Scrolls only if the window is made very small.
        var scroller = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Panel, Margin = new Padding(6, 0, 0, 0), Padding = new Padding(16, 12, 16, 8) };
        scroller.Controls.Add(content);
        // Panels don't apply their padding to children that aren't docked, so place the content ourselves.
        content.Location = new Point(scroller.Padding.Left, scroller.Padding.Top);
        scroller.AutoScroll = false; scroller.HorizontalScroll.Enabled = false; scroller.HorizontalScroll.Visible = false; scroller.HorizontalScroll.Maximum = 0; scroller.AutoScroll = true;
        bool fitting = false;
        void Fit() {
            if (fitting) return;
            fitting = true;
            try { FitOnce(); FitOnce(); } // twice: hiding/showing the scrollbar changes the width
            finally { fitting = false; }
        }
        void FitOnce() {
            int width = Math.Max(220, scroller.ClientSize.Width - scroller.Padding.Horizontal);
            modes.Width = width;
            foreach (var slider in sliders) slider.Panel.Width = width;
            foreach (var row in linkedRows) row.Width = width;
            divider.Width = width;
            modeHelp.MaximumSize = rotationWarning.MaximumSize = new Size(width, 0);
            // Only show a scrollbar when the content really doesn't fit.
            if (!scroller.AutoScroll || scroller.VerticalScroll.Value == 0) content.Location = new Point(scroller.Padding.Left, scroller.Padding.Top + scroller.AutoScrollPosition.Y);
            bool needed = content.PreferredSize.Height + scroller.Padding.Vertical > scroller.ClientSize.Height + 1;
            if (scroller.AutoScroll != needed)
            {
                scroller.AutoScroll = needed;
                if (!needed) { scroller.AutoScrollMinSize = Size.Empty; scroller.VerticalScroll.Visible = false; scroller.PerformLayout(); }
            }
        }
        content.SizeChanged += (_, _) => Fit();
        scroller.Resize += (_, _) => Fit();
        scroller.VisibleChanged += (_, _) => Fit();
        Fit();
        page.Controls.Add(stickCard, 0, 0);
        page.Controls.Add(scroller, 1, 0);
        return page;
    }
    Control[] calibrationControls = [];
    Control[] linkedRows = [];

    // Advanced page: a list of sections on the left, only the chosen section's settings on the right.
    static readonly (string Name, string Help)[] AdvancedSections = [
        ("Stick", "Every setting for the stick mode you're using. Switch mode with Profile; the list follows it."),
        ("Triggers", "Ignore light pulls, or count a partial pull as a full press."),
        ("Turbo", "Buttons that tap over and over while held. Also in Remap buttons."),
        ("Stick correction", "Rotation and calibration of your left stick."),
        ("Controller", "Which controller and which axes the app reads."),
        ("Performance", "How often the app reads and sends input."),
    ];
    string advancedSection = "Stick";
    readonly Dictionary<string, Button> sectionButtons = [];
    readonly Label sectionTitle = new() { AutoSize = true, Font = Theme.Heading, ForeColor = Theme.Text, Margin = new Padding(0, 0, 0, 2) };
    readonly Label sectionHelp = new() { AutoSize = true, ForeColor = Theme.Muted, Font = Theme.Small, Margin = new Padding(0, 0, 0, 8) };

    Control BuildAdvancedPage()
    {
        var page = new Panel { Dock = DockStyle.Fill, Visible = false };
        var list = new FlowLayoutPanel { Dock = DockStyle.Left, Width = 158, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Theme.Panel, Padding = new Padding(6) };
        foreach (var (name, _) in AdvancedSections)
        {
            var b = Theme.Button(name);
            b.AutoSize = false; b.Size = new Size(146, 34); b.TextAlign = ContentAlignment.MiddleLeft; b.Margin = new Padding(0, 0, 0, 4);
            b.FlatAppearance.BorderSize = 0;
            b.Click += (_, _) => { advancedSection = name; ShowSection(); };
            sectionButtons[name] = b; list.Controls.Add(b);
        }
        var header = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(4, 4, 4, 2) };
        header.Controls.AddRange([sectionTitle, sectionHelp]);
        // Two cards like the Simple page: sections on the left, settings on the right.
        var right = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Panel, Padding = new Padding(12, 10, 12, 12) };
        right.Controls.Add(grid); right.Controls.Add(header);
        var gap = new Panel { Dock = DockStyle.Left, Width = 6 };
        page.Controls.Add(right); page.Controls.Add(gap); page.Controls.Add(list);
        return page;
    }

    void ShowSection()
    {
        if (grid.SelectedObject is not SettingsView view) return;
        string mode = current.MappingMode.ToString();
        string[] sections = advancedSection == "Stick" ? ["Profile", mode] : [advancedSection];
        bool changed = view.Sections == null || !view.Sections.SequenceEqual(sections);
        view.Sections = sections;
        foreach (var (name, b) in sectionButtons)
        {
            bool on = name == advancedSection;
            b.BackColor = on ? Theme.Accent : Theme.Panel; b.ForeColor = on ? Color.White : Theme.Text;
            b.Text = name == "Stick" ? $"Stick ({mode})" : name;
        }
        sectionTitle.Text = advancedSection == "Stick" ? $"Stick — {mode} mode" : advancedSection;
        sectionHelp.Text = AdvancedSections.First(s => s.Name == advancedSection).Help;
        if (changed) { grid.SelectedObject = view; grid.ExpandAllGridItems(); } else grid.Refresh();
    }

    void ResetStickSettings()
    {
        if (MessageBox.Show(this, "Reset the mode, deadzone, snapping, square and rotation to their defaults?\n\n" +
            "Your controller, button mapping and calibration are kept. Save a setup first if you want to come back to your current values.",
            "Reset stick settings", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        var defaults = current.Snapshot();
        Setups.ApplyTuning(defaults, Settings.CreateDefault());
        try { ReplaceTuning(defaults); notice.Text = "Stick settings reset to defaults"; }
        catch (Exception e) { MessageBox.Show(this, e.Message, "Could not reset"); }
    }

    /// <summary>Saved setups, in the top bar: separate from the settings they store.</summary>
    Control BuildSetupBar()
    {
        setups.BackColor = Theme.Back; setups.ForeColor = Theme.Text; setups.Width = 160; setups.Margin = new Padding(6, 4, 0, 0);
        tips.SetToolTip(setups, "Saved setups store your stick tuning under a name. Pick one to switch to it instantly.");
        var saveSetup = Theme.Button("Save…"); var deleteSetup = Theme.Button("Delete");
        foreach (var b in new[] { saveSetup, deleteSetup }) { b.Padding = new Padding(6, 1, 6, 1); b.Margin = new Padding(6, 2, 0, 0); }
        tips.SetToolTip(saveSetup, "Save your current stick tuning under a name.");
        setups.SelectedIndexChanged += (_, _) => {
            deleteSetup.Enabled = setups.SelectedIndex > 0;
            if (syncing || setups.SelectedIndex <= 0) return;
            string name = (string)setups.SelectedItem!;
            try { ReplaceTuning(Setups.Load(name, current)); notice.Text = $"Loaded setup \"{name}\""; }
            catch (Exception e) { MessageBox.Show(this, e.Message, $"Could not load \"{name}\""); }
        };
        saveSetup.Click += (_, _) => SaveSetup();
        deleteSetup.Click += (_, _) => {
            if (setups.SelectedIndex <= 0) return;
            string name = (string)setups.SelectedItem!;
            if (MessageBox.Show(this, $"Delete the saved setup \"{name}\"?\n\nYour current settings stay as they are.", "Delete setup", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            try { Setups.Delete(name); RefreshSetups(null); notice.Text = $"Deleted setup \"{name}\""; }
            catch (Exception e) { MessageBox.Show(this, e.Message, "Could not delete setup"); }
        };
        var bar = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty, Anchor = AnchorStyles.Right };
        Theme.Style(setups);
        bar.Controls.AddRange([new Label { Text = "Saved setup", AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(0, 7, 0, 0) }, setups, saveSetup, deleteSetup]);
        RefreshSetups(null);
        return bar;
    }

    /// <summary>Replaces the stick tuning with <paramref name="source"/>'s, applies it live and saves.</summary>
    void ReplaceTuning(Settings source)
    {
        var trial = current.Snapshot();
        Setups.ApplyTuning(trial, source);
        trial.Validate();
        Setups.ApplyTuning(current, source);
        Volatile.Write(ref active, current.Snapshot());
        grid.Refresh();
        SyncSimple();
        pendingSave.Stop(); pendingSave.Start();
    }

    void RefreshSetups(string? select)
    {
        bool wasSyncing = syncing;
        syncing = true;
        try {
            setups.Items.Clear();
            setups.Items.Add(NoSetup);
            foreach (var name in Setups.Names()) setups.Items.Add(name);
            setups.SelectedItem = select != null && setups.Items.Contains(select) ? select : NoSetup;
        }
        catch (Exception e) { notice.Text = "Could not read saved setups: " + e.Message; }
        finally { syncing = wasSyncing; }
    }

    void SaveSetup()
    {
        using var dialog = new Form { Text = "Save setup", Width = 380, Height = 170, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false,
            StartPosition = FormStartPosition.CenterParent, BackColor = Theme.Back, ForeColor = Theme.Text, Font = Theme.Body };
        Theme.Apply(dialog);
        var label = new Label { Text = "Name this setup (saves your current stick settings):", AutoSize = true, Location = new Point(14, 14) };
        var input = new TextBox { Location = new Point(16, 40), Width = 330, BackColor = Theme.Panel, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle,
            Text = setups.SelectedIndex > 0 ? (string)setups.SelectedItem! : "" };
        var ok = Theme.Button("Save", primary: true); ok.Location = new Point(196, 76); ok.DialogResult = DialogResult.OK;
        var cancel = Theme.Button("Cancel"); cancel.Location = new Point(272, 76); cancel.DialogResult = DialogResult.Cancel;
        dialog.Controls.AddRange([label, input, ok, cancel]);
        dialog.AcceptButton = ok; dialog.CancelButton = cancel;
        while (dialog.ShowDialog(this) == DialogResult.OK)
        {
            string name = input.Text.Trim();
            if (Setups.InvalidName(name) is { } problem) { MessageBox.Show(dialog, problem, "Save setup"); continue; }
            if (Setups.Exists(name) && MessageBox.Show(this, $"Replace the saved setup \"{name}\" with your current settings?", "Save setup", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) continue;
            try { Setups.Save(name, current); RefreshSetups(name); notice.Text = $"Saved setup \"{name}\""; }
            catch (Exception e) { MessageBox.Show(this, e.Message, "Could not save setup"); }
            return;
        }
    }

    readonly NotifyIcon tray = new();
    void RestoreFromTray()
    {
        Show(); WindowState = FormWindowState.Normal; Activate();
        tray.Visible = false;
    }

    Control BuildAppPage()
    {
        var page = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true,
            BackColor = Theme.Panel, Padding = new Padding(20, 14, 20, 14) };
        var hints = new List<Label>();
        void Option(string text, string help, Func<Settings, bool> get, Action<bool> set)
        {
            var box = new CheckBox { Text = text, AutoSize = true, Checked = get(current), ForeColor = Theme.Text, Margin = new Padding(0, 8, 0, 0), Cursor = Cursors.Hand };
            var hint = new Label { Text = help, AutoSize = true, ForeColor = Theme.Muted, Font = Theme.Small, Margin = new Padding(19, 1, 0, 6) };
            hints.Add(hint);
            box.CheckedChanged += (_, _) => {
                try { set(box.Checked); pendingSave.Stop(); pendingSave.Start(); Volatile.Write(ref active, current.Snapshot()); notice.Text = "Applied"; }
                catch (Exception e) { MessageBox.Show(this, e.Message, text); box.Checked = get(current); }
            };
            page.Controls.AddRange([box, hint]);
        }
        page.Controls.Add(SectionTitle("Start-up", 0));
        Option("Start remapping when the app opens", "Skips clicking Start remapping each time.",
            s => s.AutoStartRemapping, on => current.AutoStartRemapping = on);
        Option("Start with Windows", "Opens RL Remapper when you sign in to Windows.",
            s => s.StartWithWindows, on => { StartupRegistration.Set(on); current.StartWithWindows = on; });
        Option("Minimize to tray", "Minimizing hides the window next to the clock. Double-click the icon to bring it back.",
            s => s.MinimizeToTray, on => current.MinimizeToTray = on);
        page.Controls.Add(SectionTitle("Performance", 18));
        Option("Low CPU mode", "Uses about a third of a CPU core instead of a full one, but now and then an input arrives a few ms late. Leave it off for the most consistent input; turn it on for laptops on battery.",
            s => s.LowCpuMode, on => current.LowCpuMode = on);
        page.Resize += (_, _) => { foreach (var hint in hints) hint.MaximumSize = new Size(Math.Min(560, Math.Max(150, page.ClientSize.Width - 80)), 0); };
        return page;
    }

    void ShowProfileSettings()
    {
        var choice = Profiles.First(p => p.Mode == current.MappingMode);
        modeHelp.Text = choice.Help;
        foreach (var (mode, button) in modeButtons)
        {
            bool on = mode == current.MappingMode;
            button.BackColor = on ? Theme.Accent : Theme.Back;
            button.ForeColor = on ? Color.White : Theme.Muted;
            button.FlatAppearance.BorderColor = on ? Theme.Accent : Theme.Line;
            button.FlatAppearance.MouseOverBackColor = on ? Theme.Accent : Theme.PanelHover;
        }
        axialSettings.Visible = current.MappingMode == StickMappingMode.Axial;
        angularSettings.Visible = current.MappingMode == StickMappingMode.Angular;
        bool wasSyncing = syncing;
        syncing = true;
        try { squareToggle.Checked = current.MappingMode == StickMappingMode.Angular ? current.AngularSquareOutput : current.SquareStick; }
        finally { syncing = wasSyncing; }
        squareStrength.Panel.Visible = squareToggle.Checked;
    }

    void ShowRotationSettings()
    {
        bool on = current.RotationCorrection;
        rotationSettings.Visible = on;
        foreach (var c in calibrationControls) c.Visible = on;
        shapeStatus.Text = current.ShapeCalibrated ? "✓ Calibrated" : "Not calibrated";
        shapeStatus.ForeColor = current.ShapeCalibrated ? Theme.Good : Theme.Warn;
        rotationWarning.Visible = on && !current.ShapeCalibrated;
        rotationWarning.Text = "⚠ Calibrate first: the stick must be centered and made round before rotating, or the edges come out uneven.";
    }

    /// <summary>Applies a Simple-page change live (the remapper picks it up on its next poll) and saves shortly after.</summary>
    void ApplyQuick(Action<Settings> change)
    {
        if (syncing) return;
        var trial = current.Snapshot();
        change(trial);
        try { trial.Validate(); }
        catch (Exception e) { notice.Text = e.Message; SyncSimple(); return; }
        change(current);
        Volatile.Write(ref active, current.Snapshot());
        grid.Refresh();
        notice.Text = "Applied";
        pendingSave.Stop(); pendingSave.Start();
    }

    /// <summary>Shows the current settings on the Simple page without applying anything.</summary>
    void SyncSimple()
    {
        syncing = true;
        try {
            foreach (var slider in sliders) slider.Sync(current);
            rotationSwitch.Checked = current.RotationCorrection;
            ShowProfileSettings();
            ShowRotationSettings();
        }
        finally { syncing = false; }
    }

    void StyleGrid()
    {
        grid.BackColor = Theme.Panel; grid.ViewBackColor = Theme.Panel; grid.ViewForeColor = Theme.Text;
        grid.LineColor = Theme.Back; grid.CategoryForeColor = Theme.Text; grid.CategorySplitterColor = Theme.Panel;
        grid.HelpBackColor = Theme.Back; grid.HelpForeColor = Theme.Text; grid.ViewBorderColor = Theme.Panel;
        grid.HelpBorderColor = Theme.Panel; grid.DisabledItemForeColor = Theme.Muted;
        grid.SelectedItemWithFocusBackColor = Theme.Accent; grid.SelectedItemWithFocusForeColor = Color.White;
    }

    sealed class DarkColors : ProfessionalColorTable
    {
        public override Color MenuItemSelected => Theme.PanelHover;
        public override Color MenuItemBorder => Theme.Line;
        public override Color MenuBorder => Theme.Line;
        public override Color ToolStripDropDownBackground => Theme.Panel;
    }
    Settings active;
    bool SelectDevice()
    {
        if (busy) return false;
        try
        {
            var devices = HidHide.GamingDevices();
            if (devices.Count == 0) throw new InvalidOperationException("No physical gaming devices found. Plug in the controller and restart if drivers were just installed.");
            using var dialog = new Form { Text = "Choose your controller", Width = 540, Height = 300, StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false, Padding = new Padding(14) };
            Theme.Apply(dialog);
            var intro = new Label { Dock = DockStyle.Top, Height = 40, ForeColor = Theme.Muted,
                Text = "Pick the controller you play with. The app hides it from games so they only see the remapped one." };
            var list = new ListBox { Dock = DockStyle.Fill, DataSource = devices, DisplayMember = "Name", BackColor = Theme.Panel, ForeColor = Theme.Text, BorderStyle = BorderStyle.None, IntegralHeight = false, ItemHeight = 22, Font = Theme.Body };
            var row = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 10, 0, 0) };
            var confirm = Theme.Button("Use this controller", primary: true); confirm.DialogResult = DialogResult.OK; confirm.Margin = Padding.Empty;
            var cancelPick = Theme.Button("Cancel"); cancelPick.DialogResult = DialogResult.Cancel;
            row.Controls.AddRange([confirm, cancelPick]);
            dialog.Controls.Add(list); dialog.Controls.Add(intro); dialog.Controls.Add(row); dialog.AcceptButton = confirm; dialog.CancelButton = cancelPick;
            if (dialog.ShowDialog(this) != DialogResult.OK || list.SelectedItem is not HidHide.Device chosen) return false;
            current.DevicePath = chosen.Path; grid.Refresh(); current.Save();
            Volatile.Write(ref active, current.Snapshot()); controller.Text = $"Controller: {chosen.Name} · Connected";
            save.Enabled = false; notice.Text = "Settings saved"; return true;
        }
        catch (Exception e) { MessageBox.Show(this, e.Message, "Choose your controller"); }
        return false;
    }
    void RefreshController()
    {
        try {
            var devices = HidHide.GamingDevices();
            var chosen = devices.FirstOrDefault(d => d.Path.Equals(current.DevicePath, StringComparison.OrdinalIgnoreCase));
            if (chosen == null && devices.Count == 1) chosen = devices[0];
            controller.Text = chosen != null ? $"Controller: {chosen.Name} - Connected" : "Controller: " + (devices.Count == 0 ? "not connected" : "choose a controller");
        } catch { controller.Text = "Controller: connection unavailable"; }
    }
    void SetBusy(bool value)
    {
        busy = value; remap.Enabled = select.Enabled = troubleshooting.Enabled = calibrate.Enabled = !value;
        start.Enabled = true; start.Text = value ? "Stop remapping" : "Start remapping";
        start.BackColor = start.FlatAppearance.BorderColor = value ? Theme.Stop : Theme.Accent;
        start.FlatAppearance.MouseOverBackColor = ControlPaint.Light(start.BackColor, .15f);
    }
    // Waits for the controller to be unplugged, then runs the Player 1 preparation
    // (the old OK step) automatically. Does nothing to the controller itself.
    async void FixPlayerTwo()
    {
        if (busy) return;
        troubleshooting.Enabled = start.Enabled = remap.Enabled = select.Enabled = false;
        state.Text = "● Close Rocket League, then unplug your controller"; state.ForeColor = Theme.Warn; notice.Text = "";
        bool unplugged = false;
        try {
            for (int i = 0; i < 240 && !IsDisposed; i++) // up to 60 seconds
            {
                if ((await Task.Run(HidHide.GamingDevices)).Count == 0) { unplugged = true; break; }
                await Task.Delay(250);
            }
        }
        catch (Exception e) { state.Text = "● Player 2 fix stopped: " + e.Message; state.ForeColor = Theme.Stop; }
        if (IsDisposed) return;
        troubleshooting.Enabled = start.Enabled = remap.Enabled = select.Enabled = true;
        if (unplugged) Start(true);
        else if (state.Text.StartsWith("● Close Rocket")) { state.Text = "● Player 2 fix cancelled (controller wasn't unplugged)"; state.ForeColor = Theme.Muted; }
    }
    void Stop()
    {
        start.Enabled = false; state.Text = "● Stopping…"; state.ForeColor = Theme.Warn; cancellation?.Cancel();
    }
    async Task RestoreControllerVisibility()
    {
        if (busy) return;
        SetBusy(true); start.Enabled = false;
        notice.Text = "Restoring controller visibility...";
        try {
            output.Dispose();
            notice.Text = await restoreVisibility(current.DevicePath) ?? "Controller available to other apps";
        }
        catch (Exception e) { notice.Text = "Could not restore controller visibility: " + e.Message; }
        finally {
            SetBusy(false);
            if (closeRequested) { allowClose = true; Close(); }
        }
    }
    static async Task<string?> RestoreVisibility(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        try { await Task.Run(() => HidHide.Unhide(path)); return null; }
        catch (Exception e) { return "Could not restore controller visibility: " + e.Message; }
    }
    async void Start(bool preparePlayerOne = false)
    {
        if (busy) return;
        try {
            var candidates = HidHide.GamingDevices();
            if (preparePlayerOne) {
                if (candidates.Count != 0) throw new InvalidOperationException("Unplug your controller before continuing with Player 1 setup.");
            } else if (!candidates.Any(d => d.Path.Equals(current.DevicePath, StringComparison.OrdinalIgnoreCase))) {
                if (candidates.Count == 1) current.DevicePath = candidates[0].Path;
                else if (!SelectDevice()) return;
            }
            grid.Focus(); current.Validate(); current.Save(); Volatile.Write(ref active, current.Snapshot());
            save.Enabled = false; grid.Refresh();
        }
        catch (Exception e) { MessageBox.Show(this, e.Message, "Controller setup"); return; }
        string path = current.DevicePath;
        cancellation?.Dispose(); cancellation = new CancellationTokenSource();
        var token = cancellation.Token;
        SetBusy(true); state.Text = "● Starting…"; state.ForeColor = Theme.Warn; notice.Text = "";
        try {
            task = Task.Run(() => {
                if (preparePlayerOne) { output.Dispose(); HidHide.PrepareDisconnected(path); } else HidHide.Configure(path);
                token.ThrowIfCancellationRequested();
                new Runner(() => Volatile.Read(ref active), text => {
                    if (!IsDisposed && IsHandleCreated) BeginInvoke(() => { if (!token.IsCancellationRequested) { state.Text = "● " + text; state.ForeColor = text.StartsWith("Running") || text.StartsWith("Reconnected") ? Theme.Good : Theme.Warn; } });
                }, output, preparePlayerOne).Run(token);
            });
            await task;
            state.Text = "● Remapping off"; state.ForeColor = Theme.Muted;
        }
        catch (OperationCanceledException) { state.Text = "● Remapping off"; state.ForeColor = Theme.Muted; }
        catch (Exception e) { output.Dispose(); state.Text = "● Remapping stopped: " + e.Message; state.ForeColor = Theme.Stop; }
        finally {
            notice.Text = "Visibility unchanged. Use Troubleshooting to restore it.";
            SetBusy(false); RefreshController();
            if (closeRequested) {
                allowClose = true; Close();
            }
        }
    }
    void Inspect()
    {
        if (task is { IsCompleted: false }) { MessageBox.Show(this, "Stop remapping first, then open the controller inputs.", "RL Remapper"); return; }
        try
        {
            Environment.SetEnvironmentVariable("SDL_JOYSTICK_RAWINPUT", "0");
            if (Sdl.SDL_Init(Sdl.Joystick) != 0) throw new InvalidOperationException("SDL initialization failed");
            using var dialog = new Form { Text = "Controller inputs - move sticks and press buttons", Width = 620, Height = 500, StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, Padding = new Padding(14) };
            Theme.Apply(dialog);
            var label = new Label { Dock = DockStyle.Top, Height = 28, Font = Theme.Body, ForeColor = Theme.Muted, Padding = new Padding(2, 0, 0, 8) };
            var view = new InputsView { Dock = DockStyle.Fill };
            dialog.Controls.Add(view); dialog.Controls.Add(label);
            IntPtr js = Sdl.OpenPhysical(current.ControllerIndex);
            if (js == IntPtr.Zero) throw new InvalidOperationException("No physical controller found");
            using var timer = new System.Windows.Forms.Timer { Interval = 50 };
            timer.Tick += (_, _) => {
                Sdl.SDL_JoystickUpdate();
                if (Sdl.SDL_JoystickGetAttached(js) == 0) { label.Text = "Controller disconnected."; return; }
                label.Text = (System.Runtime.InteropServices.Marshal.PtrToStringUTF8(Sdl.SDL_JoystickName(js)) ?? "Controller") + "  ·  numbers match Remap buttons";
                var axes = new double[Sdl.SDL_JoystickNumAxes(js)];
                for (int i = 0; i < axes.Length; i++) axes[i] = Sdl.Axis(js, i);
                var held = new bool[Sdl.SDL_JoystickNumButtons(js)];
                for (int i = 0; i < held.Length; i++) held[i] = Sdl.SDL_JoystickGetButton(js, i) != 0;
                double A(int i) => i >= 0 && i < axes.Length ? axes[i] : 0;
                double T(int i) => i >= 0 && i < axes.Length ? (axes[i] + 1) / 2 : 0;
                view.SetState(A(current.StickXAxis), A(current.StickYAxis), A(current.RightStickXAxis), A(current.RightStickYAxis),
                    T(current.LeftTriggerAxis), T(current.RightTriggerAxis), axes, held, Sdl.SDL_JoystickNumHats(js) > 0 ? Sdl.SDL_JoystickGetHat(js, 0) : 0);
            };
            timer.Start(); dialog.ShowDialog(this); timer.Stop(); Sdl.SDL_JoystickClose(js);
        }
        catch (Exception e) { MessageBox.Show(this, e.Message, "Controller inputs"); }
        finally { Sdl.SDL_Quit(); }
    }
    void CalibrateStick()
    {
        if (task is { IsCompleted: false }) { MessageBox.Show(this, "Stop remapping first, then calibrate.", "RL Remapper"); return; }
        try
        {
            Environment.SetEnvironmentVariable("SDL_JOYSTICK_RAWINPUT", "0");
            if (Sdl.SDL_Init(Sdl.Joystick) != 0) throw new InvalidOperationException("SDL initialization failed");
            IntPtr js = Sdl.OpenPhysical(current.ControllerIndex);
            if (js == IntPtr.Zero) throw new InvalidOperationException("No physical controller found");
            try
            {
                var calibration = new StickCalibration(Settings.ProfileBins);
                using var dialog = new Form { Text = "Calibrate left stick", Width = 860, Height = 470, StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, Padding = new Padding(14) };
                Theme.Apply(dialog);
                var info = new Label { Dock = DockStyle.Fill, Font = new Font("Consolas", 10.5f), AutoSize = false, Padding = new Padding(10), BackColor = Theme.Panel, ForeColor = Theme.Text };
                var center = Theme.Button("Step 1: Measure center", primary: true);
                var outline = Theme.Button("Step 2: Circle the edge"); outline.Enabled = false;
                var accept = Theme.Button("Save"); accept.Enabled = false;
                var clear = Theme.Button("Remove calibration");
                var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(0, 10, 0, 0) };
                buttons.Controls.AddRange([center, outline, accept, clear]);
                void Highlight(Button on) { foreach (var hb in new[] { center, outline, accept }) { bool p = hb == on; hb.BackColor = hb.FlatAppearance.BorderColor = p ? Theme.Accent : Theme.Panel; hb.ForeColor = p ? Color.White : Theme.Text; } }
                var picture = new CalibrationView { Dock = DockStyle.Left, Width = 330, Margin = new Padding(0) };
                var spacer = new Panel { Dock = DockStyle.Left, Width = 12 };
                dialog.Controls.Add(info); dialog.Controls.Add(spacer); dialog.Controls.Add(picture); dialog.Controls.Add(buttons);
                string phase = "idle";
                int centerTicks = 0;
                center.Click += (_, _) => { calibration.ResetCenter(); phase = "center"; centerTicks = 0; outline.Enabled = accept.Enabled = false; };
                outline.Click += (_, _) => { calibration.ResetOutline(); phase = "outline"; };
                bool wasComplete = false;
                accept.Click += (_, _) => {
                    try {
                        current.StickCenterX = calibration.CenterX; current.StickCenterY = calibration.CenterY;
                        current.StickOuterProfile = calibration.ProfileString();
                        current.Save(); Volatile.Write(ref active, current.Snapshot()); grid.Refresh(); SyncSimple();
                        notice.Text = "Stick calibration saved"; dialog.Close();
                    } catch (Exception error) { MessageBox.Show(dialog, error.Message, "Could not save calibration"); }
                };
                clear.Click += (_, _) => {
                    current.StickCenterX = current.StickCenterY = 0; current.StickOuterProfile = "";
                    current.Save(); Volatile.Write(ref active, current.Snapshot()); grid.Refresh(); SyncSimple();
                    notice.Text = "Stick calibration removed"; dialog.Close();
                };
                using var timer = new System.Windows.Forms.Timer { Interval = 10 };
                timer.Tick += (_, _) => {
                    Sdl.SDL_JoystickUpdate();
                    if (Sdl.SDL_JoystickGetAttached(js) == 0) { info.Text = "Disconnected"; return; }
                    double x = Sdl.Axis(js, current.StickXAxis), y = Sdl.Axis(js, current.StickYAxis);
                    if (phase == "center") {
                        calibration.AddCenterSample(x, y);
                        if (++centerTicks >= 100) { phase = "idle"; outline.Enabled = true; Highlight(outline); }
                    }
                    else if (phase == "outline") {
                        calibration.AddOutlineSample(x, y);
                        accept.Enabled = calibration.Complete;
                        if (calibration.Complete && !wasComplete) { wasComplete = true; Highlight(accept); }
                    }
                    // Live preview with the saved rotation and the calibration in progress (or the saved one).
                    var preview = current.Snapshot();
                    preview.RotationCorrection = true; // show what correction would do, even while switched off
                    double[]? profile = current.ParseOuterProfile();
                    if (calibration.HasCenter) { preview.StickCenterX = calibration.CenterX; preview.StickCenterY = calibration.CenterY; }
                    if (calibration.Complete) profile = calibration.Profile();
                    var (cx, cy) = Transform.CorrectStick(x, y, preview, profile);
                    picture.SetState(x, y, calibration.CenterX, calibration.CenterY, calibration.Outline, phase);
                    static string Describe(double px, double py) {
                        double r = Math.Sqrt(px * px + py * py);
                        // Compass angle: 0 = up, positive = clockwise.
                        double a = Math.Atan2(px, -py) * 180 / Math.PI;
                        return r < 0.05 ? "  (centered)" : $"angle {a,7:+0.0;-0.0;0.0}°   radius {r:0.000}";
                    }
                    var b = new StringBuilder();
                    b.AppendLine(phase switch {
                        "center" => "Measuring the center… don't touch the stick.",
                        "outline" => calibration.Complete
                            ? "Edge done. Circle a few more times if you like, then click Save."
                            : $"Push the stick all the way out and circle slowly.\nRed parts of the ring still need measuring.  {calibration.Covered * 100 / Settings.ProfileBins}% done",
                        _ => calibration.HasCenter ? "Center measured. Now click Step 2." : "Let go of the stick, then click Step 1."
                    });
                    b.AppendLine();
                    b.AppendLine($"Raw:       {Describe(x, y)}");
                    b.AppendLine($"Corrected: {Describe(cx, cy)}");
                    b.AppendLine($"Rotation:  {current.StickRotationDeg:+0.0;-0.0;0.0}°  (Angle slider on the Simple page)");
                    b.AppendLine();
                    b.AppendLine("Tip: push to what feels like straight up. The Raw angle");
                    b.AppendLine("is how far your thumb is off; set the Angle to the");
                    b.AppendLine("opposite (for example Raw -6° → Angle +6°).");
                    if (calibration.HasCenter) b.AppendLine($"\nCenter offset: X {calibration.CenterX:+0.0000;-0.0000}  Y {calibration.CenterY:+0.0000;-0.0000}");
                    info.Text = b.ToString();
                };
                timer.Start(); dialog.ShowDialog(this); timer.Stop();
            }
            finally { Sdl.SDL_JoystickClose(js); }
        }
        catch (Exception e) { MessageBox.Show(this, e.Message, "Calibrate left stick"); }
        finally { Sdl.SDL_Quit(); }
    }
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (allowClose || !busy) { base.OnFormClosing(e); return; }
        e.Cancel = true;
        base.OnFormClosing(e);
        if (closeRequested) return;
        closeRequested = true;
        grid.Enabled = save.Enabled = false;
        Stop(); // The run (or an explicit restoration) finishes before closing.
    }
}

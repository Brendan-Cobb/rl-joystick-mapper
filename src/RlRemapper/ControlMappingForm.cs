namespace RlRemapper;

internal sealed class ControlMappingForm : Form
{
    sealed record Output(string Value, string Label);
    static readonly Output[] Outputs = [
        new("none", "Disabled"), new("a", "A / Cross"), new("b", "B / Circle"),
        new("x", "X / Square"), new("y", "Y / Triangle"), new("lb", "Left bumper"),
        new("rb", "Right bumper"), new("back", "Back / View"), new("start", "Start / Menu"),
        new("l3", "Left stick click"), new("r3", "Right stick click"), new("guide", "Guide"),
        new("dpad_up", "D-pad up"), new("dpad_down", "D-pad down"),
        new("dpad_left", "D-pad left"), new("dpad_right", "D-pad right") ];
    static readonly string[] AxisNames = ["Left stick horizontal", "Left stick vertical", "Right stick horizontal", "Right stick vertical", "Left trigger", "Right trigger"];
    static readonly string[] AxisPrompts = ["Move the left stick left or right", "Move the left stick up or down", "Move the right stick left or right", "Move the right stick up or down", "Pull the left trigger", "Pull the right trigger"];
    static int ButtonSteps => Outputs.Length - 1;
    static int TotalSteps => ButtonSteps + AxisNames.Length;
    double[] guideBaseline = [];
    readonly Settings draft;
    readonly DataGridView buttons = new() { Dock = DockStyle.Fill, AllowUserToAddRows = false,
        AllowUserToDeleteRows = false, RowHeadersVisible = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        MultiSelect = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill };
    readonly Label hint = new() { Dock = DockStyle.Bottom, Height = 55, Padding = new Padding(8), AutoEllipsis = true };
    readonly System.Windows.Forms.Timer timer = new() { Interval = 40 };
    readonly List<(ComboBox Combo, Action<int> Assign)> axes = [];
    readonly Label guidePrompt = new() { Dock = DockStyle.Top, Height = 85, Font = new Font("Segoe UI", 20), TextAlign = ContentAlignment.MiddleCenter, Text = "Set up your controller" };
    readonly Label guideProgress = new() { Dock = DockStyle.Top, Height = 30, TextAlign = ContentAlignment.MiddleCenter };
    readonly ListBox guideSummary = new() { Dock = DockStyle.Fill, IntegralHeight = false, Font = new Font("Segoe UI", 11) };
    readonly HashSet<string> learned = [];
    readonly Button skip = new() { Text = "Skip this control", AutoSize = true, Enabled = false };
    int guideStep = -1;
    bool waitForRelease;
    byte previousHat;
    IntPtr joystick;
    bool initialized;
    bool[] previous = [];
    ComboBox? learning;
    double[] baseline = [];
    public Settings Result => draft;

    readonly NumericUpDown turboSpeed = new() { Minimum = 30, Maximum = 500, Increment = 10, Width = 64, BackColor = Theme.Back, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle };
    readonly Dictionary<string, CheckBox> triggerTurbo = [];
    readonly ProgressBar guideBar = new() { Dock = DockStyle.Top, Height = 6, Maximum = 22, Style = ProgressBarStyle.Continuous };

    static Label Caption(string text, Font? font = null, Color? color = null) =>
        new() { Text = text, AutoSize = true, Font = font ?? Theme.Body, ForeColor = color ?? Theme.Text, Margin = new Padding(0, 0, 0, 6) };

    public ControlMappingForm(Settings settings)
    {
        draft = settings.Snapshot();
        Text = "Remap buttons"; Width = 820; Height = 660; MinimumSize = new Size(800, 600);
        StartPosition = FormStartPosition.CenterParent;
        Theme.Apply(this);

        // Tabs are switched with the two buttons at the top; the tab strip itself is hidden.
        var tabs = new TabControl { Dock = DockStyle.Fill, Appearance = TabAppearance.FlatButtons, ItemSize = new Size(0, 1), SizeMode = TabSizeMode.Fixed };
        var guideTab = new TabPage("Guided setup") { BackColor = Theme.Back };
        var buttonTab = new TabPage("Manual setup") { BackColor = Theme.Back };
        tabs.TabPages.AddRange([guideTab, buttonTab]);
        var guideSwitch = Theme.Button("Guided setup"); var manualSwitch = Theme.Button("Manual setup and turbo");
        void StyleSwitch()
        {
            foreach (var (b, on) in new[] { (guideSwitch, tabs.SelectedIndex == 0), (manualSwitch, tabs.SelectedIndex == 1) })
            { b.BackColor = on ? Theme.Accent : Theme.Panel; b.ForeColor = on ? Color.White : Theme.Muted; b.FlatAppearance.BorderColor = on ? Theme.Accent : Theme.Line; }
        }
        guideSwitch.Click += (_, _) => tabs.SelectedIndex = 0;
        manualSwitch.Click += (_, _) => tabs.SelectedIndex = 1;
        tabs.SelectedIndexChanged += (_, _) => {
            StyleSwitch();
            learning = null;
            if (tabs.SelectedIndex != 0 && guideStep >= 0) {
                guideStep = -1; skip.Enabled = false; guidePrompt.Text = "Set up your controller";
                guideProgress.Text = "Your identified controls are kept. Start guided setup to repeat.";
            }
        };
        var top = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(14, 12, 14, 6) };
        top.Controls.AddRange([guideSwitch, manualSwitch]);
        StyleSwitch();

        // Guided setup: one big prompt at a time.
        var guideIntro = new Label { Dock = DockStyle.Top, AutoSize = false, Height = 46, Padding = new Padding(14, 6, 14, 0), ForeColor = Theme.Muted,
            Text = "The quickest way: press Start, then press each button and move each stick or trigger the app asks for.\nCan't find one? Click Skip. Nothing changes until you click Save." };
        guidePrompt.Text = "Set up your controller"; guidePrompt.Font = new Font("Segoe UI Semibold", 20); guidePrompt.ForeColor = Theme.Text; guidePrompt.Height = 70;
        guideProgress.ForeColor = Theme.Muted; guideProgress.Height = 26;
        var guideActions = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(14, 6, 14, 8) };
        var begin = Theme.Button("Start guided setup", primary: true);
        begin.Click += (_, _) => {
            if (joystick == IntPtr.Zero || Sdl.SDL_JoystickGetAttached(joystick) == 0) { hint.Text = "Connect the controller and reopen this window to run guided setup."; return; }
            BeginGuidedSetup();
        };
        var skipStyle = Theme.Button("Skip this control");
        skip.FlatStyle = FlatStyle.Flat; skip.BackColor = skipStyle.BackColor; skip.ForeColor = Theme.Text; skip.Padding = skipStyle.Padding;
        skip.FlatAppearance.BorderColor = Theme.Line; skip.UseVisualStyleBackColor = false; skip.Cursor = Cursors.Hand; skipStyle.Dispose();
        skip.Click += (_, _) => NextGuidedStep();
        guideActions.Controls.AddRange([begin, skip]);
        guideSummary.BackColor = Theme.Panel; guideSummary.ForeColor = Theme.Text; guideSummary.BorderStyle = BorderStyle.None;
        guideSummary.Font = Theme.Body; guideSummary.DrawMode = DrawMode.OwnerDrawFixed; guideSummary.ItemHeight = 24;
        guideSummary.DrawItem += (_, e) => {
            if (e.Index < 0) return;
            string item = (string)guideSummary.Items[e.Index];
            bool current = e.Index == guideStep;
            using (var back = new SolidBrush(current ? Theme.PanelHover : Theme.Panel)) e.Graphics.FillRectangle(back, e.Bounds);
            var parts = item.Split(" — ", 2);
            string state = parts.Length > 1 ? parts[1] : "";
            var (mark, color) = state switch {
                "Identified" => ("✓", Theme.Good), "Existing mapping" or "Automatic for D-pad hats" => ("•", Theme.Accent), _ => ("–", Theme.Muted) };
            TextRenderer.DrawText(e.Graphics, mark, Theme.Body, new Point(e.Bounds.X + 10, e.Bounds.Y + 3), color);
            TextRenderer.DrawText(e.Graphics, parts[0], current ? Theme.Heading : Theme.Body, new Point(e.Bounds.X + 30, e.Bounds.Y + 3), Theme.Text);
            string label = state switch { "Existing mapping" => "Already set", "Automatic for D-pad hats" => "Automatic", "Not assigned" => "Not set", _ => state };
            var size = TextRenderer.MeasureText(label, Theme.Small);
            TextRenderer.DrawText(e.Graphics, label, Theme.Small, new Point(e.Bounds.Right - size.Width - 14, e.Bounds.Y + 4), color);
        };
        var summaryHolder = new Panel { Dock = DockStyle.Fill, Padding = new Padding(14, 0, 14, 4), BackColor = Theme.Back };
        summaryHolder.Controls.Add(guideSummary);
        guideTab.Controls.Add(summaryHolder); guideTab.Controls.Add(guideActions); guideTab.Controls.Add(guideBar);
        guideTab.Controls.Add(guideProgress); guideTab.Controls.Add(guidePrompt); guideTab.Controls.Add(guideIntro);

        // Manual setup: sticks and triggers on top, buttons with turbo below.
        var manual = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(14, 4, 14, 4), BackColor = Theme.Back };
        manual.RowStyles.Add(new RowStyle(SizeType.AutoSize)); manual.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        manual.RowStyles.Add(new RowStyle(SizeType.AutoSize)); manual.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); manual.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var axisTitle = Caption("STICKS AND TRIGGERS", new Font("Segoe UI Semibold", 8.25f), Theme.Muted);
        var axisPanel = new TableLayoutPanel { AutoSize = true, ColumnCount = 8, Dock = DockStyle.Top, Margin = new Padding(0, 0, 0, 8) };
        for (int half = 0; half < 2; half++) {
            axisPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 112));
            axisPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 96));
            axisPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            axisPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, half == 0 ? 92 : 80));
        }
        var buttonTitle = Caption("BUTTONS  —  press a button on your controller to jump to its row", new Font("Segoe UI Semibold", 8.25f), Theme.Muted);
        buttons.Columns.Add(new DataGridViewTextBoxColumn { Name = "Input", HeaderText = "Your button", ReadOnly = true, FillWeight = 35 });
        buttons.Columns.Add(new DataGridViewComboBoxColumn { Name = "Output", HeaderText = "Sends to the game as", DataSource = Outputs,
            DisplayMember = "Label", ValueMember = "Value", DisplayStyle = DataGridViewComboBoxDisplayStyle.ComboBox, FlatStyle = FlatStyle.Flat, FillWeight = 50 });
        buttons.Columns.Add(new DataGridViewCheckBoxColumn { Name = "Turbo", HeaderText = "Turbo", FillWeight = 15, ToolTipText = "Tick to tap this button over and over while you hold it." });
        buttons.EditMode = DataGridViewEditMode.EditOnEnter;
        buttons.BackgroundColor = Theme.Panel; buttons.GridColor = Theme.Line; buttons.BorderStyle = BorderStyle.None;
        buttons.EnableHeadersVisualStyles = false; buttons.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
        buttons.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle { BackColor = Theme.Back, ForeColor = Theme.Muted, Font = Theme.Small, SelectionBackColor = Theme.Back, Padding = new Padding(4, 0, 0, 0) };
        buttons.ColumnHeadersHeight = 28; buttons.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        buttons.DefaultCellStyle = new DataGridViewCellStyle { BackColor = Theme.Panel, ForeColor = Theme.Text, SelectionBackColor = Color.FromArgb(50, 76, 120), SelectionForeColor = Theme.Text, Padding = new Padding(4, 0, 0, 0) };
        buttons.RowTemplate.Height = 28; buttons.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        buttons.AllowUserToResizeRows = false;
        buttons.CurrentCellDirtyStateChanged += (_, _) => { if (buttons.IsCurrentCellDirty && buttons.CurrentCell is DataGridViewCheckBoxCell) buttons.CommitEdit(DataGridViewDataErrorContexts.Commit); };
        var turboRow = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, Margin = new Padding(0, 6, 0, 0) };
        turboSpeed.Value = Math.Clamp(draft.TurboTapMs, 30, 500);
        var turboRate = Caption("", Theme.Small, Theme.Muted);
        void Rate() => turboRate.Text = $"≈ {1000.0 / (double)turboSpeed.Value:0.#} taps a second.  Turbo is a macro: fine in casual, some tournaments ban it. Don't also use your controller's own turbo on the same button.";
        turboSpeed.ValueChanged += (_, _) => Rate(); Rate();
        var speedLabel = Caption("Turbo speed", Theme.Body); speedLabel.Margin = new Padding(0, 4, 6, 0);
        var msLabel = Caption("ms per tap", Theme.Body, Theme.Muted); msLabel.Margin = new Padding(4, 4, 12, 0);
        turboRate.Margin = new Padding(0, 5, 0, 0); turboRate.MaximumSize = new Size(470, 0);
        turboRow.Controls.AddRange([speedLabel, turboSpeed, msLabel, turboRate]);
        manual.Controls.Add(axisTitle, 0, 0); manual.Controls.Add(axisPanel, 0, 1);
        manual.Controls.Add(buttonTitle, 0, 2); manual.Controls.Add(buttons, 0, 3); manual.Controls.Add(turboRow, 0, 4);
        buttons.Dock = DockStyle.Fill;
        buttonTab.Controls.Add(manual);

        // Bottom: status on the left, Reset | Cancel | Save on the right.
        hint.Dock = DockStyle.Bottom; hint.Height = 40; hint.Padding = new Padding(14, 8, 14, 0); hint.ForeColor = Theme.Muted; hint.BackColor = Theme.Back;
        var actions = new TableLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, ColumnCount = 4, Padding = new Padding(14, 4, 14, 12) };
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); actions.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var save = Theme.Button("Save mappings", primary: true);
        save.Click += (_, _) => {
            try {
                buttons.EndEdit();
                draft.ButtonMappings = string.Join("\n", buttons.Rows.Cast<DataGridViewRow>().Select(row => $"{row.Index}={row.Cells[1].Value ?? "none"}"));
                foreach (var axis in axes) axis.Assign(axis.Combo.SelectedIndex);
                var turbo = TurboButtons.None;
                foreach (DataGridViewRow row in buttons.Rows)
                    if (row.Cells[2].Value is true && TurboFor((string?)row.Cells[1].Value) is { } flag) turbo |= flag;
                if (triggerTurbo.TryGetValue("Left trigger", out var lt) && lt.Checked) turbo |= TurboButtons.LT;
                if (triggerTurbo.TryGetValue("Right trigger", out var rt) && rt.Checked) turbo |= TurboButtons.RT;
                draft.TurboButtons = turbo; draft.TurboTapMs = (int)turboSpeed.Value;
                draft.Validate(); DialogResult = DialogResult.OK; Close();
            } catch (Exception error) { MessageBox.Show(this, error.Message, "Check mappings"); }
        };
        var cancel = Theme.Button("Cancel"); cancel.DialogResult = DialogResult.Cancel;
        var defaults = Theme.Button("Reset mappings");
        defaults.Click += (_, _) => {
            var original = new Settings();
            FillButtons(original);
            int[] indices = [original.StickXAxis, original.StickYAxis, original.RightStickXAxis, original.RightStickYAxis, original.LeftTriggerAxis, original.RightTriggerAxis];
            for (int i = 0; i < axes.Count; i++) axes[i].Combo.SelectedIndex = indices[i];
            foreach (var box in triggerTurbo.Values) box.Checked = false;
            turboSpeed.Value = original.TurboTapMs;
            guideStep = -1; skip.Enabled = false; learned.Clear(); guidePrompt.Text = "Set up your controller"; guideProgress.Text = ""; guideBar.Value = 0; RefreshGuideSummary();
            learning = null; hint.Text = "Defaults restored in this window. Save to keep them, or Cancel to discard.";
        };
        save.Margin = new Padding(0);
        actions.Controls.Add(defaults, 0, 0); actions.Controls.Add(cancel, 2, 0); actions.Controls.Add(save, 3, 0);
        CancelButton = cancel; AcceptButton = null;
        // Hide the tab control's light border by letting it overhang a holder panel.
        var tabHolder = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Back };
        tabs.Dock = DockStyle.None; tabHolder.Controls.Add(tabs);
        tabHolder.Resize += (_, _) => tabs.SetBounds(-4, -6, tabHolder.Width + 8, tabHolder.Height + 10);
        Controls.Add(tabHolder); Controls.Add(top); Controls.Add(hint); Controls.Add(actions);
        Shown += (_, _) => {
            try {
                Environment.SetEnvironmentVariable("SDL_JOYSTICK_RAWINPUT", "0");
                if (Sdl.SDL_Init(Sdl.Joystick) != 0) throw new InvalidOperationException("Cannot initialize controller input.");
                initialized = true;
                joystick = Sdl.OpenPhysical(draft.ControllerIndex);
                FillButtons(draft);
                int count = Math.Max(6, joystick == IntPtr.Zero ? 0 : Sdl.SDL_JoystickNumAxes(joystick));
                AddAxis("Left stick X", draft.StickXAxis, value => draft.StickXAxis = value, count, axisPanel);
                AddAxis("Left stick Y", draft.StickYAxis, value => draft.StickYAxis = value, count, axisPanel);
                AddAxis("Right stick X", draft.RightStickXAxis, value => draft.RightStickXAxis = value, count, axisPanel);
                AddAxis("Right stick Y", draft.RightStickYAxis, value => draft.RightStickYAxis = value, count, axisPanel);
                AddAxis("Left trigger", draft.LeftTriggerAxis, value => draft.LeftTriggerAxis = value, count, axisPanel, draft.TurboButtons.HasFlag(TurboButtons.LT));
                AddAxis("Right trigger", draft.RightTriggerAxis, value => draft.RightTriggerAxis = value, count, axisPanel, draft.TurboButtons.HasFlag(TurboButtons.RT));
                if (joystick != IntPtr.Zero) {
                    previous = new bool[Sdl.SDL_JoystickNumButtons(joystick)];
                    timer.Tick += (_, _) => ReadInput(); timer.Start();
                    hint.Text = "Controller connected. New here? Use Start guided setup.";
                } else hint.Text = "No controller connected. You can still edit and save; reconnect and reopen to detect buttons live.";
            } catch (Exception error) {
                FillButtons(draft); save.Enabled = axes.Count == 6;
                hint.Text = error.Message;
            }
        };
    }
    static TurboButtons? TurboFor(string? output) => output switch {
        "a" => TurboButtons.A, "b" => TurboButtons.B, "x" => TurboButtons.X, "y" => TurboButtons.Y,
        "lb" => TurboButtons.LB, "rb" => TurboButtons.RB, "back" => TurboButtons.Back, "start" => TurboButtons.Start,
        "l3" => TurboButtons.L3, "r3" => TurboButtons.R3,
        "dpad_up" => TurboButtons.DpadUp, "dpad_down" => TurboButtons.DpadDown, "dpad_left" => TurboButtons.DpadLeft, "dpad_right" => TurboButtons.DpadRight,
        _ => null };
    void FillButtons(Settings settings)
    {
        var mapped = settings.ParseButtons().ToDictionary(pair => pair.Index, pair => pair.Mask);
        int count = Math.Max(10, mapped.Count == 0 ? 0 : mapped.Keys.Max() + 1);
        if (joystick != IntPtr.Zero) count = Math.Max(count, Sdl.SDL_JoystickNumButtons(joystick));
        buttons.Rows.Clear();
        for (int i = 0; i < count; i++) {
            ushort mask = mapped.GetValueOrDefault(i);
            string value = Outputs.First(output => new Settings { ButtonMappings = $"0={output.Value}" }.ParseButtons()[0].Mask == mask).Value;
            buttons.Rows.Add($"Button {i + 1}", value, TurboFor(value) is { } flag && settings.TurboButtons.HasFlag(flag));
        }
        RefreshGuideSummary();
    }
    void RefreshGuideSummary()
    {
        guideSummary.Items.Clear();
        foreach (var output in Outputs.Skip(1)) {
            bool assigned = buttons.Rows.Cast<DataGridViewRow>().Any(row => (string?)row.Cells[1].Value == output.Value);
            guideSummary.Items.Add($"{output.Label} — {(learned.Contains(output.Value) ? "Identified" : assigned ? "Existing mapping" : output.Value.StartsWith("dpad_") ? "Automatic for D-pad hats" : "Not assigned")}");
        }
        foreach (var name in AxisNames)
            guideSummary.Items.Add($"{name} — {(learned.Contains(name) ? "Identified" : "Existing mapping")}");
    }
    void BeginGuidedSetup()
    {
        guideStep = 0; learned.Clear(); learning = null; waitForRelease = true;
        if (joystick != IntPtr.Zero) {
            Sdl.SDL_JoystickUpdate();
            guideBaseline = Enumerable.Range(0, Sdl.SDL_JoystickNumAxes(joystick)).Select(i => Sdl.Axis(joystick, i)).ToArray();
        }
        RefreshGuideSummary();
        skip.Enabled = true; ShowGuidedStep();
    }
    void ShowGuidedStep()
    {
        guidePrompt.Text = guideStep < ButtonSteps ? $"Press {Outputs[guideStep + 1].Label}" : AxisPrompts[guideStep - ButtonSteps];
        guideProgress.Text = $"Control {guideStep + 1} of {TotalSteps}";
        guideSummary.SelectedIndex = guideStep; guideBar.Value = Math.Min(guideBar.Maximum, guideStep);
        hint.Text = guideStep < ButtonSteps ? "Release all buttons, then press the requested button. Skip it if unavailable." : "Return sticks to center and release triggers, then move only the requested control.";
    }
    void NextGuidedStep()
    {
        guideStep++; waitForRelease = true;
        if (guideStep >= TotalSteps) {
            guideStep = -1; skip.Enabled = false; guidePrompt.Text = "Controller setup complete"; guideBar.Value = guideBar.Maximum;
            guideProgress.Text = "Click Save mappings to keep it"; hint.Text = "All done. Check the list, then Save. To add turbo or fine-tune, open Manual setup and turbo.";
        } else ShowGuidedStep();
    }
    void ApplyGuidedButton(int index)
    {
        if (guideStep < 0 || guideStep >= ButtonSteps || waitForRelease) return;
        var output = Outputs[guideStep + 1];
        // A named output has one identified physical source; remove its old binding.
        foreach (DataGridViewRow row in buttons.Rows)
            if ((string?)row.Cells[1].Value == output.Value) row.Cells[1].Value = "none";
        buttons.Rows[index].Cells[1].Value = output.Value;
        learned.Add(output.Value); RefreshGuideSummary(); NextGuidedStep();
    }
    void ReadGuidedAxes(double[] values)
    {
        if (guideStep < ButtonSteps || guideStep >= TotalSteps || values.Length == 0 || values.Length != guideBaseline.Length) return;
        var moved = values.Select((value, index) => (Index: index, Delta: Math.Abs(value - guideBaseline[index])))
            .OrderByDescending(axis => axis.Delta).ToArray();
        if (waitForRelease) {
            if (moved[0].Delta < 0.15) waitForRelease = false;
            return;
        }
        // Ignore small drift and ambiguous movements of two controls at once.
        if (moved[0].Delta <= 0.35 || (moved.Length > 1 && moved[1].Delta > 0.25)) return;
        int step = guideStep - ButtonSteps;
        axes[step].Combo.SelectedIndex = moved[0].Index;
        learned.Add(AxisNames[step]); RefreshGuideSummary(); NextGuidedStep();
    }
    void AddAxis(string name, int selected, Action<int> assign, int count, TableLayoutPanel panel, bool? turbo = null)
    {
        var combo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill, FlatStyle = FlatStyle.Flat, BackColor = Theme.Panel, ForeColor = Theme.Text, Margin = new Padding(0, 3, 8, 3) };
        Theme.Style(combo);
        for (int i = 0; i < Math.Max(count, selected + 1); i++) combo.Items.Add($"Axis {i + 1}");
        combo.SelectedIndex = selected;
        var learn = Theme.Button("Detect"); learn.Padding = new Padding(6, 0, 6, 0); learn.Margin = new Padding(0, 2, 8, 2);
        learn.Click += (_, _) => {
            if (joystick == IntPtr.Zero || Sdl.SDL_JoystickGetAttached(joystick) == 0) { hint.Text = "Reconnect the controller and reopen this editor to learn inputs."; return; }
            Sdl.SDL_JoystickUpdate();
            baseline = Enumerable.Range(0, Sdl.SDL_JoystickNumAxes(joystick)).Select(i => Sdl.Axis(joystick, i)).ToArray();
            learning = combo; hint.Text = $"Detecting {name}: move only that control now.";
        };
        // Two per row: X and Y of a stick, or left and right trigger, side by side.
        int row = axes.Count / 2, column = axes.Count % 2 * 4;
        if (panel.RowCount <= row) panel.RowCount = row + 1;
        panel.Controls.Add(new Label { Text = name, AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = Theme.Text, Margin = new Padding(0, 6, 8, 6) }, column, row);
        panel.Controls.Add(combo, column + 1, row); panel.Controls.Add(learn, column + 2, row);
        if (turbo is bool on) {
            var box = new CheckBox { Text = "Turbo", Checked = on, AutoSize = true, ForeColor = Theme.Text, Anchor = AnchorStyles.Left, Margin = new Padding(4, 5, 0, 0) };
            triggerTurbo[name] = box; panel.Controls.Add(box, column + 3, row);
        }
        axes.Add((combo, assign));
    }
    void ReadInput()
    {
        if (joystick == IntPtr.Zero || Sdl.SDL_JoystickGetAttached(joystick) == 0) { hint.Text = "Controller disconnected. Save your edits or reopen this editor after reconnecting."; return; }
        Sdl.SDL_JoystickUpdate();
        bool[] pressedButtons = Enumerable.Range(0, previous.Length).Select(i => Sdl.SDL_JoystickGetButton(joystick, i) != 0).ToArray();
        byte hat = Sdl.SDL_JoystickNumHats(joystick) > 0 ? Sdl.SDL_JoystickGetHat(joystick, 0) : (byte)0;
        if (guideStep >= 0 && guideStep < ButtonSteps && !pressedButtons.Any(value => value) && hat == 0) waitForRelease = false;
        bool accepted = false;
        for (int i = 0; i < previous.Length; i++) {
            bool pressed = pressedButtons[i];
            if (guideStep >= 0 && guideStep < ButtonSteps && pressed && !previous[i] && !waitForRelease && !accepted) {
                ApplyGuidedButton(i); accepted = true;
            } else if (guideStep < 0 && pressed && !previous[i] && !buttons.IsCurrentCellInEditMode) {
                buttons.CurrentCell = buttons.Rows[i].Cells[0];
                hint.Text = $"Button {i + 1} pressed. Pick what it sends, and tick Turbo if you want it to repeat.";
            }
            previous[i] = pressed;
        }
        if (!accepted && guideStep >= 0 && guideStep < ButtonSteps && !waitForRelease && hat != previousHat && hat != 0) {
            string value = Outputs[guideStep + 1].Value;
            byte expected = value switch { "dpad_up" => 1, "dpad_right" => 2, "dpad_down" => 4, "dpad_left" => 8, _ => 0 };
            if (expected != 0 && hat == expected) { learned.Add(value); RefreshGuideSummary(); NextGuidedStep(); }
        }
        previousHat = hat;
        if (guideStep >= ButtonSteps)
            ReadGuidedAxes(Enumerable.Range(0, Sdl.SDL_JoystickNumAxes(joystick)).Select(i => Sdl.Axis(joystick, i)).ToArray());
        if (learning != null && baseline.Length > 0) {
            var moved = Enumerable.Range(0, baseline.Length).Select(i => (Index: i, Delta: Math.Abs(Sdl.Axis(joystick, i) - baseline[i]))).OrderByDescending(axis => axis.Delta).First();
            if (moved.Delta > 0.35) { learning.SelectedIndex = moved.Index; learning = null; hint.Text = $"Found it: Axis {moved.Index + 1}. Save when you're done."; }
        }
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) {
            timer.Stop(); timer.Dispose();
            if (joystick != IntPtr.Zero) { Sdl.SDL_JoystickClose(joystick); joystick = IntPtr.Zero; }
            if (initialized) { Sdl.SDL_Quit(); initialized = false; }
        }
        base.Dispose(disposing);
    }
}

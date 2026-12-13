using System.ComponentModel;
using System.Text.Json;

namespace RlRemapper;

public enum StickMappingMode
{
    Angular = 0,
    Axial = 1,
    Radial = 2
}

public sealed class Settings
{
    [Category("Stick mapping")][DisplayName("Profile")]
    [Description("Left-stick transformation. Radial preserves input direction with a shared magnitude response. Angular keeps the original angular snapping and square output. Axial separates the center deadzone from axial strips.")]
    public StickMappingMode MappingMode { get; set; } = StickMappingMode.Angular;
    [Category("Stick mapping")][DisplayName("Inner deadzone")]
    [Description("Circular center deadzone as a fraction of full stick travel (0–1). Also supplies the unchanged right-stick cutoff. Radial rescales travel from this boundary to Radial max zone. Axial requires room for the center blend.")]
    public double InnerDeadzone { get; set; } = 0.05;
    [Category("Angular")][DisplayName("Outer ring threshold")]
    [Description("Angular only: input radius where angular snapping begins, from 0 to 1. Square conversion still applies below this threshold.")]
    public double OuterRingThreshold { get; set; } = 0;
    [Category("Angular")][DisplayName("Snap angle (degrees)")]
    [Description("Angular only: cardinal angular tolerance, from 0 to less than 45 degrees.")]
    public double SnapAngleDeg { get; set; } = 8;
    [Category("Angular")][DisplayName("Max zone")]
    [Description("Angular only: input radius that reaches full output (above Inner deadzone, up to 1). Lower values reach full output sooner. Deadzone and snapping thresholds remain in input space.")]
    public double AngularMaxZone { get; set; } = 1;
    [Category("Angular")][DisplayName("Square output")]
    [Description("Angular only: expand output into a square. Disable for circular output while keeping angular snapping. Independent of Radial and Axial Square Stick.")]
    public bool AngularSquareOutput { get; set; } = true;
    [Category("Radial")][DisplayName("Radial anti-deadzone")]
    [Description("Radial only: minimum active output radius just outside the inner deadzone (0–Radial max output). A nonzero value introduces an onset step. Applied before optional Square Stick.")]
    public double RadialAntiDeadzone { get; set; }
    [Category("Radial")][DisplayName("Radial max zone")]
    [Description("Radial only: input radius that reaches Radial max output, above Inner deadzone and up to 1. Larger input radii keep the same output magnitude and input direction.")]
    public double RadialMaxZone { get; set; } = 1;
    [Category("Radial")][DisplayName("Radial max output")]
    [Description("Radial only: maximum output radius before optional Square Stick (Radial anti-deadzone–1). Response rises linearly from the anti-deadzone to this value. Squaring can increase the final radius.")]
    public double RadialMaxOutput { get; set; } = 1;
    [Category("Axial")][DisplayName("X snap width (north/south)")]
    [Description("Axial only: suppresses X near north/south outside the center blend. Half-width of the vertical strip as a fraction of full axis travel (0–1), below X max zone.")]
    public double XSnapWidth { get; set; } = 0.10;
    [Category("Axial")][DisplayName("Y snap width (east/west)")]
    [Description("Axial only: suppresses Y near east/west outside the center blend. Half-width of the horizontal strip as a fraction of full axis travel (0–1), below Y max zone.")]
    public double YSnapWidth { get; set; } = 0.10;
    [Category("Axial")][DisplayName("Center blend width")]
    [Description("Axial only: small transition outside the overlap, as a fraction of full axis travel (0.000001–1). Larger values restore more center response. Must leave space before the max zones.")]
    public double CenterBlendWidth { get; set; } = 0.05;
    [Category("Axial")][DisplayName("X anti-deadzone")]
    [Description("Axial only: X output floor (0–1) applied to active output. Within the center blend its onset is softened. Applied after the max-output cap, as in DS4Windows.")]
    public double XAntiDeadzone { get; set; }
    [Category("Axial")][DisplayName("X max zone")]
    [Description("Axial only: X input travel that reaches full scaled output (above X snap width, up to 1). Must exceed the center blend end.")]
    public double XMaxZone { get; set; } = 1;
    [Category("Axial")][DisplayName("X max output")]
    [Description("Axial only: X output cap before anti-deadzone and Square Stick (0–1). Those later stages can raise the final component above this value.")]
    public double XMaxOutput { get; set; } = 1;
    [Category("Axial")][DisplayName("Y anti-deadzone")]
    [Description("Axial only: Y output floor (0–1) applied to active output. Within the center blend its onset is softened. Applied after the max-output cap, as in DS4Windows.")]
    public double YAntiDeadzone { get; set; }
    [Category("Axial")][DisplayName("Y max zone")]
    [Description("Axial only: Y input travel that reaches full scaled output (above Y snap width, up to 1). Must exceed the center blend end.")]
    public double YMaxZone { get; set; } = 1;
    [Category("Axial")][DisplayName("Y max output")]
    [Description("Axial only: Y output cap before anti-deadzone and Square Stick (0–1). Those later stages can raise the final component above this value.")]
    public double YMaxOutput { get; set; } = 1;
    [Category("Radial / axial square stick")][DisplayName("Square Stick")]
    [Description("Radial and Axial: enables circle-to-square expansion after the mode's output response. Angular has its own independent Square output setting.")]
    public bool SquareStick { get; set; } = true;
    [Category("Radial / axial square stick")][DisplayName("Square roundness")]
    [Description("Radial and Axial: exponent from 0 to 1000 controlling Square Stick strength by radius. 0 applies full squaring throughout travel; larger values preserve a rounder center.")]
    public double SquareRoundness { get; set; } = 0;
    [Category("Stick correction")][DisplayName("Circularity: perfect circle")]
    [Description("Off = Native: your controller's own outline, exactly as it reports it. On = Perfect circle: centers the stick and makes it perfectly round from your calibration, then turns it by Angle (0 = roundness only). When off, the stick goes straight to the profile untouched. Calibrate the left stick before using it.")]
    public bool RotationCorrection { get => StickRotationEnabled ?? StickRotationDeg != 0; set => StickRotationEnabled = value; }
    /// <summary>Stored switch. Missing in older settings files: then rotation counts as on only if an angle was already set.</summary>
    [Browsable(false)]
    public bool? StickRotationEnabled { get; set; }
    [Category("Stick correction")][DisplayName("Rotation (degrees)")]
    [Description("Rotates the left stick before every mapping mode, from -45 to 45 degrees. Positive turns clockwise: use it when your intended 'up' registers slightly to the left. For an even shape at every angle, run Troubleshooting → Calibrate left stick first.")]
    public double StickRotationDeg { get; set; }
    [Category("Stick correction")][DisplayName("Center X")][ReadOnly(true)]
    [Description("Rest position offset measured by Calibrate left stick. Subtracted before rotation.")]
    public double StickCenterX { get; set; }
    [Category("Stick correction")][DisplayName("Center Y")][ReadOnly(true)]
    [Description("Rest position offset measured by Calibrate left stick. Subtracted before rotation.")]
    public double StickCenterY { get; set; }
    [Category("Stick correction")][DisplayName("Shape calibrated")]
    [Description("Whether a full-tilt outline is stored. When it is, every direction is rescaled so full tilt reads exactly 1 before rotating. Recalibrate under Troubleshooting.")]
    public bool ShapeCalibrated => !string.IsNullOrWhiteSpace(StickOuterProfile);
    /// <summary>Comma-separated full-tilt radii in evenly spaced directions (bin 0 = +X). Empty disables shape correction.</summary>
    [Browsable(false)]
    public string StickOuterProfile { get; set; } = "";
    public const int ProfileBins = 72;
    public double[]? ParseOuterProfile()
    {
        if (string.IsNullOrWhiteSpace(StickOuterProfile)) return null;
        var values = StickOuterProfile.Split(',', StringSplitOptions.TrimEntries)
            .Select(v => double.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double d) ? d : double.NaN).ToArray();
        if (values.Length < 8 || values.Any(v => !double.IsFinite(v) || v < 0.2 || v > 2))
            throw new ArgumentException("Stored stick shape calibration is invalid. Recalibrate the left stick.");
        // Gentle smoothing ([1,2,1]/4 around the circle) removes the small bumps left by
        // circling by hand, so the rounded stick doesn't wobble when it is rotated.
        int n = values.Length;
        return Enumerable.Range(0, n).Select(i => (values[(i + n - 1) % n] + 2 * values[i] + values[(i + 1) % n]) / 4).ToArray();
    }
    /// <summary>Live stick picture: show the gray "your thumb" dot.</summary>
    [Browsable(false)] public bool ShowThumbDot { get; set; } = true;
    /// <summary>Live stick picture: show the blue "game sees" dot and its trail.</summary>
    [Browsable(false)] public bool ShowGameDot { get; set; } = true;
    /// <summary>Live stick picture: show the deadzone and snap zones.</summary>
    [Browsable(false)] public bool ShowZones { get; set; } = true;
    /// <summary>Live stick picture: draw the zones lined up with your thumb (turned by the rotation) instead of with what the game sees.</summary>
    [Browsable(false)] public bool ZonesFollowThumb { get; set; } = true;
    /// <summary>Simple page: X and Y snap width move together.</summary>
    [Browsable(false)] public bool LinkSnapWidths { get; set; } = true;
    [Category("Radial / axial square stick")][DisplayName("Square strength")]
    [Description("How far Square output stretches toward the corners, from 0 to 1. 1 = full square (full tilt reaches the corners, the original behavior). Lower values give a square with rounded corners (a squircle): straight directions are unchanged, diagonals reach partway into the corners (0.5 ≈ 84%). 0 = plain circle. Used by every mode.")]
    public double SquareStrength { get; set; } = 1;
    [Category("Profile")][DisplayName("Sensitivity")]
    [Description("Scales the whole stick up by the same amount in every direction, then caps each axis at full. A square without stretching: 1 = off; 1.41 = full tilt reaches the corners, but straight directions are full at about 71% of the push. Works with or without Square output.")]
    public double Sensitivity { get; set; } = 1;
    [Category("Profile")][DisplayName("Diagonal snap (degrees)")]
    [Description("Directions this close to a perfect 45° diagonal become exactly 45°, so clean diagonals are easier to hit. 0 = off. Other directions are spread out smoothly so nothing jumps, and straight up/down/left/right are unchanged. Works in every mode, after everything else. Around 3–8 is a good start.")]
    public double DiagonalSnapDeg { get; set; }
    /// <summary>Shape of the output edge for the current mode: 0 = circle, up to 1 = full square.</summary>
    [System.Text.Json.Serialization.JsonIgnore][Browsable(false)]
    public double SquareOutputStrength => (MappingMode == StickMappingMode.Angular ? AngularSquareOutput : SquareStick) ? SquareStrength : 0;

    [Category("Triggers")][DisplayName("Left trigger: start deadzone")]
    [Description("Light pulls of the left trigger below this (0 to 1) are ignored. Stops a sensitive or worn trigger from creeping. 0 = off.")]
    public double LeftTriggerDeadzone { get; set; }
    [Category("Triggers")][DisplayName("Left trigger: full press at")]
    [Description("Pulling the left trigger this far (0 to 1) already counts as fully pressed, so you don't have to press all the way down. 1 = off.")]
    public double LeftTriggerMaxZone { get; set; } = 1;
    [Category("Triggers")][DisplayName("Right trigger: start deadzone")]
    [Description("Light pulls of the right trigger below this (0 to 1) are ignored. Stops a sensitive or worn trigger from creeping. 0 = off.")]
    public double RightTriggerDeadzone { get; set; }
    [Category("Triggers")][DisplayName("Right trigger: full press at")]
    [Description("Pulling the right trigger this far (0 to 1) already counts as fully pressed, so you don't have to press all the way down. 1 = off.")]
    public double RightTriggerMaxZone { get; set; } = 1;

    [Category("Turbo")][DisplayName("Turbo buttons")]
    [Editor(typeof(TurboButtonsEditor), typeof(System.Drawing.Design.UITypeEditor))]
    [Description("While you hold one of these, it is tapped over and over at the turbo speed. Click the arrow and tick the buttons. Counts as a macro: fine in casual play, but some tournaments ban it. Don't also turn on your controller's own turbo for the same button.")]
    public TurboButtons TurboButtons { get; set; }
    [Category("Turbo")][DisplayName("Turbo speed (ms per tap)")]
    [Description("Time for one tap (press and release), from 30 to 500 ms. 80 ms ≈ 12 taps a second, 100 ms = 10. Rocket League reads input about 120 times a second, so faster than 30 ms could get missed.")]
    public int TurboTapMs { get; set; } = 80;

    [Category("Controller")][DisplayName("Controller number")]
    [Description("Which physical controller to use when several are connected: 0 is the first, 1 the second, and so on.")]
    public int ControllerIndex { get; set; }
    [Category("Controller")][DisplayName("Left stick: left/right axis")]
    [Description("Which of the controller's axes moves when you push the left stick left or right. Set automatically by Remap buttons; see Troubleshooting → View controller inputs.")]
    public int StickXAxis { get; set; } = 0;
    [Category("Controller")][DisplayName("Left stick: up/down axis")]
    [Description("Which of the controller's axes moves when you push the left stick up or down.")]
    public int StickYAxis { get; set; } = 1;
    [Category("Controller")][DisplayName("Right stick: left/right axis")]
    [Description("Which of the controller's axes moves when you push the right stick left or right.")]
    public int RightStickXAxis { get; set; } = 3;
    [Category("Controller")][DisplayName("Right stick: up/down axis")]
    [Description("Which of the controller's axes moves when you push the right stick up or down.")]
    public int RightStickYAxis { get; set; } = 4;
    [Category("Controller")][DisplayName("Left trigger axis")]
    [Description("Which of the controller's axes moves when you pull the left trigger.")]
    public int LeftTriggerAxis { get; set; } = 2;
    [Category("Controller")][DisplayName("Right trigger axis")]
    [Description("Which of the controller's axes moves when you pull the right trigger.")]
    public int RightTriggerAxis { get; set; } = 5;
    [Category("Controller")][ReadOnly(true)][DisplayName("Device ID")][Description("Windows' ID for your chosen controller. Set with Change next to the controller name. This controller stays hidden until you explicitly choose Restore controller visibility under Troubleshooting.")] public string DevicePath { get; set; } = "";
    [Category("Performance")][DisplayName("Updates per second")]
    [Description("How many times per second the controller is read and sent to the game (50–1000). 1000 gives the lowest delay. Lower values use less CPU.")]
    public int PollRateHz { get; set; } = 1000;
    [Category("App")][DisplayName("Low CPU mode")]
    [Description("Sleeps between updates instead of waiting actively. Uses far less CPU (about a third of one core instead of a full core at 1000 Hz), but in testing about one update every couple of seconds arrived 1–9 ms late. Leave off for the most consistent input; turn on for laptops on battery or CPU-limited games.")]
    public bool LowCpuMode { get; set; }
    [Category("App")][DisplayName("Start remapping when the app opens")]
    [Description("Starts remapping automatically as soon as RL Remapper opens.")]
    public bool AutoStartRemapping { get; set; }
    [Category("App")][DisplayName("Start with Windows")]
    [Description("Opens RL Remapper automatically when you sign in to Windows.")]
    public bool StartWithWindows { get; set; }
    [Category("App")][DisplayName("Minimize to tray")]
    [Description("Minimizing hides the window to the small icons by the clock instead of the taskbar. Double-click the icon to bring it back.")]
    public bool MinimizeToTray { get; set; }
    [Browsable(false)]
    public string ButtonMappings { get; set; } = "0=a\n1=b\n2=x\n3=y\n4=lb\n5=rb\n6=back\n7=start\n8=l3\n9=r3";

    public static string PathOnDisk => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RlRemapper", "settings.json");
    // Keep property initializers compatible with older saved profiles that omit fields.
    // Apply the new preset only when starting without a saved profile.
    public static Settings CreateDefault() => new()
    {
        MappingMode = StickMappingMode.Axial,
        InnerDeadzone = 0.05,
        XSnapWidth = 0.15,
        YSnapWidth = 0.15,
        CenterBlendWidth = 0.05,
        XAntiDeadzone = 0,
        YAntiDeadzone = 0,
        XMaxZone = 0.95,
        YMaxZone = 0.95,
        XMaxOutput = 1,
        YMaxOutput = 1,
        SquareStick = true,
        SquareRoundness = 0,
        SquareStrength = 1,
        SnapAngleDeg = 14,
        AngularMaxZone = 0.9,
        AngularSquareOutput = true,
        TurboTapMs = 90,
        ShowThumbDot = false,
    };
    public static Settings Load() => File.Exists(PathOnDisk) ? JsonSerializer.Deserialize<Settings>(File.ReadAllText(PathOnDisk)) ?? CreateDefault() : CreateDefault();
    public void Save()
    {
        Validate();
        Directory.CreateDirectory(Path.GetDirectoryName(PathOnDisk)!);
        var temp = PathOnDisk + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temp, PathOnDisk, true);
    }
    public void Validate()
    {
        if (!Enum.IsDefined(typeof(StickMappingMode), MappingMode))
            throw new ArgumentException("Choose a valid stick mapping mode.");
        if (!UnitRange(InnerDeadzone) || !UnitRange(OuterRingThreshold) || !double.IsFinite(SnapAngleDeg) || SnapAngleDeg is < 0 or >= 45 || PollRateHz is < 50 or > 1000 || ControllerIndex < 0)
            throw new ArgumentException("Deadzone/threshold must be 0–1, angle 0–<45 degrees, poll rate 50–1000 Hz, controller index >= 0.");
        if (MappingMode == StickMappingMode.Angular && (!UnitRange(AngularMaxZone) || AngularMaxZone <= InnerDeadzone))
            throw new ArgumentException("Angular max zone must be above Inner deadzone and at most 1.");
        if (MappingMode == StickMappingMode.Radial)
        {
            if (!UnitRange(RadialMaxZone) || InnerDeadzone >= RadialMaxZone)
                throw new ArgumentException("Radial max zone must be a finite value above Inner deadzone and at most 1.");
            if (!UnitRange(RadialAntiDeadzone) || !UnitRange(RadialMaxOutput) || RadialAntiDeadzone > RadialMaxOutput)
                throw new ArgumentException("Radial anti-deadzone and max output must be finite values from 0 to 1, with anti-deadzone no greater than max output.");
        }
        if (MappingMode == StickMappingMode.Axial)
        {
            if (InnerDeadzone >= 1)
                throw new ArgumentException("Axial requires an inner deadzone below 1.");
            if (!UnitRange(XSnapWidth) || !UnitRange(YSnapWidth) || !UnitRange(XMaxZone) || !UnitRange(YMaxZone) || XSnapWidth >= XMaxZone || YSnapWidth >= YMaxZone)
                throw new ArgumentException("Axial snap widths and max zones must be finite values from 0 to 1, with each snap width below its matching max zone.");
            if (!UnitRange(XAntiDeadzone) || !UnitRange(YAntiDeadzone) || !UnitRange(XMaxOutput) || !UnitRange(YMaxOutput))
                throw new ArgumentException("Anti-deadzones and max outputs must be finite values from 0 to 1.");
            if (!UnitRange(CenterBlendWidth) || CenterBlendWidth < 0.000001)
                throw new ArgumentException("Center blend width must be a finite value from 0.000001 to 1.");
            if (XSnapWidth + CenterBlendWidth >= XMaxZone || YSnapWidth + CenterBlendWidth >= YMaxZone || InnerDeadzone + CenterBlendWidth >= Math.Min(XMaxZone, YMaxZone))
                throw new ArgumentException("There is no room for the center blend: each snap width plus the blend width must be below its matching max zone, and inner deadzone plus blend width must be below both max zones. Reduce the deadzone, snap widths or blend width, or increase the max zones.");
        }
        if (MappingMode != StickMappingMode.Angular && (!double.IsFinite(SquareRoundness) || SquareRoundness is < 0 or > 1000))
            throw new ArgumentException("Square roundness must be a finite value from 0 to 1000.");
        if (!UnitRange(LeftTriggerDeadzone) || !UnitRange(LeftTriggerMaxZone) || LeftTriggerDeadzone >= LeftTriggerMaxZone
            || !UnitRange(RightTriggerDeadzone) || !UnitRange(RightTriggerMaxZone) || RightTriggerDeadzone >= RightTriggerMaxZone)
            throw new ArgumentException("Each trigger's start deadzone must be lower than its full-press point, both from 0 to 1.");
        if (TurboTapMs is < 30 or > 500)
            throw new ArgumentException("Turbo speed must be from 30 to 500 ms per tap.");
        if (((int)TurboButtons & ~0x3FFFF) != 0)
            throw new ArgumentException("Unknown turbo button.");
        if (!double.IsFinite(DiagonalSnapDeg) || DiagonalSnapDeg is < 0 or > 20)
            throw new ArgumentException("Diagonal snap must be from 0 to 20 degrees.");
        if (!double.IsFinite(Sensitivity) || Sensitivity is < 1 or > 1.5)
            throw new ArgumentException("Sensitivity must be from 1 to 1.5.");
        if (!UnitRange(SquareStrength))
            throw new ArgumentException("Square strength must be a finite value from 0 to 1.");
        if (!double.IsFinite(StickRotationDeg) || StickRotationDeg is < -45 or > 45)
            throw new ArgumentException("Stick rotation must be a finite value from -45 to 45 degrees.");
        if (!double.IsFinite(StickCenterX) || !double.IsFinite(StickCenterY) || Math.Abs(StickCenterX) > 0.5 || Math.Abs(StickCenterY) > 0.5)
            throw new ArgumentException("Stick center offsets must be within ±0.5. Recalibrate the left stick.");
        _ = ParseOuterProfile();
        foreach (int axis in new[] { StickXAxis, StickYAxis, RightStickXAxis, RightStickYAxis, LeftTriggerAxis, RightTriggerAxis })
            if (axis < 0 || axis > 255) throw new ArgumentException("Axis indices must be 0–255.");
        _ = ParseButtons();
    }
    static bool UnitRange(double value) => double.IsFinite(value) && value >= 0 && value <= 1;
    public (int Index, ushort Mask)[] ParseButtons()
    {
        var map = new Dictionary<string, ushort>(StringComparer.OrdinalIgnoreCase) {
            ["a"]=0x1000,["b"]=0x2000,["x"]=0x4000,["y"]=0x8000,["lb"]=0x0100,["rb"]=0x0200,
            ["back"]=0x0020,["start"]=0x0010,["l3"]=0x0040,["r3"]=0x0080,["guide"]=0x0400,
            ["dpad_up"]=1,["dpad_down"]=2,["dpad_left"]=4,["dpad_right"]=8,["none"]=0
        };
        var result = new Dictionary<int, ushort>();
        foreach (var line in ButtonMappings.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Split('=', 2, StringSplitOptions.TrimEntries);
            if (parts.Length != 2 || !int.TryParse(parts[0], out int index) || index < 0 || index > 255 || !map.TryGetValue(parts[1], out ushort mask) || !result.TryAdd(index, mask))
                throw new ArgumentException($"Invalid or duplicate button mapping: {line}");
        }
        return result.Select(pair => (pair.Key, pair.Value)).ToArray();
    }
    public Settings Snapshot() => JsonSerializer.Deserialize<Settings>(JsonSerializer.Serialize(this))!;
}

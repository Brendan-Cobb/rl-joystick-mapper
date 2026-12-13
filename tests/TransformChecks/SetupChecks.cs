using RlRemapper;

internal static class SetupChecks
{
    static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
    public static void Run()
    {
        Setups.Folder = Path.Combine(Path.GetTempPath(), "rlm-setup-checks-" + Guid.NewGuid().ToString("N"));
        try
        {
            var mine = Settings.CreateDefault();
            mine.MappingMode = StickMappingMode.Angular; mine.SnapAngleDeg = 12.5; mine.InnerDeadzone = .07;
            mine.StickRotationDeg = 7; mine.RotationCorrection = true;
            mine.DevicePath = "HID\\MINE"; mine.ButtonMappings = "0=a"; mine.StickCenterX = .01; mine.StickOuterProfile = string.Join(",", Enumerable.Repeat("0.98", 72));
            mine.AutoStartRemapping = true; mine.ShowThumbDot = !mine.ShowThumbDot;
            Setups.Save("Ranked", mine);
            Check(Setups.Names().SequenceEqual(new[] { "Ranked" }), "Saved setup must be listed");

            var other = Settings.CreateDefault();
            other.DevicePath = "HID\\OTHER"; other.ButtonMappings = "0=b"; other.StickCenterX = -.02;
            var loaded = Setups.Load("Ranked", other);
            Check(loaded.MappingMode == StickMappingMode.Angular && loaded.SnapAngleDeg == 12.5 && loaded.InnerDeadzone == .07, "Tuning must load");
            Check(loaded.RotationCorrection && loaded.StickRotationDeg == 7, "Rotation must load");
            Check(loaded.DevicePath == "HID\\OTHER" && loaded.ButtonMappings == "0=b" && loaded.StickCenterX == -.02 && !loaded.ShapeCalibrated,
                "Loading a setup must keep the controller, mapping and calibration");
            Check(!loaded.AutoStartRemapping && loaded.ShowThumbDot == other.ShowThumbDot, "Loading a setup must keep app options and picture preferences");
            Check(other.MappingMode == StickMappingMode.Axial, "Loading must not change the original until applied");

            foreach (string bad in new[] { "", "  ", "a/b", "x:y", new string('n', 41) })
            {
                bool rejected = false; try { Setups.Save(bad, mine); } catch (ArgumentException) { rejected = true; }
                Check(rejected, $"Setup name '{bad}' must be rejected");
            }
            Setups.Delete("Ranked");
            Check(Setups.Names().Count == 0, "Deleted setup must disappear");

            var reset = mine.Snapshot();
            Setups.ApplyTuning(reset, Settings.CreateDefault());
            reset.Validate();
            Check(reset.MappingMode == StickMappingMode.Axial && !reset.RotationCorrection && reset.DevicePath == "HID\\MINE" && reset.ShapeCalibrated,
                "Reset must restore tuning defaults and keep controller and calibration");
            Console.WriteLine("Saved setup and reset checks passed.");
        }
        finally { if (Directory.Exists(Setups.Folder)) Directory.Delete(Setups.Folder, true); }
    }
}

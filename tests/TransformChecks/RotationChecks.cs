using RlRemapper;

internal static class RotationChecks
{
    static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
    static void Near(double actual, double expected, double tolerance, string what) =>
        Check(Math.Abs(actual - expected) <= tolerance, $"{what}: expected {expected}, got {actual}");
    // Compass angle in degrees: 0 = up, positive = clockwise (SDL Y points down).
    static double Compass(double x, double y) => Math.Atan2(x, -y) * 180 / Math.PI;

    public static void Run()
    {
        // Defaults are an exact no-op, so existing profiles are unchanged.
        var plain = new Settings();
        for (int i = -10; i <= 10; i++) for (int j = -10; j <= 10; j++) {
            var (x, y) = Transform.CorrectStick(i / 10.0, j / 10.0, plain, null);
            Check(x == i / 10.0 && y == j / 10.0, "Default correction must not change input");
        }

        // Positive rotation is clockwise: up turns toward the right.
        var turned = new Settings { StickRotationDeg = 90 };
        var r = Transform.CorrectStick(0, -1, turned, null);
        Near(r.X, 1, 1e-12, "90° up→right X"); Near(r.Y, 0, 1e-12, "90° up→right Y");
        turned.StickRotationDeg = 6;
        r = Transform.CorrectStick(0, -1, turned, null);
        Near(Compass(r.X, r.Y), 6, 1e-9, "6° clockwise"); Near(Math.Sqrt(r.X * r.X + r.Y * r.Y), 1, 1e-12, "rotation keeps radius");

        // Simulated real stick: squarish outline (superellipse), off-center rest position.
        const double cx = 0.03, cy = -0.02;
        (double X, double Y) Edge(double angle, double scale = 1)
        {
            double c = Math.Cos(angle), s = Math.Sin(angle), n = 3.2;
            double rad = Math.Pow(Math.Pow(Math.Abs(c), n) + Math.Pow(Math.Abs(s), n), -1 / n);
            return (cx + c * rad * scale, cy + s * rad * scale);
        }
        var cal = new StickCalibration(Settings.ProfileBins);
        for (int i = 0; i < 100; i++) cal.AddCenterSample(cx, cy);
        Check(!cal.Complete, "Outline must not be complete before recording");
        for (int i = 0; i < 2000; i++) { var e = Edge(i * 2 * Math.PI / 2000); cal.AddOutlineSample(e.X, e.Y); }
        Check(cal.Complete && cal.Covered == Settings.ProfileBins, "Full circle must cover every direction");
        var cfg = new Settings { StickCenterX = cal.CenterX, StickCenterY = cal.CenterY, StickOuterProfile = cal.ProfileString(), StickRotationDeg = 7 };
        cfg.Validate();
        var profile = cfg.ParseOuterProfile()!;

        // At full tilt every direction now reads exactly 1, even with rotation, and every
        // direction is shifted by exactly the rotation: no uneven corners.
        double minR = double.MaxValue, maxR = 0, worstAngle = 0;
        for (int i = 0; i < 3600; i++)
        {
            double angle = i * 2 * Math.PI / 3600;
            var e = Edge(angle);
            var o = Transform.CorrectStick(e.X, e.Y, cfg, profile);
            double radius = Math.Sqrt(o.X * o.X + o.Y * o.Y);
            minR = Math.Min(minR, radius); maxR = Math.Max(maxR, radius);
            double expected = Compass(e.X - cx, e.Y - cy) + 7;
            double diff = (Compass(o.X, o.Y) - expected + 540) % 360 - 180;
            worstAngle = Math.Max(worstAngle, Math.Abs(diff));
            // Half tilt stays proportional (no warping inside the circle).
            var h = Edge(angle, 0.5);
            var ho = Transform.CorrectStick(h.X, h.Y, cfg, profile);
            double half = Math.Sqrt(ho.X * ho.X + ho.Y * ho.Y);
            Check(half > 0.45 && half < 0.56, $"Half tilt should stay near half, got {half}");
        }
        Near(minR, 1, 0.005, "full-tilt minimum radius"); Near(maxR, 1, 1e-12, "full-tilt maximum radius");
        Check(worstAngle < 1e-9, $"Direction must shift by exactly the rotation; worst error {worstAngle}°");
        // Resting at the measured center gives exactly zero.
        var rest = Transform.CorrectStick(cx, cy, cfg, profile);
        Near(rest.X, 0, 1e-12, "rest X"); Near(rest.Y, 0, 1e-12, "rest Y");

        // Short gaps are interpolated; long gaps are not accepted.
        var gappy = new StickCalibration(Settings.ProfileBins);
        for (int b = 0; b < Settings.ProfileBins; b++) if (b % 3 != 0) { double a = b * 2 * Math.PI / Settings.ProfileBins; gappy.AddOutlineSample(Math.Cos(a), Math.Sin(a)); }
        Check(gappy.Complete, "Single-direction gaps must be filled");
        var partial = new StickCalibration(Settings.ProfileBins);
        for (int b = 0; b < Settings.ProfileBins / 2; b++) { double a = b * 2 * Math.PI / Settings.ProfileBins; partial.AddOutlineSample(Math.Cos(a), Math.Sin(a)); }
        Check(!partial.Complete, "Half an outline must not be accepted");

        // Validation and persistence.
        foreach (double bad in new[] { 46, -46, double.NaN, double.PositiveInfinity })
        {
            var s = new Settings { StickRotationDeg = bad };
            bool rejected = false; try { s.Validate(); } catch (ArgumentException) { rejected = true; }
            Check(rejected, $"Rotation {bad} must be rejected");
        }
        var copy = cfg.Snapshot();
        Check(copy.StickRotationDeg == 7 && copy.StickOuterProfile == cfg.StickOuterProfile && copy.ShapeCalibrated, "Correction settings must round-trip");
        var old = System.Text.Json.JsonSerializer.Deserialize<Settings>("{}")!;
        Check(old.StickRotationDeg == 0 && !old.ShapeCalibrated, "Old profiles must load with no correction");
        // The switch: off means the stick is untouched even with an angle and calibration stored.
        var off = cfg.Snapshot(); off.RotationCorrection = false;
        var e1 = Edge(1.0); var untouched = Transform.CorrectStick(e1.X, e1.Y, off, profile);
        Check(untouched.X == e1.X && untouched.Y == e1.Y, "Rotation correction off must leave input untouched");
        Check(!off.Snapshot().RotationCorrection, "Switch off must survive saving");
        var legacyOn = System.Text.Json.JsonSerializer.Deserialize<Settings>("{\"StickRotationDeg\":7}")!;
        Check(legacyOn.RotationCorrection, "Settings saved before the switch existed keep an existing angle switched on");
        var fresh = Settings.CreateDefault();
        Check(!fresh.RotationCorrection, "Rotation correction must be off by default");
        Console.WriteLine($"Stick rotation and shape correction checks passed (full-tilt radius {minR:0.0000}–{maxR:0.0000}).");
    }
}

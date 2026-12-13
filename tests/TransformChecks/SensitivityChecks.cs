using RlRemapper;

internal static class SensitivityChecks
{
    static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
    public static void Run()
    {
        Check(new Settings().Sensitivity == 1, "Sensitivity must be off by default");
        Check(Transform.Sensitivity(.3, -.4, 1) == (.3, -.4), "Sensitivity 1 must change nothing");
        double g = Math.Sqrt(2), d = Math.Sqrt(.5);
        var (cx, cy) = Transform.Sensitivity(d, d, g);
        Check(Math.Abs(cx - 1) < 1e-9 && Math.Abs(cy - 1) < 1e-9, "141% must reach the corner on a full diagonal");
        var (hx, hy) = Transform.Sensitivity(.3, .2, g);
        Check(Math.Abs(hx / hy - 1.5) < 1e-9, "Sensitivity must keep the direction below the cap");
        Check(Transform.Sensitivity(.8, 0, g) == (1, 0), "Each axis is capped at full");
        Check(Transform.Sensitivity(-.9, .1, 1.5).X == -1, "Negative side is capped too");
        var s = new Settings(); s.Sensitivity = 1.6;
        try { s.Validate(); Check(false, "Sensitivity above 1.5 must be rejected"); } catch (ArgumentException) { }
        Console.WriteLine("Sensitivity checks passed.");
    }
}

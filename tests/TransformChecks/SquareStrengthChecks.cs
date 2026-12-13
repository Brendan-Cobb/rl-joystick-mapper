using System.Drawing;
using RlRemapper;

internal static class SquareStrengthChecks
{
    static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
    static void Near(double actual, double expected, string what) => Check(Math.Abs(actual - expected) < 1e-9, $"{what}: expected {expected}, got {actual}");
    public static void Run()
    {
        double d = Math.Sqrt(.5); // full-tilt diagonal on a round stick
        Check(new Settings().SquareStrength == 1 && Settings.CreateDefault().SquareStrength == 1, "Default must be a full square (original behaviour)");
        Check(System.Text.Json.JsonSerializer.Deserialize<Settings>("{}")!.SquareStrength == 1, "Older settings files must keep a full square");

        foreach (var mode in new[] { StickMappingMode.Radial, StickMappingMode.Axial, StickMappingMode.Angular })
        {
            var cfg = new Settings { MappingMode = mode, InnerDeadzone = 0, SquareStick = true, AngularSquareOutput = true, SquareRoundness = 0,
                XSnapWidth = 0, YSnapWidth = 0, CenterBlendWidth = .01, XMaxZone = 1, YMaxZone = 1, SnapAngleDeg = 0 };
            foreach (double strength in new[] { 1.0, .5, 0 })
            {
                cfg.SquareStrength = strength; cfg.Validate();
                var diagonal = Transform.ApplyStick(d, d, cfg);
                double expected = strength >= 1 ? 1 : Math.Pow(2, -(1 - strength) / 2); // squircle n = 2/(1-s): 1 → corner, .5 → ~0.841, 0 → circle
                Near(diagonal.X, expected, $"{mode} diagonal at strength {strength}");
                Near(diagonal.Y, expected, $"{mode} diagonal at strength {strength}");
                var up = Transform.ApplyStick(0, -1, cfg);
                Near(up.Y, -1, $"{mode} straight up at strength {strength}");
            }
            // Rounded square never overshoots the square and grows steadily from circle to square.
            cfg.SquareStrength = .6;
            for (int i = 0; i <= 90; i++)
            {
                double a = i * Math.PI / 180;
                var o = Transform.ApplyStick(Math.Cos(a), Math.Sin(a), cfg);
                double r = Math.Sqrt(o.X * o.X + o.Y * o.Y);
                Check(Math.Abs(o.X) <= 1 + 1e-12 && Math.Abs(o.Y) <= 1 + 1e-12 && r >= 1 - 1e-9, $"{mode} rounded square out of range at {i}°");
            }
        }
        foreach (double bad in new[] { -.1, 1.1, double.NaN })
        {
            bool rejected = false; try { new Settings { SquareStrength = bad }.Validate(); } catch (ArgumentException) { rejected = true; }
            Check(rejected, $"Square strength {bad} must be rejected");
        }
        // The squircle outline is convex: rounded corners, never pinched-in sides.
        foreach (double strength in Enumerable.Range(1, 9).Select(k => k / 10.0).Append(.99))
        {
            PointF Edge(double deg) { double a = deg * Math.PI / 180, r = Transform.SquircleRadius(Math.Cos(a), Math.Sin(a), strength); return new PointF((float)(Math.Cos(a) * r), (float)(Math.Sin(a) * r)); }
            for (int i = 0; i < 360; i++)
            {
                PointF a = Edge(i), b = Edge(i + 1), c = Edge(i + 2);
                double cross = (b.X - a.X) * (c.Y - b.Y) - (b.Y - a.Y) * (c.X - b.X);
                Check(cross >= -1e-6, $"Squircle at strength {strength:0.0} is not convex at {i}°");
            }
        }
        Console.WriteLine("Square strength checks passed (100% = original square, 50% diagonal ≈ 0.841, 0% = circle, outline convex).");
    }
}

using RlRemapper;

internal static class DiagonalSnapChecks
{
    static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
    static double Deg(double x, double y) => Math.Atan2(y, x) * 180 / Math.PI;
    public static void Run()
    {
        Check(new Settings().DiagonalSnapDeg == 0, "Diagonal snap must be off by default");
        for (int i = 0; i < 3600; i++)
        {
            double a = i / 10.0 * Math.PI / 180, x = .9 * Math.Cos(a), y = .9 * Math.Sin(a);
            var off = Transform.SnapDiagonals(x, y, 0);
            Check(off == (x, y), "Off must change nothing");
            var o = Transform.SnapDiagonals(x, y, 6);
            double from = Math.Abs(((Deg(x, y) % 90) + 90) % 90 - 45), to = Math.Abs(((Deg(o.X, o.Y) % 90) + 90) % 90 - 45);
            if (from <= 6 - 1e-9) Check(to < 1e-9 && Math.Abs(Math.Abs(o.X) - Math.Abs(o.Y)) < 1e-12, $"{i / 10.0}° should snap to the diagonal");
            Check(Math.Sign(o.X) == Math.Sign(x) || Math.Abs(x) < 1e-12, "Must stay in the same quadrant");
            Check(Math.Abs(Math.Sqrt(o.X * o.X + o.Y * o.Y) - .9) < 1e-9, "Push distance must be kept");
        }
        // Straight directions are untouched, and nearby directions move smoothly (no jumps).
        Check(Transform.SnapDiagonals(.7, 0, 8) == (.7, 0) && Transform.SnapDiagonals(0, -1, 8) == (0, -1), "Straight directions must not move");
        double last = 0;
        for (int i = 0; i <= 4500; i++)
        {
            double a = i / 100.0 * Math.PI / 180;
            var o = Transform.SnapDiagonals(Math.Cos(a), Math.Sin(a), 8);
            double d = Deg(o.X, o.Y);
            Check(d >= last - 1e-9 && d - last < 1, $"Direction must turn smoothly at {i / 100.0}°"); last = d;
        }
        // Square output: corners stay within ±1.
        var corner = Transform.SnapDiagonals(1, .9, 8);
        Check(corner.X <= 1 && corner.Y <= 1 && corner.X == corner.Y, "Square corner must clamp to the exact diagonal");
        // Square output: full tilt near a diagonal lands exactly in the corner (same as snapping before square).
        foreach (double strength in new[] { 1.0, .5 })
            for (double deg = 39.5; deg <= 45; deg += .5)
            {
                double a = deg * Math.PI / 180;
                var round = (Math.Cos(a), Math.Sin(a));
                var before = Transform.SnapDiagonals(round.Item1, round.Item2, 6);
                var expected = Transform.Square(before.X, before.Y, 0, strength);
                var squared = Transform.Square(round.Item1, round.Item2, 0, strength);
                var after = Transform.SnapDiagonals(squared.X, squared.Y, 6, strength);
                Check(Math.Abs(after.X - expected.X) < 1e-9 && Math.Abs(after.Y - expected.Y) < 1e-9, $"Snap after square must match snap before square at {deg}°, strength {strength}");
                if (strength == 1) Check(Math.Abs(after.X - 1) < 1e-9 && Math.Abs(after.Y - 1) < 1e-9, $"Full tilt at {deg}° must reach the corner");
            }
        bool rejected = false; try { new Settings { DiagonalSnapDeg = 21 }.Validate(); } catch (ArgumentException) { rejected = true; }
        Check(rejected, "Diagonal snap above 20 must be rejected");
        Console.WriteLine("Diagonal snap checks passed.");
    }
}

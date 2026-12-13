namespace RlRemapper;

public static class Transform
{
    /// <summary>Maps the left stick. Existing profiles retain their original angular pipeline.</summary>
    public static (double X, double Y) ApplyStick(double x, double y, Settings settings)
    {
        if (settings.MappingMode == StickMappingMode.Angular)
        {
            var legacy = Apply(x, y, settings.InnerDeadzone, settings.OuterRingThreshold, settings.SnapAngleDeg);
            // Preserve the original square pipeline exactly at its default settings.
            if (settings.AngularMaxZone == 1 && settings.AngularSquareOutput && settings.SquareStrength == 1)
                return Square(legacy.X, legacy.Y);
            double magnitude = Math.Sqrt(legacy.X * legacy.X + legacy.Y * legacy.Y);
            if (magnitude == 0) return (0, 0);
            double scale = Math.Min(magnitude / settings.AngularMaxZone, 1) / magnitude;
            var output = (X: legacy.X * scale, Y: legacy.Y * scale);
            if (!settings.AngularSquareOutput) return output;
            return settings.SquareStrength == 1 ? Square(output.X, output.Y) : Square(output.X, output.Y, 0, settings.SquareStrength);
        }

        // Settings are validated when published, not on every controller poll.
        if (!double.IsFinite(x) || !double.IsFinite(y)) return (0, 0);
        x = Math.Clamp(x, -1, 1);
        y = Math.Clamp(y, -1, 1);
        double radius = Math.Sqrt(x * x + y * y);
        if (radius <= settings.InnerDeadzone || radius == 0) return (0, 0);

        if (settings.MappingMode == StickMappingMode.Radial)
        {
            // Apply one response to magnitude so both components keep the same
            // scale factor. Saturating magnitude also handles square-gate input.
            double travel = Math.Clamp((radius - settings.InnerDeadzone) /
                (settings.RadialMaxZone - settings.InnerDeadzone), 0, 1);
            double magnitude = settings.RadialAntiDeadzone +
                (settings.RadialMaxOutput - settings.RadialAntiDeadzone) * travel;
            double rx = x / radius * magnitude, ry = y / radius * magnitude;
            return settings.SquareStick ? Square(rx, ry, settings.SquareRoundness, settings.SquareStrength) : (rx, ry);
        }

        double ux = Math.Abs(x) / radius, uy = Math.Abs(y) / radius;
        double band = settings.CenterBlendWidth;
        // The transition ends at the expanded overlap rectangle or the inner
        // deadzone's surrounding band, whichever this ray leaves last. Expanding
        // both widths before dividing also keeps zero-width strips continuous.
        double rectangleRadius = Math.Min(
            ux > 0 ? (settings.XSnapWidth + band) / ux : double.PositiveInfinity,
            uy > 0 ? (settings.YSnapWidth + band) / uy : double.PositiveInfinity);
        double transitionRadius = Math.Max(settings.InnerDeadzone + band, rectangleRadius);

        double ax, ay, antiWeightX = 1, antiWeightY = 1;
        if (radius >= transitionRadius)
        {
            // Outside the center transition, use the ordinary normalized axial
            // mapping exactly. No byte rounding is introduced between stages.
            ax = AxialTravel(Math.Abs(x), settings.XSnapWidth, settings.XMaxZone);
            ay = AxialTravel(Math.Abs(y), settings.YSnapWidth, settings.YMaxZone);
        }
        else
        {
            double bx = AxialTravel(transitionRadius * ux, settings.XSnapWidth, settings.XMaxZone);
            double by = AxialTravel(transitionRadius * uy, settings.YSnapWidth, settings.YMaxZone);
            double boundaryLength = Math.Sqrt(bx * bx + by * by);
            double t = (radius - settings.InnerDeadzone) / (transitionRadius - settings.InnerDeadzone);
            double blend = t * t * (3 - 2 * t);
            // Fade a disappearing component's anti floor continuously in both
            // radius and direction. A binary test for a zero boundary component
            // would introduce an angular seam inside this transition.
            double remaining = 1 - blend;
            double contributionX = bx + remaining * ux;
            double contributionY = by + remaining * uy;
            antiWeightX = contributionX > 0 ? remaining + blend * bx / contributionX : 0;
            antiWeightY = contributionY > 0 ? remaining + blend * by / contributionY : 0;

            // Recover the input direction near the inner circle, then converge
            // to the exterior axial direction. Magnitude rises linearly along
            // each ray, so recovery cannot create another central dead pocket.
            double vx = ux + (bx / boundaryLength - ux) * blend;
            double vy = uy + (by / boundaryLength - uy) * blend;
            double directionLength = Math.Sqrt(vx * vx + vy * vy);
            double magnitude = t * boundaryLength;
            ax = magnitude * vx / directionLength;
            ay = magnitude * vy / directionLength;
        }

        ax = AxisResponse(ax, settings.XAntiDeadzone * antiWeightX, settings.XMaxOutput) * Math.Sign(x);
        ay = AxisResponse(ay, settings.YAntiDeadzone * antiWeightY, settings.YMaxOutput) * Math.Sign(y);
        if (settings.SquareStick) (ax, ay) = Square(ax, ay, settings.SquareRoundness, settings.SquareStrength);
        return (Math.Clamp(ax, -1, 1), Math.Clamp(ay, -1, 1));
    }

    /// <summary>
    /// Physical stick correction, applied to raw input before any mapping mode:
    /// 1. subtract the calibrated rest center,
    /// 2. divide the radius by the calibrated full-tilt radius for that direction,
    ///    so full tilt reads exactly 1 everywhere (a perfect circle),
    /// 3. rotate by StickRotationDeg (positive = clockwise as seen on the controller).
    /// Because the shape is made circular before rotating, rotation cannot create
    /// uneven corners. When Rotation correction is off (or with no calibration and 0 degrees) this is an exact no-op.
    /// Input and output use SDL orientation (Y positive = down).
    /// </summary>
    public static (double X, double Y) CorrectStick(double x, double y, Settings settings, double[]? outerProfile)
    {
        if (!double.IsFinite(x) || !double.IsFinite(y)) return (0, 0);
        if (!settings.RotationCorrection) return (x, y);
        x -= settings.StickCenterX;
        y -= settings.StickCenterY;
        if (outerProfile is { Length: > 0 })
        {
            double radius = Math.Sqrt(x * x + y * y);
            if (radius > 0)
            {
                double full = OuterRadius(outerProfile, Math.Atan2(y, x));
                double scale = Math.Min(radius / full, 1) / radius;
                x *= scale; y *= scale;
            }
        }
        if (settings.StickRotationDeg != 0)
        {
            // With Y pointing down, a positive standard rotation turns clockwise on screen.
            double angle = settings.StickRotationDeg * Math.PI / 180;
            double cos = Math.Cos(angle), sin = Math.Sin(angle);
            (x, y) = (x * cos - y * sin, x * sin + y * cos);
        }
        return (x, y);
    }

    /// <summary>Full-tilt radius in a direction, linearly interpolated between evenly spaced bins (bin 0 = +X).</summary>
    public static double OuterRadius(double[] profile, double angle)
    {
        double position = (angle / (2 * Math.PI) + 1) % 1 * profile.Length;
        // Smooth curve through the measured directions (periodic Catmull-Rom), not straight
        // segments, so there are no small corners between them.
        int n = profile.Length, i1 = (int)Math.Floor(position) % n;
        double t = position - Math.Floor(position);
        double p0 = profile[(i1 + n - 1) % n], p1 = profile[i1], p2 = profile[(i1 + 1) % n], p3 = profile[(i1 + 2) % n];
        return p1 + 0.5 * t * (p2 - p0 + t * (2 * p0 - 5 * p1 + 4 * p2 - p3 + t * (3 * (p1 - p2) + p3 - p0)));
    }

    static double AxialTravel(double value, double strip, double maxZone) =>
        Math.Clamp((value - strip) / (maxZone - strip), 0, 1);

    static double AxisResponse(double travel, double antiDeadzone, double maxOutput)
    {
        // Match DS4's ordering: its output cap (including the 0.99 expansion)
        // precedes anti-deadzone and Square Stick, so it is not a final ceiling.
        if (maxOutput != 1) travel = Math.Min(travel, Math.Min(maxOutput / 0.99, 1));
        return travel > 0 ? antiDeadzone + (1 - antiDeadzone) * travel : 0;
    }

    /// <summary>
    /// Distance to a squircle's edge in direction (ux, uy), a unit vector. The squircle
    /// |x|^n + |y|^n = 1 is a circle at n = 2 and approaches a square as n grows; strength
    /// maps 0 → circle, 0.5 → n = 4 (a classic squircle), 1 → square.
    /// </summary>
    public static double SquircleRadius(double ux, double uy, double strength)
    {
        if (strength <= 0) return 1;
        double n = 2 / (1 - strength);
        return Math.Pow(Math.Pow(Math.Abs(ux), n) + Math.Pow(Math.Abs(uy), n), -1 / n);
    }

    /// <summary>
    /// Stretches the round stick toward a square. <paramref name="roundness"/> controls how much
    /// smaller pushes are stretched (full tilt is unaffected by it). <paramref name="strength"/>
    /// (0–1) controls the outline full tilt reaches: 1 = full square (corners reached), 0 = unchanged
    /// circle, in between = a squircle with rounded corners that reaches partway into the diagonals.
    /// </summary>
    public static (double X, double Y) Square(double x, double y, double roundness, double strength = 1)
    {
        if (x == 0 || y == 0) return (x, y);
        double radius = Math.Sqrt(x * x + y * y);
        // Full tilt reaches the outline: a square at strength 1 (the original behaviour),
        // otherwise a squircle with rounded corners (see SquircleRadius).
        double expansion = strength >= 1
            ? radius / Math.Max(Math.Abs(x), Math.Abs(y))
            : SquircleRadius(x / radius, y / radius, strength);
        double scale = 1 + (expansion - 1) * Math.Pow(radius, roundness);
        return (Math.Clamp(x * scale, -1, 1), Math.Clamp(y * scale, -1, 1));
    }

    public static (double X, double Y) Apply(double x, double y, double inner, double outer, double threshold)
    {
        double magnitude = Math.Sqrt(x * x + y * y);
        if (magnitude < inner || magnitude == 0) return (0, 0);
        if (magnitude < outer) return (x, y);
        double angle = Math.Atan2(y, x) * 180 / Math.PI;
        if (Math.Abs(angle - 90) <= threshold) return (0, magnitude);
        if (Math.Abs(angle + 90) <= threshold) return (0, -magnitude);
        if (Math.Abs(angle) <= threshold) return (magnitude, 0);
        if (Math.Abs(Math.Abs(angle) - 180) <= threshold) return (-magnitude, 0);
        double scale = 90 / (90 - 2 * threshold);
        double remapped = angle > 0
            ? angle < 90 ? (angle - threshold) * scale : 90 + (angle - 90 - threshold) * scale
            : angle > -90 ? (angle + threshold) * scale : -90 + (angle + 90 + threshold) * scale;
        double rad = remapped * Math.PI / 180;
        return (Math.Cos(rad) * magnitude, Math.Sin(rad) * magnitude);
    }
    public static (double X, double Y) Square(double x, double y)
    {
        if (x == 0 || y == 0) return (x, y);
        double scale = Math.Sqrt(x * x + y * y) / Math.Max(Math.Abs(x), Math.Abs(y));
        return (x * scale, y * scale);
    }
    public static short Stick(double value) => (short)(Math.Clamp(value, -1, 1) * 32767);
    public static byte Trigger(double value) => (byte)(Math.Clamp((value + 1) / 2, 0, 1) * 255);

    /// <summary>
    /// Diagonal snap: directions within <paramref name="snapDeg"/> of a perfect 45° diagonal become
    /// exactly 45°. Other directions are spread smoothly over the rest of each 45° slice, so there's
    /// no jump at the edge and straight up/down/left/right stay exactly where they were.
    /// The push is kept relative to the output's edge (circle, square or rounded square, given by
    /// <paramref name="squareStrength"/>, 0 = circle), which is the same as snapping before Square
    /// output: full tilt stays on the edge and lands exactly in the corner. Does nothing at 0.
    /// </summary>
    public static (double X, double Y) SnapDiagonals(double x, double y, double snapDeg, double squareStrength = 0)
    {
        if (snapDeg <= 0 || (x == 0 && y == 0)) return (x, y);
        double ax = Math.Abs(x), ay = Math.Abs(y);
        if (ax == 0 || ay == 0) return (x, y);
        double r = Math.Sqrt(x * x + y * y);
        // Angle from the nearest axis, 0–45°, inside this octant.
        bool steep = ay > ax;
        double fromAxis = Math.Atan2(steep ? ax : ay, steep ? ay : ax) * (180 / Math.PI);
        double open = 45 - snapDeg;
        double moved = fromAxis >= open ? 45 : fromAxis * 45 / open;
        if (moved == fromAxis) return (x, y);
        double rad = moved * (Math.PI / 180);
        if (squareStrength > 0) r *= EdgeRadius(moved, squareStrength) / EdgeRadius(fromAxis, squareStrength);
        double along = Math.Min(1, r * Math.Cos(rad)), across = Math.Min(1, r * Math.Sin(rad));
        double nx = steep ? across : along, ny = steep ? along : across;
        return (Math.CopySign(nx, x), Math.CopySign(ny, y));
    }

    /// <summary>Distance to the output's edge at an angle (degrees from an axis): circle, rounded square or square.</summary>
    static double EdgeRadius(double degrees, double squareStrength)
    {
        double a = degrees * (Math.PI / 180), c = Math.Cos(a), s = Math.Sin(a);
        return squareStrength >= 1 ? 1 / Math.Max(c, s) : SquircleRadius(c, s, squareStrength);
    }

    /// <summary>
    /// Sensitivity: scale both axes by the same gain (no change of direction, nothing stretched),
    /// then cap each axis at ±1. With gain √2 a full push reaches the corners, like DS4Windows' sensitivity.
    /// </summary>
    public static (double X, double Y) Sensitivity(double x, double y, double gain) =>
        gain == 1 ? (x, y) : (Math.Clamp(x * gain, -1, 1), Math.Clamp(y * gain, -1, 1));

    /// <summary>Trigger with a start deadzone and an early full-press point (both 0–1 of the pull).</summary>
    public static byte Trigger(double value, double deadzone, double maxZone)
    {
        double pull = Math.Clamp((value + 1) / 2, 0, 1);
        if (deadzone == 0 && maxZone == 1) return (byte)(pull * 255);
        if (pull <= deadzone) return 0;
        if (pull >= maxZone) return 255;
        return (byte)Math.Round((pull - deadzone) / (maxZone - deadzone) * 255);
    }
}

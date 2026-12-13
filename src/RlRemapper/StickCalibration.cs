using System.Globalization;

namespace RlRemapper;

/// <summary>
/// Measures the stick's rest center and its full-tilt outline in evenly spaced
/// directions. The outline lets Transform.CorrectStick make full tilt read exactly
/// 1 in every direction, so a later rotation keeps a perfectly even shape.
/// </summary>
public sealed class StickCalibration(int bins)
{
    /// <summary>Full output is reached this fraction of the way to the measured edge, so a normal push still saturates.</summary>
    public const double EdgeMargin = 0.98;
    /// <summary>Samples closer to the center than this are not edge samples.</summary>
    public const double MinimumEdgeRadius = 0.5;
    /// <summary>Longest run of empty directions that is filled by interpolation.</summary>
    public const int MaxGap = 2;

    readonly double[] outline = new double[bins];
    double sumX, sumY;
    int centerSamples;

    public double CenterX => centerSamples > 0 ? sumX / centerSamples : 0;
    public double CenterY => centerSamples > 0 ? sumY / centerSamples : 0;
    public bool HasCenter => centerSamples > 0;
    public int Covered => outline.Count(r => r > 0);
    /// <summary>Measured edge radius per direction (0 = not measured yet); read-only use.</summary>
    public IReadOnlyList<double> Outline => outline;

    public void ResetCenter() { sumX = sumY = 0; centerSamples = 0; ResetOutline(); }
    public void ResetOutline() => Array.Clear(outline);

    public void AddCenterSample(double x, double y)
    {
        if (!double.IsFinite(x) || !double.IsFinite(y)) return;
        sumX += x; sumY += y; centerSamples++;
    }

    public void AddOutlineSample(double x, double y)
    {
        if (!double.IsFinite(x) || !double.IsFinite(y)) return;
        x -= CenterX; y -= CenterY;
        double radius = Math.Sqrt(x * x + y * y);
        if (radius < MinimumEdgeRadius) return;
        int bin = (int)Math.Round((Math.Atan2(y, x) / (2 * Math.PI) + 1) % 1 * bins) % bins;
        if (radius > outline[bin]) outline[bin] = radius;
    }

    /// <summary>True once every direction is measured or lies in a short gap between measured ones.</summary>
    public bool Complete
    {
        get
        {
            if (Covered == 0) return false;
            int run = 0, start = Array.FindIndex(outline, r => r > 0);
            for (int i = 1; i <= bins; i++)
            {
                if (outline[(start + i) % bins] > 0) run = 0;
                else if (++run > MaxGap) return false;
            }
            return true;
        }
    }

    public double[] Profile()
    {
        if (!Complete) throw new InvalidOperationException("The outline is not complete.");
        var result = new double[bins];
        int start = Array.FindIndex(outline, r => r > 0);
        for (int i = 0; i < bins; i++)
        {
            int index = (start + i) % bins;
            if (outline[index] > 0) { result[index] = outline[index]; continue; }
            int before = i - 1, after = i + 1;
            while (outline[(start + before + bins) % bins] <= 0) before--;
            while (outline[(start + after) % bins] <= 0) after++;
            double a = outline[(start + before + bins) % bins], b = outline[(start + after) % bins];
            result[index] = a + (b - a) * (i - before) / (double)(after - before);
        }
        for (int i = 0; i < bins; i++) result[i] *= EdgeMargin;
        return result;
    }

    public string ProfileString() =>
        string.Join(",", Profile().Select(r => r.ToString("0.######", CultureInfo.InvariantCulture)));
}

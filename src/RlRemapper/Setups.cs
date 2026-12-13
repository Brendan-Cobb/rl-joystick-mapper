using System.Text.Json;

namespace RlRemapper;

/// <summary>
/// Named saved setups of the stick tuning only. Loading one never changes the
/// controller, button mapping, calibration, app options or picture preferences.
/// </summary>
public static class Setups
{
    /// <summary>Settings that belong to a setup (stick tuning).</summary>
    public static readonly string[] TuningKeys = [
        nameof(Settings.MappingMode), nameof(Settings.InnerDeadzone), nameof(Settings.DiagonalSnapDeg),
        nameof(Settings.OuterRingThreshold), nameof(Settings.SnapAngleDeg), nameof(Settings.AngularMaxZone), nameof(Settings.AngularSquareOutput),
        nameof(Settings.RadialAntiDeadzone), nameof(Settings.RadialMaxZone), nameof(Settings.RadialMaxOutput),
        nameof(Settings.XSnapWidth), nameof(Settings.YSnapWidth), nameof(Settings.CenterBlendWidth),
        nameof(Settings.XAntiDeadzone), nameof(Settings.XMaxZone), nameof(Settings.XMaxOutput),
        nameof(Settings.YAntiDeadzone), nameof(Settings.YMaxZone), nameof(Settings.YMaxOutput),
        nameof(Settings.SquareStick), nameof(Settings.SquareRoundness), nameof(Settings.SquareStrength), nameof(Settings.Sensitivity),
        nameof(Settings.StickRotationDeg), nameof(Settings.StickRotationEnabled) ];

    public static string Folder { get; set; } = Path.Combine(Path.GetDirectoryName(Settings.PathOnDisk)!, "setups");

    /// <summary>Copies only the stick tuning from <paramref name="source"/> onto <paramref name="target"/>.</summary>
    public static void ApplyTuning(Settings target, Settings source)
    {
        foreach (string key in TuningKeys)
        {
            var property = typeof(Settings).GetProperty(key)!;
            property.SetValue(target, property.GetValue(source));
        }
    }

    public static IReadOnlyList<string> Names() => Directory.Exists(Folder)
        ? Directory.GetFiles(Folder, "*.json").Select(Path.GetFileNameWithoutExtension).OfType<string>().Order(StringComparer.OrdinalIgnoreCase).ToList()
        : [];

    public static string? InvalidName(string name)
    {
        name = name.Trim();
        if (name.Length == 0) return "Type a name.";
        if (name.Length > 40) return "Use 40 characters or fewer.";
        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return "Don't use these characters: \\ / : * ? \" < > |";
        return null;
    }

    static string PathFor(string name) => Path.Combine(Folder, name.Trim() + ".json");
    public static bool Exists(string name) => File.Exists(PathFor(name));

    public static void Save(string name, Settings settings)
    {
        if (InvalidName(name) is { } problem) throw new ArgumentException(problem);
        var tuning = new Settings();
        ApplyTuning(tuning, settings);
        Directory.CreateDirectory(Folder);
        var options = new JsonSerializerOptions { WriteIndented = true };
        var all = JsonSerializer.SerializeToNode(tuning, options)!.AsObject();
        foreach (var key in all.Select(p => p.Key).ToList()) if (!TuningKeys.Contains(key)) all.Remove(key);
        File.WriteAllText(PathFor(name), all.ToJsonString(options));
    }

    /// <summary>Loads a setup's tuning onto a copy of <paramref name="current"/> and validates it.</summary>
    public static Settings Load(string name, Settings current)
    {
        var stored = JsonSerializer.Deserialize<Settings>(File.ReadAllText(PathFor(name))) ?? throw new InvalidDataException("Empty setup file.");
        var result = current.Snapshot();
        ApplyTuning(result, stored);
        result.Validate();
        return result;
    }

    public static void Delete(string name) => File.Delete(PathFor(name));
}

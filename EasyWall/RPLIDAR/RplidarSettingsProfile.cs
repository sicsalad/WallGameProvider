using System.IO;
using System.Text.Json;

namespace EasyWall.RPLIDAR;

public sealed record RplidarSettingsProfile(
    int Version,
    string Name,
    string DeviceSerial,
    int AngleDirection,
    float AngleOffsetDegrees,
    float DeviationThresholdPercent,
    bool EnableDistanceMap,
    double MaximumRangeMillimeters,
    int ScanModeIndex,
    float?[] LearnedDistances,
    RplidarCalibrationPoint[] CalibrationPoints);

public static class RplidarSettingsProfiles
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static string DirectoryPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "EasyWall", "RPLIDAR", "Profiles");

    public static string[] Names()
    {
        if (!Directory.Exists(DirectoryPath)) return [];
        return Directory.EnumerateFiles(DirectoryPath, "*.json")
            .Select(Path.GetFileNameWithoutExtension).Where(n => n is not null)
            .Select(n => n!).OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    private static string PathFor(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name != name.Trim() ||
            name is "." or ".." || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            name.Contains('/') || name.Contains('\\') || name.Length > 80)
            throw new ArgumentException("Adj meg érvényes, legfeljebb 80 karakteres profilnevet.");
        return Path.Combine(DirectoryPath, name + ".json");
    }

    public static void Save(RplidarSettingsProfile profile)
    {
        if (profile.Version != 1) throw new InvalidDataException("Unsupported profile version.");
        var path = PathFor(profile.Name);
        Directory.CreateDirectory(DirectoryPath);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(profile, Options));
        File.Move(temp, path, true);
    }

    public static RplidarSettingsProfile Load(string name)
    {
        var path = PathFor(name);
        var profile = JsonSerializer.Deserialize<RplidarSettingsProfile>(File.ReadAllText(path))
            ?? throw new InvalidDataException("Üres vagy hibás profil.");
        if (profile.Version != 1 || profile.Name != name ||
            profile.AngleDirection is not (1 or -1) ||
            !float.IsFinite(profile.AngleOffsetDegrees) || Math.Abs(profile.AngleOffsetDegrees) > 180 ||
            !float.IsFinite(profile.DeviationThresholdPercent) ||
            profile.DeviationThresholdPercent <= 0 || profile.DeviationThresholdPercent > 100 ||
            !double.IsFinite(profile.MaximumRangeMillimeters) ||
            profile.MaximumRangeMillimeters < 100 || profile.MaximumRangeMillimeters > 100000 ||
            profile.ScanModeIndex is < 0 or > 1 ||
            profile.LearnedDistances is not { Length: 360 } ||
            profile.CalibrationPoints is null ||
            profile.CalibrationPoints.Length is > 10000)
            throw new InvalidDataException("Érvénytelen vagy nem támogatott profiladat.");
        return profile;
    }
}

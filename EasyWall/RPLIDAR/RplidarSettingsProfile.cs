using System.IO;
using System.Text.Json;

namespace EasyWall.RPLIDAR;

/// <summary>
/// A külön RPLIDAR vezérlőablak névvel menthető, 1-es verziójú beállításprofilja: eszköz, szögkorrekció, százalékos küszöb, távolságtérkép, radarskála, scan mód, háttér és kézi XY-pontok. Nem a GameHost ötpontos kalibrációs mentése.
/// </summary>
/// <param name="Version">A fájlformátum verziója; jelenleg 1.</param>
/// <param name="Name">A felhasználó által megadott profilnév.</param>
/// <param name="DeviceSerial">A profilhoz tartozó fizikai LiDAR sorozatszáma.</param>
/// <param name="AngleDirection">A mért szög szorzója (+1 vagy -1).</param>
/// <param name="AngleOffsetDegrees">A szögkorrekció fokban.</param>
/// <param name="DeviationThresholdPercent">A tárolt százalékos küszöb; a jelenlegi szűrés milliméterben történik.</param>
/// <param name="EnableDistanceMap">A fordulatonkénti távolságtérkép gyűjtésének engedélyezése.</param>
/// <param name="MaximumRangeMillimeters">A radar megjelenítési skálájának maximális távolsága, nem fizikai találatszűrő.</param>
/// <param name="ScanModeIndex">0: Normal, 1: Force.</param>
/// <param name="LearnedDistances">A 360 háttér-referenciarekesz mm-ben; null jelzi a hiányzó értéket.</param>
/// <param name="CalibrationPoints">A kézi affin XY-modell referenciapontjai.</param>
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

/// <summary>
/// A vezérlőablak névvel azonosított JSON-beállításprofiljainak listázása, ellenőrzése, mentése és betöltése.
/// </summary>
public static class RplidarSettingsProfiles
{
    /// <summary>
    /// A beállításfájlokat behúzott, olvasható JSON-formátumban írja.
    /// </summary>
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    /// <summary>
    /// A névvel mentett vezérlőprofilok mappája a felhasználó helyi alkalmazásadatai alatt.
    /// </summary>
    public static string DirectoryPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "EasyWall", "RPLIDAR", "Profiles");

    /// <summary>
    /// A mappában található JSON-fájlok kiterjesztés nélküli neveit adja rendezve; hiányzó mappánál üres tömb.
    /// </summary>
    public static string[] Names()
    {
        if (!Directory.Exists(DirectoryPath)) return [];
        return Directory.EnumerateFiles(DirectoryPath, "*.json")
            .Select(Path.GetFileNameWithoutExtension).Where(n => n is not null)
            .Select(n => n!).OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    /// <summary>
    /// Érvényesíti a legfeljebb 80 karakteres profilnevet, kizárja az útvonal-elválasztókat és a hibás fájlneveket, majd előállítja az elérési utat.
    /// </summary>
    private static string PathFor(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name != name.Trim() ||
            name is "." or ".." || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            name.Contains('/') || name.Contains('\\') || name.Length > 80)
            throw new ArgumentException("Adj meg érvényes, legfeljebb 80 karakteres profilnevet.");
        return Path.Combine(DirectoryPath, name + ".json");
    }

    /// <summary>
    /// Az 1-es verziójú profilt ideiglenes fájlba menti és felülírja vele a névhez tartozó végleges JSON-t.
    /// </summary>
    public static void Save(RplidarSettingsProfile profile)
    {
        if (profile.Version != 1) throw new InvalidDataException("Unsupported profile version.");
        var path = PathFor(profile.Name);
        Directory.CreateDirectory(DirectoryPath);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(profile, Options));
        File.Move(temp, path, true);
    }

    /// <summary>
    /// Beolvassa a kiválasztott profilt és ellenőrzi a verziót, nevet, szögbeállítást, százalékot, radarskálát, scan módot és tömbméreteket. A hívó ellenőrzi az eszközazonosságot, a távolságértékeket és a pontok geometriai érvényességét.
    /// </summary>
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

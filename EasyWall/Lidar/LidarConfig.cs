using System.Text.Json;
using System.Text.Json.Serialization;

namespace EasyWall.Lidar;

/// <summary>Teljes, hordozható LiDAR profil: fizikai eszköz, indítási mód, rendezett szűrők tanult adataikkal,
/// valamint a szonár beállításai. Nem tárol futó feladatokat vagy ideiglenes találati időbélyegeket.</summary>
public sealed class LidarConfig
{
    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
    };

    public int Version { get; set; } = 1;
    public string Name { get; set; } = "";
    /// <summary>A csatlakoztatandó USB-soros port, például COM3.</summary>
    public string? PortName { get; set; }
    /// <summary>Az azonosított LiDAR adatai: különösen a sorozatszám a téves eszköz indításának elkerülésére.</summary>
    public LidarInfo? Device { get; set; }
    /// <summary>Betöltés után a motor indítása; alapértelmezésben bekapcsolva.</summary>
    public bool StartMotor { get; set; } = true;
    public bool StartScan { get; set; } = true;
    public LidarScanMode ScanMode { get; set; } = LidarScanMode.Normal;
    public bool StartDataCollection { get; set; }
    /// <summary>A lánc pontos sorrendje és az egyes példányok beállításai/tanult adatai.</summary>
    public List<LidarConfiguredFilter> Filters { get; set; } = [];
    public double Zoom { get; set; } = 1;
    public double PanX { get; set; }
    public double PanY { get; set; }
    public bool ShowRaw { get; set; } = true;
    // Régi API-mezők, amelyek helyett már példányonkénti szonárbeállítás van.
    // Régebbi JSON-fájl olvasásakor figyelmen kívül maradnak; az új profil nem menti őket.
    [JsonIgnore] public bool ShowFiltered { get; set; }
    [JsonIgnore] public bool ShowConverted { get; set; } = true;
    public bool RawExpanded { get; set; } = true;
    public bool FilteredExpanded { get; set; } = true;
    public bool FiltersExpanded { get; set; } = true;

    /// <summary>A hibás profil ne tudjon részleges hardver- vagy szűrőállapotot létrehozni.</summary>
    public void Validate()
    {
        if (Version != 1 || !Enum.IsDefined(ScanMode) || Filters is null || Filters.Any(f => f is null)
            || !double.IsFinite(Zoom) || Zoom is < 0.1 or > 20
            || !double.IsFinite(PanX) || !double.IsFinite(PanY)
            || Math.Abs(PanX) > 24000 || Math.Abs(PanY) > 24000
            || StartScan && !StartMotor || StartDataCollection && !StartScan)
            throw new ArgumentException("Érvénytelen LiDAR konfiguráció.");
        foreach (var filter in Filters) filter.Validate();
    }

    /// <summary>Önálló JSON szöveg előállítása; a caller a futó filterek Snapshot-ját adja a profilhoz.</summary>
    public string ToJson()
    {
        var copy = (LidarConfig)MemberwiseClone();
        if (Filters is null || Filters.Any(f => f is null)) throw new ArgumentException("Érvénytelen szűrőlista.");
        copy.Filters = Filters.Select(f => f.Snapshot()).ToList();
        copy.Validate();
        return JsonSerializer.Serialize(copy, JsonOptions);
    }

    /// <summary>JSON beolvasása és ellenőrzése, alkalmazás nélkül.</summary>
    public static LidarConfig FromJson(string json)
    {
        var config = JsonSerializer.Deserialize<LidarConfig>(json, JsonOptions)
            ?? throw new ArgumentException("Üres LiDAR konfiguráció.");
        config.Validate();
        return config;
    }

    public LidarConfig Snapshot() => FromJson(ToJson());
}

using System.Text.Json;
using System.Text.Json.Serialization;

namespace EasyWall.Lidar;

/// <summary>Szerializálható, állapotot tároló láncszem. A JSON típusjelző alapján a konkrét szűrő áll vissza.
/// A mérőszál feldolgozása és a beállítások pillanatképe ugyanazt a zárat használja.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(LidarQualityFilter), "quality")]
[JsonDerivedType(typeof(LidarThresholdFilter), "threshold")]
[JsonDerivedType(typeof(LidarGeometricThresholdFilter), "geometricThreshold")]
[JsonDerivedType(typeof(LidarOrientationFilter), "orientation")]
[JsonDerivedType(typeof(LidarConverterFilter), "converter")]
[JsonDerivedType(typeof(LidarCutCountFilter), "cutCount")]
[JsonDerivedType(typeof(LidarWindowFilter), "window")]
[JsonDerivedType(typeof(LidarCalibrationFilter), "calibration")]
public abstract class LidarConfiguredFilter : ILidarPointFilter
{
    /// <summary>A tanuló minták és paraméterek közös zárja; a UI mindig az Edit és Snapshot műveletet használja.</summary>
    private readonly object _gate = new();
    /// <summary>A származtatott típus gyors, allokációmentes állapotolvasásához.</summary>
    protected object FilterGate => _gate;
    [JsonIgnore] public abstract string Name { get; }

    /// <summary>A konkrét példány szonárszíne (#RRGGBB). Null esetén a kezelő szabad színt választ.
    /// Kizárólag megjelenítési beállítás, sem a mérést, sem a szűrést nem befolyásolja.</summary>
    public string? SonarColor { get; set; }
    /// <summary>Null: automatikusan csak az utolsó láncszem látszik; true/false: kézi felülbírálás.</summary>
    public bool? ShowSonarPoints { get; set; }


    public bool Accept(ref LidarPoint point)
    {
        lock (_gate) return Process(ref point);
    }

    /// <summary>A szűrő saját logikája; a hívó tartja a zárat.</summary>
    protected abstract bool Process(ref LidarPoint point);
    /// <summary>Szinkron módosítás; a UI és a mérőszál között nem maradhat félbeállított érték.</summary>
    public void Edit(Action update) { lock (_gate) update(); }
    /// <summary>Független, konzisztens másolat, tanult adatokkal együtt.</summary>
    public LidarConfiguredFilter Snapshot()
    {
        lock (_gate)
            return JsonSerializer.Deserialize<LidarConfiguredFilter>(
                JsonSerializer.Serialize<LidarConfiguredFilter>(this, LidarConfig.JsonOptions), LidarConfig.JsonOptions)!;
    }
    /// <summary>A betöltött/mentendő paraméterek ellenőrzése.</summary>
    public abstract void Validate();
    /// <summary>Rövid élő állapotjelzés az aktív szűrőlistához.</summary>
    public string Summary() { lock (_gate) return Describe(); }
    protected abstract string Describe();
}

namespace EasyWall.Lidar;

/// <summary>Nyers LiDAR-mérés és a szűrőlánc aktuális konvertált koordinátái (mm).
/// A pozitív X jobbra, a pozitív Y lefelé mutat; 270 fok felfelé van.</summary>
public readonly record struct LidarPoint(float AngleDegrees, float DistanceMillimeters, byte Quality,
    bool NewRevolution, DateTimeOffset Timestamp)
{
    // Null esetén az adott konvertált koordináta még nincs felülírva; nem kell előre trigonometriai függvényt számolni.
    private readonly double? _convertedX, _convertedY;
    /// <summary>A nyers vízszintes koordináta, csak lekérdezéskor számítva.</summary>
    public double X => DistanceMillimeters * Math.Cos(AngleDegrees * Math.PI / 180d);
    /// <summary>A nyers függőleges koordináta, csak lekérdezéskor számítva; lefelé pozitív.</summary>
    public double Y => DistanceMillimeters * Math.Sin(AngleDegrees * Math.PI / 180d);
    /// <summary>Az előző transzformáció eredménye, kezdetben a nyers X.</summary>
    public double ConvertedX { get => _convertedX ?? X; init => _convertedX = value; }
    /// <summary>Az előző transzformáció eredménye, kezdetben a nyers Y.</summary>
    public double ConvertedY { get => _convertedY ?? Y; init => _convertedY = value; }
    /// <summary>Új pontértéket ad, a mérési adatok érintetlenek maradnak.</summary>
    public LidarPoint WithConverted(double x, double y) => this with { ConvertedX = x, ConvertedY = y };
    /// <summary>Azonos nyers minta ellenőrzése a konvertált koordinátától függetlenül.</summary>
    public bool SameMeasurement(LidarPoint other) => AngleDegrees == other.AngleDegrees
        && DistanceMillimeters == other.DistanceMillimeters && Quality == other.Quality
        && NewRevolution == other.NewRevolution && Timestamp == other.Timestamp;
}

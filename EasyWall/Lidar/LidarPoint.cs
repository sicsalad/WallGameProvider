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
    /// <summary>A nyers X és Y együttes lekérése, trigonometriai függvénypár egyszeri számolásával.</summary>
    public (double X, double Y) GetRawXY()
    {
        var (sin, cos) = Math.SinCos(AngleDegrees * Math.PI / 180d);
        return (DistanceMillimeters * cos, DistanceMillimeters * sin);
    }
    /// <summary>A két koordináta együttes lekérése egyetlen SinCos számítással, ha még nyers.</summary>
    public (double X, double Y) GetConvertedXY()
    {
        if (_convertedX.HasValue && _convertedY.HasValue) return (_convertedX.Value, _convertedY.Value);
        var (sin, cos) = Math.SinCos(AngleDegrees * Math.PI / 180d);
        return (_convertedX ?? DistanceMillimeters * cos, _convertedY ?? DistanceMillimeters * sin);
    }
    /// <summary>Új pontértéket ad, a mérési adatok érintetlenek maradnak.</summary>
    public LidarPoint WithConverted(double x, double y) => this with { ConvertedX = x, ConvertedY = y };
    /// <summary>Az ötpontos kalibráció referencia-vásznának képpontja; null, ha nincs leképezés.
    /// Nem milliméter, ezért a fizikai ConvertedX/Y koordinátától független.</summary>
    public double? ScreenX { get; init; }
    public double? ScreenY { get; init; }
    public LidarPoint WithScreen(double? x,double? y) => this with { ScreenX=x, ScreenY=y };
    public (double X,double Y)? GetScreenXY() => ScreenX is double x && ScreenY is double y
        && double.IsFinite(x) && double.IsFinite(y) ? (x,y) : null;

    /// <summary>Azonos nyers minta ellenőrzése a konvertált koordinátától függetlenül.</summary>
    public bool SameMeasurement(LidarPoint other) => AngleDegrees == other.AngleDegrees
        && DistanceMillimeters == other.DistanceMillimeters && Quality == other.Quality
        && NewRevolution == other.NewRevolution && Timestamp == other.Timestamp;
}

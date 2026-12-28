using System.Text.Json.Serialization;
using EasyWall.GameHost;

namespace EasyWall.Lidar;

/// <summary>Az ötpontos fal-kalibráció tényleges láncszeme. A nyers poláris mérésből
/// a négy sarok projektív (vagy szükség esetén affin) leképezésével vászonpixelt számít.
/// Az ötödik pont a pontosság ellenőrzésére szolgál. Nem írja felül a milliméteres
/// ConvertedX/Y-t, így a fizikai szűrők a lánc bármely helyén helyes egységekkel dolgoznak.</summary>
public sealed class LidarCalibrationFilter : LidarConfiguredFilter
{
    private CalibrationMeasurement[] _points = [];
    private ProjectionCalibration? _model;
    public override string Name => "Kalibráció";
    /// <summary>Kikapcsolt állapotban a szűrő átereszt, és nem készít vászonkoordinátát.</summary>
    public bool Enabled { get; set; }
    /// <summary>Az öt referencia vászonpixel-koordinátájának eredeti felbontása.</summary>
    public int ReferenceWidth { get; set; } = 1920;
    public int ReferenceHeight { get; set; } = 1080;
    /// <summary>Az a kijelző és vetítési eltolás, amelyhez az öt pont tartozik.
    /// Null kijelzőazonosító esetén a játékhost a kézi beállítás elfogadásakor társítja.</summary>
    public string? DisplayId { get; set; }
    public int? DisplayOrientationDegrees { get; set; }
    public int ProjectionOffsetX { get; set; }
    public int ProjectionOffsetY { get; set; }

    /// <summary>Bal felső, jobb felső, jobb alsó, bal alsó, középső pont.
    /// A modell csak beállításkor vagy betöltéskor készül el, nem mérésenként.</summary>
    public CalibrationMeasurement[] Points
    {
        get { lock(FilterGate) return _points.ToArray(); }
        set
        {
            lock(FilterGate)
            {
                _points=value?.ToArray() ?? [];
                _model=_points.Length==5 && _points.All(p=>p is not null)
                    ? ProjectionCalibration.TryCreate(_points) : null;
            }
        }
    }

    [JsonIgnore] public bool IsReady { get { lock(FilterGate) return Enabled && _model is not null && ReferenceWidth>0 && ReferenceHeight>0; } }
    [JsonIgnore] public string Mode { get { lock(FilterGate) return _model?.Mode ?? "Nincs érvényes leképezés"; } }
    [JsonIgnore] public bool Mirrored { get { lock(FilterGate) return _model?.Mirrored==true; } }
    [JsonIgnore] public double? MaxErrorPixels { get { lock(FilterGate) return _model is null ? null : _points.Max(ErrorAt); } }
    [JsonIgnore] public double? CenterErrorPixels { get { lock(FilterGate) return _model is null ? null : ErrorAt(_points[4]); } }

    private double ErrorAt(CalibrationMeasurement p)
    {
        var mapped=_model!.Transform(p.Angle,p.Distance)!.Value;
        return Math.Sqrt(Math.Pow(mapped.X-p.ScreenX,2)+Math.Pow(mapped.Y-p.ScreenY,2));
    }

    /// <summary>A vászonpozícióból a fizikai poláris koordináta (diagnosztikai visszafelé mutatáshoz).</summary>
    public (double Angle,double Distance)? Inverse(double x,double y)
    { lock(FilterGate) return Enabled ? _model?.Inverse(x,y) : null; }

    /// <summary>Érvényes felbontás-arány esetén a referencia-pixelek és a tényleges vászon
    /// pixelei közötti skála. Ez nem újabb geometriai kalibráció.</summary>
    public bool TryGetScale(int width,int height,out double sx,out double sy)
    {
        sx=sy=0;
        lock(FilterGate)
        {
            if (!IsReady || width<=0 || height<=0) return false;
            double aspect=(double)ReferenceWidth/ReferenceHeight;
            if (Math.Abs(aspect/((double)width/height)-1)>0.005) return false;
            sx=(double)width/ReferenceWidth; sy=(double)height/ReferenceHeight;
            return true;
        }
    }

    protected override bool Process(ref LidarPoint point)
    {
        if (!Enabled) return true;
        var mapped=_model?.Transform(point.AngleDegrees,point.DistanceMillimeters);
        // Nem elutasító szűrő: a varázsló és a fizikai diagnosztika érvénytelen
        // projektív nevező mellett is megkapja a nyers mintát. A játék csak
        // ténylegesen kiszámított vászonkoordinátát használhat.
        point=point.WithScreen(mapped?.X,mapped?.Y);
        return true;
    }

    public override void Validate() => Edit(() =>
    {
        if (ReferenceWidth<=0 || ReferenceHeight<=0 || DisplayOrientationDegrees is not (null or 0 or 90 or 180 or 270) || _points.Length is not (0 or 5)
            || _points.Any(p=>p is null || !float.IsFinite(p.Angle) || !float.IsFinite(p.Distance)
                || p.Distance<0 || !double.IsFinite(p.ScreenX) || !double.IsFinite(p.ScreenY) || p.Samples<0))
            throw new ArgumentException("Kalibráció: pozitív felbontás és öt véges referenciapont szükséges.");
        if (Enabled && _model is null)
            throw new ArgumentException("A kalibráció bekapcsolásához öt érvényes, számítható referenciapont szükséges.");
    });

    protected override string Describe() => !Enabled ? "KI · "+_points.Length+"/5 pont"
        : $"{Mode} · {ReferenceWidth}×{ReferenceHeight} px · középhiba {CenterErrorPixels:0.0} px";
}

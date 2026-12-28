using EasyWall.GameHost;

namespace EasyWall.Lidar;

/// <summary>A már konvertált koordinátát tükrözi, forgatja, majd eltolja; a nyers X/Y változatlan.</summary>
public sealed class LidarOrientationFilter : LidarConfiguredFilter
{
    public override string Name => "Orientáció";
    // Legacy raw-angle reversal remains compatible with existing profiles.
    public bool ReverseAngle { get; set; }
    public bool MirrorX { get; set; }
    public bool MirrorY { get; set; }
    public bool AutoFromCalibration { get; set; } = true;
    // A rajzon megadott hozzávetőleges szenzorhely a kép szélességéhez/magasságához
    // viszonyítva; NEM milliméteres eltolás. A valódi LiDAR origó (0,0) marad.
    public double? PlacementX { get; set; }
    public double? PlacementY { get; set; }

    public static double CardinalAngle(double angle) =>
        ((Math.Round(angle / 90, MidpointRounding.AwayFromZero) * 90 % 360) + 360) % 360;

    public static LidarOrientationFilter FromPlacement(double x, double y, double zeroDirection, bool reverse)
    {
        if (!double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(zeroDirection))
            throw new ArgumentException("Érvénytelen LiDAR elhelyezés.");
        return new LidarOrientationFilter { PlacementX=x, PlacementY=y,
            AngleOffset=CardinalAngle(zeroDirection), ReverseAngle=reverse, AutoFromCalibration=false };
    }
    private double _angleOffset, _cos = 1, _sin;
    public double AngleOffset
    {
        get => _angleOffset;
        set { _angleOffset = value; (_sin, _cos) = Math.SinCos(value * Math.PI / 180d);
            if (Math.Abs(_sin) < 1e-12) _sin = 0;
            if (Math.Abs(_cos) < 1e-12) _cos = 0; }
    }
    public int OffsetX { get; set; }
    public int OffsetY { get; set; }
    protected override bool Process(ref LidarPoint point)
    {
        var (x, y) = point.GetConvertedXY();
        var oriented = TransformCore(x,y);
        point = point.WithConverted(oriented.X,oriented.Y);
        return true;
    }

    /// <summary>Raw-angle reversal, rotation, independent output-axis mirrors, signed translation.</summary>
    public (double X,double Y) Transform(double x,double y)
    {
        lock (FilterGate) return TransformCore(x,y);
    }

    private (double X,double Y) TransformCore(double x,double y)
    {
        if (ReverseAngle) y=-y;
        double rx=x*_cos-y*_sin, ry=x*_sin+y*_cos;
        return ((MirrorX ? -rx : rx)+OffsetX,(MirrorY ? -ry : ry)+OffsetY);
    }

    internal bool SameGeometry(LidarOrientationFilter other) =>
        ReverseAngle==other.ReverseAngle && MirrorX==other.MirrorX && MirrorY==other.MirrorY
        && Math.Abs(Math.IEEERemainder(AngleOffset-other.AngleOffset,360))<1e-8
        && OffsetX==other.OffsetX && OffsetY==other.OffsetY;

    /// <summary>The four labelled targets define right/down in the raw LiDAR plane.
    /// Keep the sensor as origin, even when it is on the other side or above the picture.
    /// Reflection is encoded once; the separate raw-polar homography does not use this transform.</summary>
    public static LidarOrientationFilter? Infer(IReadOnlyList<CalibrationMeasurement> points)
    {
        if (points.Count<4) return null;
        var corners=points.Take(4).OrderBy(p=>p.Number).ToArray();
        if (!corners.Select(p=>p.Number).SequenceEqual(new[]{1,2,3,4}) ||
            corners.Any(p=>!float.IsFinite(p.Angle)||!float.IsFinite(p.Distance)||p.Distance<0)) return null;
        var xy=corners.Select(p=>
        {
            var (sin,cos)=Math.SinCos(p.Angle*Math.PI/180);
            return (X:p.Distance*cos,Y:p.Distance*sin);
        }).ToArray();
        double rx=(xy[1].X-xy[0].X+xy[2].X-xy[3].X)/2;
        double ry=(xy[1].Y-xy[0].Y+xy[2].Y-xy[3].Y)/2;
        double dx=(xy[3].X-xy[0].X+xy[2].X-xy[1].X)/2;
        double dy=(xy[3].Y-xy[0].Y+xy[2].Y-xy[1].Y)/2;
        double length=Math.Sqrt((rx*rx+ry*ry)*(dx*dx+dy*dy));
        double cross=rx*dy-ry*dx;
        if (!double.IsFinite(length)||length<1||Math.Abs(cross)<length*.1) return null;
        double angle=(-Math.Atan2(ry,rx)*180/Math.PI+360)%360;
        return new LidarOrientationFilter { AngleOffset=CardinalAngle(angle),MirrorY=cross<0 };
    }
    public override void Validate()
    {
        if (!double.IsFinite(AngleOffset) || AngleOffset < 0 || AngleOffset > 360
            || (PlacementX is double px && !double.IsFinite(px)) || (PlacementY is double py && !double.IsFinite(py))
            || OffsetX is < -12000 or > 12000 || OffsetY is < -12000 or > 12000)
            throw new ArgumentException("Szög: 0–360°, eltolás: −12000–+12000 mm.");
    }
    protected override string Describe() => $"{AngleOffset:0.0}°{(ReverseAngle ? " · fordított szög" : "")}{(MirrorX ? " · X tükör" : "")}{(MirrorY ? " · Y tükör" : "")} · {OffsetX}, {OffsetY} mm{(AutoFromCalibration ? " · auto" : "")}";
}

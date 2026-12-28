namespace EasyWall.Lidar;

/// <summary>A már konvertált koordinátát tükrözi, forgatja, majd eltolja; a nyers X/Y változatlan.</summary>
public sealed class LidarOrientationFilter : LidarConfiguredFilter
{
    public override string Name => "Orientáció";
    public bool ReverseAngle { get; set; }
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
        if (ReverseAngle) y = -y;
        double c = _cos, s = _sin;
        point = point.WithConverted(x * c - y * s + OffsetX, x * s + y * c + OffsetY);
        return true;
    }
    public override void Validate()
    {
        if (!double.IsFinite(AngleOffset) || AngleOffset < 0 || AngleOffset > 360
            || OffsetX is < 0 or > 12000 || OffsetY is < 0 or > 12000)
            throw new ArgumentException("Szög: 0–360°, eltolás: 0–12000 mm.");
    }
    protected override string Describe() => $"{AngleOffset:0.0}°{(ReverseAngle ? " · fordított" : "")} · {OffsetX}, {OffsetY} mm";
}

namespace EasyWall.Lidar;

/// <summary>A már konvertált koordinátát tükrözi, forgatja, majd eltolja; a nyers X/Y változatlan.</summary>
public sealed class LidarOrientationFilter : LidarConfiguredFilter
{
    public override string Name => "Orientáció";
    public bool ReverseAngle { get; set; }
    public double AngleOffset { get; set; }
    public int OffsetX { get; set; }
    public int OffsetY { get; set; }
    protected override bool Process(ref LidarPoint point)
    {
        double x = point.ConvertedX, y = ReverseAngle ? -point.ConvertedY : point.ConvertedY;
        double angle = AngleOffset * Math.PI / 180d;
        double c = Math.Cos(angle), s = Math.Sin(angle);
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

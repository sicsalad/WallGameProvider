using EasyWall.Lidar;

namespace EasyWall.GameHost;

/// <summary>A fizikai szűrőkön átjutott előtérpont és a hozzá tartozó háttérreferencia.</summary>
public sealed class LidarForegroundEventArgs(LidarPoint point, float reference) : EventArgs
{
    public LidarPoint Point { get; } = point;
    internal ILidarPointFilter[]? FilterSnapshot { get; init; }
    public float AngleDegrees => Point.AngleDegrees;
    public float DistanceMillimeters => Point.DistanceMillimeters;
    public float ReferenceDistanceMillimeters { get; } = reference;
    public float DifferenceMillimeters => DistanceMillimeters - ReferenceDistanceMillimeters;
    public float DifferencePercent => ReferenceDistanceMillimeters > 0 ? DifferenceMillimeters / ReferenceDistanceMillimeters * 100 : 0;
}

namespace EasyWall.RPLIDAR;

public sealed class RplidarPointEventArgs(RplidarPoint point) : EventArgs
{
    public RplidarPoint Point { get; } = point;
}

/// <summary>Last valid measurement from a completed 360-degree revolution.</summary>
public readonly record struct AngleMeasurement(
    float ActualAngle, float DistanceMillimeters, DateTimeOffset Timestamp);

namespace EasyWall.RPLIDAR;

/// <summary>Device object persists across physical disconnects. Live data requires an open connection.</summary>
public interface IRplidarController : IAsyncDisposable, IDisposable
{
    event EventHandler<RplidarPointEventArgs>? PointReceived;
    bool EnableDistanceMap { get; set; }
    int AngleDirection { get; set; }
    float AngleOffsetDegrees { get; set; }
    AngleMeasurement? GetDistanceAtAngle(float angleDegrees, float toleranceDegrees = 0.5f);
    IReadOnlyList<AngleMeasurement> GetLastCompleteRevolution();
    string SerialNumber { get; }
    string? PortName { get; }
    RplidarInfo? Info { get; }
    RplidarHealth? Health { get; }
    RplidarConnectionState State { get; }
    bool IsMotorRunning { get; }
    Task ConnectAsync(CancellationToken cancellationToken = default);
    Task<RplidarHealth> RefreshHealthAsync(CancellationToken cancellationToken = default);
    Task StartMotorAsync(CancellationToken cancellationToken = default);
    Task StopMotorAsync(CancellationToken cancellationToken = default);
    Task StartScanAsync(RplidarScanMode mode = RplidarScanMode.Normal, CancellationToken cancellationToken = default);
    Task StopScanAsync(CancellationToken cancellationToken = default);
    IReadOnlyList<RplidarPoint> GetLatestPoints();
    Task DisconnectAsync(CancellationToken cancellationToken = default);
}

namespace EasyWall.RPLIDAR;

/// <summary>Device object persists across physical disconnects. Live data requires an open connection.</summary>
public interface IRplidarController : IAsyncDisposable, IDisposable
{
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

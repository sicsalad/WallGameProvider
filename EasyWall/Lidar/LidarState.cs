namespace EasyWall.Lidar;

/// <summary>Változtathatatlan, konzisztens állapotkép.</summary>
public sealed record LidarState(
    LidarConnectionState ConnectionState = LidarConnectionState.Disconnected,
    LidarOperatingMode OperatingMode = LidarOperatingMode.Idle,
    bool IsMotorRunning = false,
    LidarScanMode? ScanMode = null,
    bool IsCollectingData = false,
    int CollectedPointCount = 0,
    long DroppedCollectedPointCount = 0,
    string? LastError = null) : ILidarState
{
    /// <summary>Csatlakozott vagy szkennelő állapotban a kapcsolat aktív.</summary>
    public bool IsConnected => ConnectionState is LidarConnectionState.Connected or LidarConnectionState.Scanning;
}

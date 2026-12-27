namespace EasyWall.Lidar;

/// <summary>A fizikai kapcsolat és a szkennelés állapota.</summary>
public enum LidarConnectionState
{
    /// <summary>Nincs nyitott kapcsolat.</summary>
    Disconnected,
    /// <summary>A COM-port nyitva, scan még nem fut.</summary>
    Connected,
    /// <summary>A standard mérőszál fut.</summary>
    Scanning,
    /// <summary>Váratlan kommunikációs hiba történt, a portot megpróbáltuk bezárni.</summary>
    Faulted,
    /// <summary>Végleg felszabadított vezérlő.</summary>
    Disposed
}

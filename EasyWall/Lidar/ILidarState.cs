namespace EasyWall.Lidar;

/// <summary>A vezérlő pillanatnyi, önálló állapotképe. A motor, scan és adatgyűjtés külön állapot.</summary>
public interface ILidarState
{
    /// <summary>A kapcsolat fizikai állapota.</summary>
    LidarConnectionState ConnectionState { get; }
    /// <summary>Igaz, ha nyitott és használható kapcsolat van.</summary>
    bool IsConnected { get; }
    /// <summary>A vezérlő logikai üzemmódja.</summary>
    LidarOperatingMode OperatingMode { get; }
    /// <summary>A beállított motorvezérlőjel állapota, nem fordulatszám-visszajelzés.</summary>
    bool IsMotorRunning { get; }
    /// <summary>Az aktív scan mód; leállított szkennelésnél null.</summary>
    LidarScanMode? ScanMode { get; }
    /// <summary>A külön adatgyűjtési puffer jelenleg fogad-e mintákat.</summary>
    bool IsCollectingData { get; }
    /// <summary>Az adatgyűjtésből eltárolt minták száma.</summary>
    int CollectedPointCount { get; }
    /// <summary>A gyűjtési kapacitás miatt eldobott legrégebbi minták száma.</summary>
    long DroppedCollectedPointCount { get; }
    /// <summary>Az utolsó háttérszálas kommunikációs hiba, ha volt ilyen.</summary>
    string? LastError { get; }
}

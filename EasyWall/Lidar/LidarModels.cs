namespace EasyWall.Lidar;

/// <summary>A fizikai LiDAR azonosítóadatai és utoljára lekért egészségi állapota.</summary>
public interface ILidarInfo
{
    /// <summary>A Windowsban felismert eszköz megnevezése.</summary>
    string Name { get; }
    /// <summary>A készülék egyedi, hexadecimális sorozatszáma.</summary>
    string SerialNumber { get; }
    /// <summary>A soros kommunikáció COM-portja.</summary>
    string PortName { get; }
    /// <summary>A protokollban megadott numerikus modellazonosító.</summary>
    byte ModelId { get; }
    /// <summary>A firmware fő- és alverziója.</summary>
    string Firmware { get; }
    /// <summary>A hardververzió.</summary>
    byte HardwareVersion { get; }
    /// <summary>Az utolsó állapotlekérdezés; felderítés után még lehet null.</summary>
    LidarHealth? Health { get; }
}

/// <summary>Változtathatatlan eszközinformáció, amelyet az eseménykezelő vagy a felület biztonságosan olvashat.</summary>
public sealed record LidarInfo(
    string Name, string SerialNumber, string PortName, byte ModelId,
    string Firmware, byte HardwareVersion, LidarHealth? Health = null) : ILidarInfo;

/// <summary>A készülék GET_HEALTH válaszának állapotkódja.</summary>
public enum LidarHealthStatus : byte
{
    /// <summary>A készülék nem jelzett hibát.</summary>
    Good = 0,
    /// <summary>A készülék figyelmeztető állapotot jelzett.</summary>
    Warning = 1,
    /// <summary>A készülék hibát jelzett, nem indítunk scan-t.</summary>
    Error = 2
}

/// <summary>Az utoljára lekért hardverállapot, hibakód és UTC időpont.</summary>
public sealed record LidarHealth(LidarHealthStatus Status, ushort ErrorCode, DateTimeOffset ReadAt);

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

/// <summary>A logikai üzemmód. A tanulás és kalibrálás későbbi bővítésre fenntartott értékek.</summary>
public enum LidarOperatingMode
{
    /// <summary>Pihenés, nincs aktív normál szkennelés.</summary>
    Idle,
    /// <summary>Normál adatfeldolgozási üzem, Normal vagy Force scan mellett.</summary>
    Normal,
    /// <summary>Későbbi háttértanításhoz fenntartva.</summary>
    Learning,
    /// <summary>Későbbi koordinátakalibrációhoz fenntartva.</summary>
    Calibration
}

/// <summary>A standard ötbájtos mérési csomagot használó scan mód.</summary>
public enum LidarScanMode
{
    /// <summary>Standard SCAN indítás.</summary>
    Normal,
    /// <summary>Standard FORCE_SCAN indítás.</summary>
    Force
}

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

/// <summary>Egy standard nyers mérés: szög fokban, távolság mm-ben, minőség, fordulatjel és UTC időbélyeg.
/// A nulla távolságú mérés is az adatfolyam része; nem bizonyít érvényes visszaverődést.</summary>
public readonly record struct LidarPoint(float AngleDegrees, float DistanceMillimeters, byte Quality,
    bool NewRevolution, DateTimeOffset Timestamp);

/// <summary>A mérőszál által közzétett egyedi pont eseményargumentuma.</summary>
public sealed class LidarPointEventArgs(LidarPoint point) : EventArgs
{
    /// <summary>Az aktuális dekódolt mérés.</summary>
    public LidarPoint Point { get; } = point;
}

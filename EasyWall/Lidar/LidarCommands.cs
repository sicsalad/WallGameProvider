namespace EasyWall.Lidar;

/// <summary>Az új vezérlő kizárólagos parancsfelülete. A műveletek aszinkron, sorosított végrehajtásúak.</summary>
public enum LidarCommand
{
    /// <summary>Válaszoló LiDAR-ok keresése a jelölt COM-portokon.</summary>
    ListPorts,
    /// <summary>A megadott porton csatlakozik; az opcionális sorozatszámot ellenőrzi.</summary>
    Connect,
    /// <summary>Szkennelés és motor leállítása, port felszabadítása.</summary>
    Disconnect,
    /// <summary>Az aktuális eszközadatok lekérése.</summary>
    GetInfo,
    /// <summary>Az aktuális állapotkép lekérése.</summary>
    GetState,
    /// <summary>Forgómotor bekapcsolása.</summary>
    StartMotor,
    /// <summary>Forgómotor kikapcsolása (előbb meg kell állítani a scan-t).</summary>
    StopMotor,
    /// <summary>Normál scan indítása, opcionálisan a ScanMode argumentummal választható Force is.</summary>
    StartScan,
    /// <summary>Force scan kifejezett indítása.</summary>
    StartForceScan,
    /// <summary>A szkennelés leállítása, a port és a motor megmarad.</summary>
    StopScan,
    /// <summary>Új mintagyűjtés indítása a már futó scan mellett.</summary>
    StartDataCollection,
    /// <summary>A mintagyűjtés leállítása és az addigi mérések visszaadása.</summary>
    StopDataCollection,
    /// <summary>A gyűjtött mérések másolata, a gyűjtés módosítása nélkül.</summary>
    GetCollectedData,
    /// <summary>Felderítés, csatlakozás, motor BE, Normal scan BE egyetlen parancsban.</summary>
    QuickSetup
}

/// <summary>Parancsparaméterek kulcsai. Az értékek szövegek; a vezérlő ellenőrzi és típusra alakítja azokat.</summary>
public enum LidarCommandArgument
{
    /// <summary>COM-port neve (például COM3).</summary>
    PortName,
    /// <summary>Elvárt fizikai sorozatszám; csatlakozáskor ellenőrizhető.</summary>
    SerialNumber,
    /// <summary>Normal vagy Force, a StartScan parancshoz.</summary>
    ScanMode
}

/// <summary>Egy befejezett parancs eredménye. A parancstól függően további típusos adatok is rendelkezésre állnak.</summary>
public sealed record LidarCommandResult(
    LidarCommand Command, bool Success, bool Cancelled, string Message,
    ILidarInfo? Info, ILidarState State,
    IReadOnlyList<LidarInfo>? Ports = null, IReadOnlyList<LidarPoint>? Points = null);

/// <summary>Az új LiDAR használati szerződése; nincs közvetlen kapcsolat a korábbi vezérlővel.</summary>
public interface ILidarController : IAsyncDisposable
{
    /// <summary>A kiválasztott vagy korábban csatlakoztatott eszköz információi.</summary>
    ILidarInfo? Info { get; }
    /// <summary>A jelenlegi állapot független pillanatképe.</summary>
    ILidarState State { get; }
    /// <summary>Minden dekódolt mérés eseménye a háttérszálról; az adatgyűjtéstől függetlenül.</summary>
    event EventHandler<LidarPointEventArgs>? PointReceived;
    /// <summary>Végrehajt egy parancsot, visszaadja az eredményt, és az opcionális callbacket egyszer meghívja.
    /// A callback aszinkron, a vezérlési zároláson kívül fut. A megszakítás csak a parancs végrehajtására vonatkozik.</summary>
    Task<LidarCommandResult> Command(
        LidarCommand command,
        IReadOnlyDictionary<LidarCommandArgument, string>? arguments = null,
        Func<LidarCommandResult, Task>? onCompleted = null,
        CancellationToken cancellationToken = default);
}

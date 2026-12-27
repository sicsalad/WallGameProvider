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

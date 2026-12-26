namespace EasyWall.RPLIDAR;

/// <summary>A szkennelés során választható Slamtec üzemmódok.</summary>
public enum RplidarScanMode
{
    /// <summary>Normál letapogatás az ötbájtos standard mérési csomagokkal.</summary>
    Normal,
    /// <summary>Kényszerített szkennelés (FORCE_SCAN), szintén standard mérési formátummal.</summary>
    Force,
    /// <summary>Külön kapszulás mérési protokoll; a jelenlegi vezérlő nem támogatja, ezért elutasítja.</summary>
    Express
}

/// <summary>A vezérlő nyilvántartott életciklusállapota; a motor állapota ettől külön tulajdonság.</summary>
public enum RplidarConnectionState
{
    /// <summary>Nincs nyitott soros kapcsolat, de az objektum újra csatlakoztatható.</summary>
    Disconnected,
    /// <summary>A COM-port nyitva van, szkennelés nincs folyamatban.</summary>
    Connected,
    /// <summary>A scan parancs elfogadva, a vezérlő szkennelési állapotban van.</summary>
    Scanning,
    /// <summary>Az objektum végleg felszabadult, többé nem csatlakoztatható.</summary>
    Disposed
}

/// <summary>A GET_HEALTH válaszban kapott egybájtos állapotkód.</summary>
public enum RplidarHealthStatus : byte
{
    /// <summary>Az eszköz nem jelzett hibát.</summary>
    Good = 0,
    /// <summary>Az eszköz figyelmeztető állapotot jelzett.</summary>
    Warning = 1,
    /// <summary>Az eszköz hibás állapotot jelzett; a játékvezérlő nem indít szkennelést ilyen állapotban.</summary>
    Error = 2
}

/// <summary>Az utolsó állapotlekérdezés eredménye: állapotkód, 16 bites eszközhibakód és a lekérdezés UTC időpontja.</summary>
/// <param name="Status">A szenzor állapotkódja.</param>
/// <param name="ErrorCode">A szenzor által visszaadott hibakód.</param>
/// <param name="ReadAt">Az állapot sikeres lekérdezésének UTC időpontja.</param>
public sealed record RplidarHealth(RplidarHealthStatus Status, ushort ErrorCode, DateTimeOffset ReadAt);

/// <summary>Egy dekódolt standard mérési pont: korrigált szög fokban, távolság milliméterben, hatbites minőség és az új fordulatot jelző bit.</summary>
/// <param name="AngleDegrees">Az irány- és szögeltolás-korrekció utáni, 0–360 fok közötti szög (360 kizárva).</param>
/// <param name="DistanceMillimeters">A mért távolság milliméterben; nulla esetén nincs pozitív távolságmérés.</param>
/// <param name="Quality">A standard csomag minőségjelzője (0–63). A jelenlegi háttérszűrő nem használ minőségi küszöböt.</param>
/// <param name="NewRevolution">Igaz, ha a csomag új fordulat kezdetét jelzi.</param>
public readonly record struct RplidarPoint(float AngleDegrees, float DistanceMillimeters, byte Quality, bool NewRevolution);

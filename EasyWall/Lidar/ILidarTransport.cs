namespace EasyWall.Lidar;

/// <summary>A fizikai protokoll belső határa: az API-vezérlőt elválasztja a COM-porttól és a mérési csomagoktól.</summary>
internal interface ILidarTransport
{
    /// <summary>Igaz, ha a soros port nyitva van.</summary>
    bool IsOpen { get; }
    /// <summary>Felderíti a fizikailag válaszoló eszközöket; a már saját használatban lévő portot kihagyja.</summary>
    IReadOnlyList<LidarInfo> Discover(string? skipPort, CancellationToken ct);
    /// <summary>Megnyitja a kiválasztott portot, ellenőrzi az eszközazonosítót és lekéri a health adatot.</summary>
    LidarInfo Open(string portName, string? expectedSerial, CancellationToken ct);
    /// <summary>Friss állapotadatot kér nem szkennelő eszköztől.</summary>
    LidarHealth ReadHealth(CancellationToken ct);
    /// <summary>A motor DTR jelét állítja.</summary>
    void SetMotor(bool running);
    /// <summary>Elküldi a scan parancsot és ellenőrzi a válaszleírót.</summary>
    void StartScan(LidarScanMode mode, CancellationToken ct);
    /// <summary>Egy szabványos mérési csomagot olvas a folyamatos adatfolyamból.</summary>
    LidarPoint ReadPoint(CancellationToken ct);
    /// <summary>STOP parancsot küld és kiüríti a bemeneti puffert.</summary>
    void StopScan();
    /// <summary>Megpróbálja leállítani a motort és mindenképpen felszabadítja a portot.</summary>
    void Close();
}

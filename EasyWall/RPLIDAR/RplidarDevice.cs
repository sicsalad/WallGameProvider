namespace EasyWall.RPLIDAR;

/// <summary>
/// Felderített soros eszköz leírása: név, COM-port, Windows-eszközazonosítók, USB gyártó-/termékazonosító és a lehetséges LiDAR-jelölés. Az Info külön igazolja a válaszadó LiDAR-t.
/// </summary>
/// <param name="Name">A Windowsban megjelenő eszköznév.</param>
/// <param name="PortName">Az eszköz COM-portja.</param>
/// <param name="DeviceId">A Windows által visszaadott eszközazonosító.</param>
/// <param name="PnpDeviceId">A Plug and Play eszközazonosító, ha elérhető.</param>
/// <param name="Vid">USB Vendor ID (gyártóazonosító), ha elérhető.</param>
/// <param name="Pid">USB Product ID (termékazonosító), ha elérhető.</param>
/// <param name="IsPossibleRplidar">Név vagy USB-azonosító alapján lehetséges LiDAR; önmagában még nem igazolás.</param>
public sealed record RplidarDevice(
    string Name, string PortName, string DeviceId, string? PnpDeviceId,
    string? Vid, string? Pid, bool IsPossibleRplidar)
{
    /// <summary>
    /// A sikeres GET_INFO válasz dekódolt adatai; null, ha még nincs igazolt válasz.
    /// </summary>
    public RplidarInfo? Info { get; init; }
    /// <summary>
    /// Ember számára olvasható felderítési állapot, amíg az eszköz azonosítása nem igazolt.
    /// </summary>
    public string DetectionStatus { get; init; } = "Nem ellenőrzött";

    /// <summary>
    /// Rövid, egysoros megjelenítés a kiválasztólistához: port, USB-azonosítók és felismerési állapot.
    /// </summary>
    public string DisplayText =>
        $"{Name} | {PortName} | VID: {Vid ?? "?"}, PID: {Pid ?? "?"} | " +
        (Info is null ? DetectionStatus : $"RPLIDAR igazolva, modellazonosító: {Info.ModelId}");

    /// <summary>
    /// Többsoros diagnosztikai leírás a Windows-azonosítók és a LiDAR-modell, firmware, hardververzió, sorozatszám megjelenítéséhez.
    /// </summary>
    public string Details =>
        $"Név: {Name}\nCOM-port: {PortName}\nEszközazonosító: {DeviceId}\n" +
        $"PNP-azonosító: {PnpDeviceId ?? "nincs"}\nVID: {Vid ?? "nincs"}\nPID: {Pid ?? "nincs"}\n" +
        $"Állapot: {DetectionStatus}\n" +
        (Info is null ? "RPLIDAR-adatok: nem érhetők el" :
         $"RPLIDAR modellazonosító: {Info.ModelId}\nFirmware: {Info.Firmware}\n" +
         $"Hardververzió: {Info.HardwareVersion}\nSorozatszám: {Info.SerialNumber}");
}

namespace EasyWall.RPLIDAR;

/// <summary>
/// A GET_INFO válasz azonosítóadatai: modellkód, firmware fő- és alverzió, hardververzió és a 16 bájtos sorozatszám hexadecimális szövege.
/// </summary>
/// <param name="ModelId">A gyártó protokolljában szereplő numerikus modellazonosító.</param>
/// <param name="FirmwareMajor">A firmware főverziója.</param>
/// <param name="FirmwareMinor">A firmware alverziója.</param>
/// <param name="HardwareVersion">A szenzor hardververziója.</param>
/// <param name="SerialNumber">A 16 bájtos egyedi sorozatszám hexadecimális alakja.</param>
public sealed record RplidarInfo(
    byte ModelId, byte FirmwareMajor, byte FirmwareMinor, byte HardwareVersion, string SerialNumber)
{
    /// <summary>
    /// A firmware fő- és alverziója ponttal elválasztva; az alverzió legalább két számjegyű.
    /// </summary>
    public string Firmware => $"{FirmwareMajor}.{FirmwareMinor:D2}";
}

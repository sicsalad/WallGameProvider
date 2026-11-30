namespace EasyWall.RPLIDAR;

public sealed record RplidarInfo(
    byte ModelId, byte FirmwareMajor, byte FirmwareMinor, byte HardwareVersion, string SerialNumber)
{
    public string Firmware => $"{FirmwareMajor}.{FirmwareMinor:D2}";
}

namespace EasyWall.Lidar;

/// <summary>Változtathatatlan eszközinformáció, amelyet az eseménykezelő vagy a felület biztonságosan olvashat.</summary>
public sealed record LidarInfo(
    string Name, string SerialNumber, string PortName, byte ModelId,
    string Firmware, byte HardwareVersion, LidarHealth? Health = null) : ILidarInfo
{
    /// <summary>A felületen az azonos típusú eszközök a COM-port alapján is megkülönböztethetők.</summary>
    public string DisplayName => $"{Name} ({PortName})";
}

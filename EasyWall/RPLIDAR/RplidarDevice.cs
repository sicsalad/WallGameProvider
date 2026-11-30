namespace EasyWall.RPLIDAR;

public sealed record RplidarDevice(
    string Name,
    string PortName,
    string DeviceId,
    string? PnpDeviceId,
    string? Vid,
    string? Pid,
    bool IsPossibleRplidar)
{
    public string DisplayText =>
        $"{Name} | {PortName} | VID: {Vid ?? "?"}, PID: {Pid ?? "?"} | " +
        $"Azonosító: {PnpDeviceId ?? DeviceId}" +
        (IsPossibleRplidar ? " | Lehetséges RPLIDAR" : "");
}

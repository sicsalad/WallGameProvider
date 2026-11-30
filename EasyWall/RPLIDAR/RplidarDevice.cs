namespace EasyWall.RPLIDAR;

public sealed record RplidarDevice(
    string Name, string PortName, string DeviceId, string? PnpDeviceId,
    string? Vid, string? Pid, bool IsPossibleRplidar)
{
    public RplidarInfo? Info { get; init; }
    public string DetectionStatus { get; init; } = "Nem ellenőrzött";

    public string DisplayText =>
        $"{Name} | {PortName} | VID: {Vid ?? "?"}, PID: {Pid ?? "?"} | " +
        (Info is null ? DetectionStatus : $"RPLIDAR igazolva, modellazonosító: {Info.ModelId}");

    public string Details =>
        $"Név: {Name}\nCOM-port: {PortName}\nEszközazonosító: {DeviceId}\n" +
        $"PNP-azonosító: {PnpDeviceId ?? "nincs"}\nVID: {Vid ?? "nincs"}\nPID: {Pid ?? "nincs"}\n" +
        $"Állapot: {DetectionStatus}\n" +
        (Info is null ? "RPLIDAR-adatok: nem érhetők el" :
         $"RPLIDAR modellazonosító: {Info.ModelId}\nFirmware: {Info.Firmware}\n" +
         $"Hardververzió: {Info.HardwareVersion}\nSorozatszám: {Info.SerialNumber}");
}

using System.Management;
using System.Text.RegularExpressions;

namespace EasyWall.RPLIDAR;

public sealed class WindowsRplidarDeviceDiscovery : IRplidarDeviceDiscovery
{
    private static readonly Regex PortPattern = new(@"\((COM\d+)\)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex VidPattern = new(@"VID_([0-9A-F]{4})", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex PidPattern = new(@"PID_([0-9A-F]{4})", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public Task<IReadOnlyList<RplidarDevice>> DiscoverAsync(CancellationToken cancellationToken = default)
        => Task.Run(async () =>
        {
            var devices = new List<RplidarDevice>();
            using var searcher = new ManagementObjectSearcher(
                "SELECT Name, DeviceID, PNPDeviceID FROM Win32_PnPEntity WHERE Name LIKE '%(COM%'");
            using var results = searcher.Get();
            foreach (ManagementObject item in results)
            {
                cancellationToken.ThrowIfCancellationRequested();
                using (item)
                {
                    var name = item["Name"]?.ToString() ?? "";
                    var match = PortPattern.Match(name);
                    if (!match.Success) continue;
                    var pnpId = item["PNPDeviceID"]?.ToString();
                    var deviceId = item["DeviceID"]?.ToString() ?? "";
                    var id = pnpId ?? deviceId;
                    var vid = VidPattern.Match(id);
                    var pid = PidPattern.Match(id);
                    var v = vid.Success ? vid.Groups[1].Value.ToUpperInvariant() : null;
                    var p = pid.Success ? pid.Groups[1].Value.ToUpperInvariant() : null;
                    var candidate = name.Contains("RPLIDAR", StringComparison.OrdinalIgnoreCase) ||
                                    name.Contains("SLAMTEC", StringComparison.OrdinalIgnoreCase) ||
                                    (v == "10C4" && p == "EA60");
                    var device = new RplidarDevice(name, match.Groups[1].Value, deviceId, pnpId, v, p, candidate);
                    if (candidate)
                    {
                        var info = await RplidarProtocol.TryGetInfoAsync(device.PortName, cancellationToken);
                        device = device with
                        {
                            Info = info,
                            DetectionStatus = info is null ? "USB-adapter látható, RPLIDAR nem válaszolt" : "RPLIDAR válaszolt"
                        };
                    }
                    else
                        device = device with { DetectionStatus = "Nem vizsgált (nem ismert RPLIDAR-adapter)" };
                    if (device.Info is not null) devices.Add(device);
                }
            }
            return (IReadOnlyList<RplidarDevice>)devices.OrderBy(d => d.PortName, StringComparer.OrdinalIgnoreCase).ToArray();
        }, cancellationToken);
}

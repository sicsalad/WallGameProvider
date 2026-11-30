using System.Management;
using System.Text.RegularExpressions;

namespace EasyWall.RPLIDAR;

/// <summary>
/// Enumerates Windows USB/serial adapters. Identification of an actual RPLIDAR
/// requires a later protocol handshake; USB metadata alone is not proof.
/// </summary>
public sealed class WindowsRplidarDeviceDiscovery : IRplidarDeviceDiscovery
{
    private static readonly Regex PortPattern = new(@"\((COM\d+)\)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex VidPattern = new(@"VID_([0-9A-F]{4})", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex PidPattern = new(@"PID_([0-9A-F]{4})", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public Task<IReadOnlyList<RplidarDevice>> DiscoverAsync(CancellationToken cancellationToken = default)
        => Task.Run<IReadOnlyList<RplidarDevice>>(() =>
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
                    var possible = name.Contains("RPLIDAR", StringComparison.OrdinalIgnoreCase) ||
                                   name.Contains("SLAMTEC", StringComparison.OrdinalIgnoreCase);

                    devices.Add(new RplidarDevice(
                        name, match.Groups[1].Value, deviceId, pnpId,
                        vid.Success ? vid.Groups[1].Value.ToUpperInvariant() : null,
                        pid.Success ? pid.Groups[1].Value.ToUpperInvariant() : null,
                        possible));
                }
            }

            return devices.OrderBy(d => d.PortName, StringComparer.OrdinalIgnoreCase).ToArray();
        }, cancellationToken);
}

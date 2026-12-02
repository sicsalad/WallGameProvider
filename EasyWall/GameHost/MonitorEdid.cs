using Microsoft.Win32;
using System.IO;
using System.Text;

namespace EasyWall.GameHost;

/// <summary>Reads the monitor's EDID from its Windows PnP instance (no administrator rights needed normally).</summary>
public sealed record MonitorEdid(string Manufacturer, int ProductCode, string Serial, string Model,
    string InstancePath, string Identity);

public static class MonitorEdidReader
{
    public static MonitorEdid? TryRead(string pnpInterfaceId)
    {
        if (string.IsNullOrWhiteSpace(pnpInterfaceId)) return null;
        try
        {
            // EnumDisplayDevices(..., EDD_GET_DEVICE_INTERFACE_NAME) returns:
            // \\?\DISPLAY#DEL4098#5&...#{interface-guid}
            var normalized = pnpInterfaceId.Trim().Replace('/', '\\');
            var parts = normalized.Split('#');
            if (parts.Length < 3 || !parts[0].EndsWith("DISPLAY", StringComparison.OrdinalIgnoreCase))
                return null;
            var instance = $@"DISPLAY\{parts[1]}\{parts[2]}";
            using var key = Registry.LocalMachine.OpenSubKey(
                $@"SYSTEM\CurrentControlSet\Enum\{instance}\Device Parameters");
            if (key?.GetValue("EDID") is not byte[] data || data.Length < 128) return null;
            return Parse(data, instance);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException
            or ArgumentException or IOException) { return null; }
    }

    public static MonitorEdid? Parse(byte[] edid, string instancePath)
    {
        if (edid.Length < 128 || !edid.AsSpan(0, 8).SequenceEqual(
                new byte[] { 0, 255, 255, 255, 255, 255, 255, 0 }))
            return null;
        var word = (edid[8] << 8) | edid[9];
        string manufacturer = new string(new[]
        {
            (char)('A' + ((word >> 10) & 31) - 1),
            (char)('A' + ((word >> 5) & 31) - 1),
            (char)('A' + (word & 31) - 1)
        });
        var product = edid[10] | edid[11] << 8;
        var numericSerial = BitConverter.ToUInt32(edid, 12);
        string model = "";
        string textSerial = "";
        for (int i = 54; i + 18 <= 126; i += 18)
        {
            if (edid[i] != 0 || edid[i + 1] != 0 || edid[i + 2] != 0) continue;
            var tag = edid[i + 3];
            if (tag != 0xFC && tag != 0xFF) continue;
            var text = Encoding.ASCII.GetString(edid, i + 5, 13).TrimEnd('\0', '\n', '\r', ' ');
            if (tag == 0xFC) model = text;
            else textSerial = text;
        }
        // Many monitors report zero/default serials. In that case the PnP instance
        // differentiates connectors, but is not guaranteed stable after driver reinstallation.
        var serial = !string.IsNullOrWhiteSpace(textSerial) ? textSerial :
            numericSerial is 0 or uint.MaxValue ? "" : numericSerial.ToString("X8");
        var identity = !string.IsNullOrEmpty(serial)
            ? $"EDID:{manufacturer}:{product:X4}:{serial}"
            : $"PNP:{instancePath.ToUpperInvariant()}";
        return new MonitorEdid(manufacturer, product, serial, model, instancePath, identity);
    }
}

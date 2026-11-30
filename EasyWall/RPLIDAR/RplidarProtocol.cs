using System.IO;
using System.IO.Ports;

namespace EasyWall.RPLIDAR;

/// <summary>Reads the Slamtec RPLIDAR GET_INFO response; no motor or scan commands are sent.</summary>
public static class RplidarProtocol
{
    public static Task<RplidarInfo?> TryGetInfoAsync(string portName, CancellationToken cancellationToken = default)
        => Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var port = new SerialPort(portName, 115200, Parity.None, 8, StopBits.One)
            {
                ReadTimeout = 700,
                WriteTimeout = 700,
                DtrEnable = false,
                RtsEnable = false
            };
            try
            {
                port.Open();
                port.DiscardInBuffer();
                port.Write(new byte[] { 0xA5, 0x50 }, 0, 2);
                // Descriptor: A5 5A 14 00 00 00 04, then 20-byte device info.
                var deadline = DateTime.UtcNow.AddMilliseconds(1700);
                var header = new byte[7];
                var matched = 0;
                while (DateTime.UtcNow < deadline)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    int b;
                    try { b = port.ReadByte(); }
                    catch (TimeoutException) { continue; }
                    if (b < 0) continue;
                    if (matched == 0 && b != 0xA5) continue;
                    if (matched == 1 && b != 0x5A) { matched = b == 0xA5 ? 1 : 0; continue; }
                    header[matched++] = (byte)b;
                    if (matched != 7) continue;
                    matched = 0;
                    var size = (uint)(header[2] | header[3] << 8 | header[4] << 16 | (header[5] & 0x3F) << 24);
                    if (size != 20 || header[6] != 0x04) continue;
                    var payload = new byte[20];
                    for (var i = 0; i < payload.Length; i++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        payload[i] = (byte)port.ReadByte();
                    }
                    return new RplidarInfo(payload[0], payload[2], payload[1], payload[3],
                        Convert.ToHexString(payload.AsSpan(4, 16)));
                }
                return null;
            }
            catch (Exception ex) when (ex is TimeoutException or IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                return null;
            }
        }, cancellationToken);
}

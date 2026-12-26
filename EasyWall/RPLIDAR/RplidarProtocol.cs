using System.IO;
using System.IO.Ports;

namespace EasyWall.RPLIDAR;

/// <summary>A Slamtec RPLIDAR azonosítására szolgáló soros GET_INFO lekérdezés. Nem küld motorindítási vagy szkennelési parancsot.</summary>
public static class RplidarProtocol
{
    /// <summary>
    /// Háttérfeladatban ideiglenesen megnyitja a megadott COM-portot 115200 baud sebességgel, GET_INFO parancsot küld, megkeresi és ellenőrzi a válaszleírót, majd dekódolja a 20 bájtos adatblokkot. Kezelt kommunikációs hiba vagy válaszhiány esetén null; a megszakítást továbbadja.
    /// </summary>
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
                // A válasz hétbájtos leírója: A5 5A 14 00 00 00 04, utána 20 bájt eszközinformáció.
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
                    // A két szinkronbájtot keressük; hibás kezdőbájt esetén folytatjuk a keresést.
                    if (matched == 0 && b != 0xA5) continue;
                    if (matched == 1 && b != 0x5A) { matched = b == 0xA5 ? 1 : 0; continue; }
                    header[matched++] = (byte)b;
                    if (matched != 7) continue;
                    matched = 0;
                    // A leíró alsó 30 bitje a hasznos adat hossza, a felső két bit módjelző.
                    var size = (uint)(header[2] | header[3] << 8 | header[4] << 16 | (header[5] & 0x3F) << 24);
                    if (size != 20 || header[6] != 0x04) continue;
                    var payload = new byte[20];
                    for (var i = 0; i < payload.Length; i++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        payload[i] = (byte)port.ReadByte();
                    }
                    // Modell, fő-/alverzió, hardververzió és 16 bájtos egyedi sorozatszám.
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

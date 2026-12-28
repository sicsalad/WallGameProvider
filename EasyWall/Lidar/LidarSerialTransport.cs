using System.Diagnostics;
using System.IO;
using System.IO.Ports;
using System.Management;
using System.Text.RegularExpressions;

namespace EasyWall.Lidar;

/// <summary>Az A1/A1M8 standard soros protokoll új, önálló implementációja. A régi RPLIDAR osztályokat nem használja.</summary>
internal sealed class LidarSerialTransport : ILidarTransport
{
    /// <summary>A válaszokban szereplő COM-port nevének mintája.</summary>
    private static readonly Regex PortPattern = new(@"\((COM\d+)\)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    /// <summary>A közvetlenül megadott COM-port ellenőrzése.</summary>
    private static readonly Regex PortNamePattern = new(@"^COM[1-9]\d*$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    /// <summary>Az adapter nevéből és portjából álló utolsó felderítési névjegyzék.</summary>
    private readonly Dictionary<string, string> _knownNames = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>A vezérlő által kizárólagosan megnyitott port.</summary>
    private SerialPort? _port;

    /// <inheritdoc />
    public bool IsOpen => _port is { IsOpen: true };

    /// <summary>Az ismert LiDAR/CP210x USB-adaptereket vizsgálja, és csak érvényes GET_INFO válasz esetén adja vissza őket.</summary>
    public IReadOnlyList<LidarInfo> Discover(string? skipPort, CancellationToken ct)
    {
        var candidates = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        using var searcher = new ManagementObjectSearcher(
            "SELECT Name, DeviceID, PNPDeviceID FROM Win32_PnPEntity WHERE Name LIKE '%(COM%'");
        using var results = searcher.Get();
        foreach (ManagementObject item in results)
        {
            using (item)
            {
                ct.ThrowIfCancellationRequested();
                var name = item["Name"]?.ToString() ?? "";
                var match = PortPattern.Match(name);
                if (!match.Success) continue;
                var id = item["PNPDeviceID"]?.ToString() ?? item["DeviceID"]?.ToString() ?? "";
                // Idegen soros eszközöknek nem küldünk azonosítóparancsot.
                if (!name.Contains("RPLIDAR", StringComparison.OrdinalIgnoreCase)
                    && !name.Contains("SLAMTEC", StringComparison.OrdinalIgnoreCase)
                    && !(id.Contains("VID_10C4", StringComparison.OrdinalIgnoreCase)
                         && id.Contains("PID_EA60", StringComparison.OrdinalIgnoreCase))) continue;
                candidates[match.Groups[1].Value] = name;
            }
        }

        var found = new List<LidarInfo>();
        foreach (var (portName, name) in candidates.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase))
        {
            ct.ThrowIfCancellationRequested();
            _knownNames[portName] = name;
            if (string.Equals(portName, skipPort, StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                // A felderítés nem indít szkennelést és nem kapcsolja be a motort.
                using var port = CreatePort(portName);
                port.Open();
                found.Add(ReadInfo(port, name, ct));
            }
            catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException
                or InvalidOperationException or ArgumentException)
            {
                // Foglalt vagy nem válaszoló COM-port nem kerül az igazolt listába.
            }
        }
        ct.ThrowIfCancellationRequested();
        return found.AsReadOnly();
    }

    /// <summary>Az eszköz a port megnyitása után ismét azonosítandó, hogy a kiválasztott sorozatszám ne változhasson észrevétlenül.</summary>
    public LidarInfo Open(string portName, string? expectedSerial, CancellationToken ct)
    {
        if (IsOpen) throw new InvalidOperationException("Már van nyitott COM-kapcsolat.");
        if (!PortNamePattern.IsMatch(portName)) throw new ArgumentException("Érvénytelen COM-port neve.");
        ct.ThrowIfCancellationRequested();
        var port = CreatePort(portName);
        try
        {
            port.Open();
            var name = _knownNames.TryGetValue(portName, out var knownName) ? knownName : $"SLAMTEC LiDAR ({portName})";
            var info = ReadInfo(port, name, ct);
            if (expectedSerial is not null && !string.Equals(info.SerialNumber, expectedSerial, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("A porton más sorozatszámú LiDAR válaszolt.");
            var health = ReadHealth(port, ct);
            ct.ThrowIfCancellationRequested();
            _port = port;
            return info with { Health = health };
        }
        catch
        {
            port.Dispose();
            throw;
        }
    }

    /// <inheritdoc />
    public LidarHealth ReadHealth(CancellationToken ct) => ReadHealth(RequirePort(), ct);

    /// <inheritdoc />
    public void SetMotor(bool running)
    {
        // A megszokott A1 CP210x adapter aktív alacsony DTR motorvezérléssel működik.
        RequirePort().DtrEnable = !running;
    }

    /// <inheritdoc />
    public void StartScan(LidarScanMode mode, CancellationToken ct)
    {
        var port = RequirePort();
        ct.ThrowIfCancellationRequested();
        port.DiscardInBuffer();
        Send(port, mode == LidarScanMode.Force ? (byte)0x21 : (byte)0x20);
        ReadDescriptor(port, 5, 1, 0x81, ct);
        ct.ThrowIfCancellationRequested();
    }

    /// <inheritdoc />
    public LidarPoint ReadPoint(CancellationToken ct)
    {
        var port = RequirePort();
        var watch = Stopwatch.GetTimestamp();
        Span<byte> frame = stackalloc byte[5];
        for (int i = 0; i < frame.Length; i++) frame[i] = ReadByte(port, watch, 2500, ct);
        // Hibás szinkronbiteknél egy bájttal továbblépünk, nem tételezzük fel,
        // hogy a következő ötbájtos blokk biztosan csomaghatáron van.
        LidarPoint point;
        while (!LidarPacketDecoder.TryDecode(frame, out point))
        {
            frame[1..].CopyTo(frame);
            frame[4] = ReadByte(port, watch, 2500, ct);
        }
        return point;
    }

    /// <inheritdoc />
    public void StopScan()
    {
        var port = RequirePort();
        Send(port, 0x25);
        port.DiscardInBuffer();
    }

    /// <inheritdoc />
    public void Close()
    {
        var port = _port;
        _port = null;
        if (port is null) return;
        try
        {
            if (port.IsOpen)
            {
                try { Send(port, 0x25); }
                catch (Exception ex) when (ex is IOException or TimeoutException or InvalidOperationException) { }
                finally
                {
                    try { port.DtrEnable = true; }
                    catch (Exception ex) when (ex is IOException or InvalidOperationException) { }
                }
            }
        }
        finally { port.Dispose(); }
    }

    /// <summary>A port alapbeállításai. A motorvezérlés kezdetben kikapcsolt állapotú.</summary>
    private static SerialPort CreatePort(string portName) => new(portName, 115200, Parity.None, 8, StopBits.One)
    {
        ReadTimeout = 200,
        WriteTimeout = 500,
        DtrEnable = true,
        RtsEnable = false
    };

    /// <summary>GET_INFO válasz: húsz bájt azonosítóadat; a firmware bájtjai minor, major sorrendűek.</summary>
    private static LidarInfo ReadInfo(SerialPort port, string name, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        port.DiscardInBuffer();
        Send(port, 0x50);
        ReadDescriptor(port, 20, 0, 0x04, ct);
        var p = ReadPayload(port, 20, ct);
        return new LidarInfo(name, Convert.ToHexString(p.AsSpan(4, 16)), port.PortName,
            p[0], $"{p[2]}.{p[1]:D2}", p[3]);
    }

    /// <summary>GET_HEALTH válasz: egy bájt állapot és két bájt kis endian sorrendű hibakód.</summary>
    private static LidarHealth ReadHealth(SerialPort port, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        port.DiscardInBuffer();
        Send(port, 0x52);
        ReadDescriptor(port, 3, 0, 0x06, ct);
        var p = ReadPayload(port, 3, ct);
        if (p[0] > 2) throw new InvalidDataException("Ismeretlen LiDAR health kód.");
        return new LidarHealth((LidarHealthStatus)p[0], (ushort)(p[1] | p[2] << 8), DateTimeOffset.UtcNow);
    }

    /// <summary>A kétbájtos standard parancs küldése a soros portra.</summary>
    private static void Send(SerialPort port, byte command) => port.Write(new byte[] { 0xA5, command }, 0, 2);

    /// <summary>A válasz szinkronbájtjait határidőn belül keresi, majd ellenőrzi a hossz-, mód- és típusmezőket.</summary>
    private static void ReadDescriptor(SerialPort port, uint size, int mode, byte type, CancellationToken ct)
    {
        var watch = Stopwatch.GetTimestamp();
        bool first = false;
        while (true)
        {
            byte b = ReadByte(port, watch, 2500, ct);
            if (first && b == 0x5A) break;
            first = b == 0xA5;
        }

        Span<byte> d = stackalloc byte[5];
        for (int i = 0; i < d.Length; i++) d[i] = ReadByte(port, watch, 2500, ct);
        uint lengthAndMode = (uint)d[0] | (uint)d[1] << 8 | (uint)d[2] << 16 | (uint)d[3] << 24;
        if ((lengthAndMode & 0x3FFFFFFFu) != size || (lengthAndMode >> 30) != (uint)mode || d[4] != type)
            throw new InvalidDataException("A LiDAR válaszleírója eltér a várt protokolltól.");
    }

    /// <summary>A leíró után a teljes adatblokkot közös határidővel olvassa be.</summary>
    private static byte[] ReadPayload(SerialPort port, int count, CancellationToken ct)
    {
        var watch = Stopwatch.GetTimestamp();
        var data = new byte[count];
        for (int i = 0; i < count; i++) data[i] = ReadByte(port, watch, 2500, ct);
        return data;
    }

    /// <summary>Rövid soros időtúllépések mellett figyeli a megszakítást és a teljes olvasási határidőt.</summary>
    private static byte ReadByte(SerialPort port, long watch, int timeoutMilliseconds, CancellationToken ct)
    {
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            if (Stopwatch.GetElapsedTime(watch).TotalMilliseconds >= timeoutMilliseconds)
                throw new TimeoutException("Nem érkezett érvényes LiDAR-válasz a határidőn belül.");
            try
            {
                int value = port.ReadByte();
                if (value < 0) throw new IOException("A LiDAR adatfolyam megszakadt.");
                return (byte)value;
            }
            catch (TimeoutException) when (Stopwatch.GetElapsedTime(watch).TotalMilliseconds < timeoutMilliseconds) { }
        }
    }

    /// <summary>Csak nyitott portot ad vissza; bontott kapcsolatnál a parancs meghiúsul.</summary>
    private SerialPort RequirePort() => _port is { IsOpen: true } port ? port
        : throw new InvalidOperationException("A LiDAR nincs csatlakoztatva.");
}

using System.Collections.Concurrent;
using EasyWall.Lidar;

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

// A1 standard: 90 fok, 1000 mm, 47-es minőség és új fordulat.
byte[] frame = [(byte)((47 << 2) | 1), 1, 45, 160, 15];
Check(LidarPacketDecoder.TryDecode(frame, out var decoded), "A csomag dekódolása sikertelen.");
Check(decoded.AngleDegrees == 90 && decoded.DistanceMillimeters == 1000
    && decoded.Quality == 47 && decoded.NewRevolution, "Hibás standard csomagértékek.");
frame[0] |= 2;
Check(!LidarPacketDecoder.TryDecode(frame, out _), "Hibás fordulatbiteket elfogadott.");
frame[0] = 2;
frame[3] = 0;
frame[4] = 0;
Check(LidarPacketDecoder.TryDecode(frame, out var zero) && zero.DistanceMillimeters == 0,
    "A nulla távolságú nyers mintát is továbbítani kell.");

// A koordinátás réteg önálló, nem változtatja meg a nyers mérést.
var pipeline = new LidarPointFilterPipeline();
var emitted = new List<LidarPointXYEventArgs>();
var order = new List<string>();
pipeline.FilteredPointReceived += (_, _) => throw new InvalidOperationException("Teszt feliratkozói kivétel.");
pipeline.FilteredPointReceived += (_, e) => emitted.Add(e);
pipeline.Process(pipeline, decoded);
Check(emitted.Count == 1 && emitted[0].Point == decoded
    && Math.Abs(emitted[0].X) < 1e-8 && Math.Abs(emitted[0].Y - 1000) < 1e-8,
    "Hibás XY átalakítás vagy szűrő nélküli esemény.");
var left = new LidarPointXYEventArgs(decoded with { AngleDegrees = 180 });
var down = new LidarPointXYEventArgs(decoded with { AngleDegrees = 270 });
Check(Math.Abs(left.X + 1000) < 1e-8 && Math.Abs(left.Y) < 1e-8
    && Math.Abs(down.X) < 1e-8 && Math.Abs(down.Y + 1000) < 1e-8, "Hibás előjel vagy mértékegység.");

LidarPointFilter distance = p => { order.Add("distance"); return p.Point.DistanceMillimeters > 0; };
LidarPointFilter quality = p => { order.Add("quality"); return p.Point.Quality >= 40; };
Check(pipeline.AddFilter(distance) && pipeline.AddFilter(quality) && !pipeline.AddFilter(distance),
    "Szűrő hozzáadás vagy duplikáció kezelése hibás.");
pipeline.Process(pipeline, zero);
Check(order.SequenceEqual(new[] { "distance" }) && emitted.Count == 1,
    "Az elutasított pont nem juthat a következő szűrőhöz.");
order.Clear();
pipeline.Process(pipeline, decoded);
Check(order.SequenceEqual(new[] { "distance", "quality" }) && emitted.Count == 2,
    "A szűrők hozzáadási sorrendje vagy továbbítás hibás.");
order.Clear();
Check(pipeline.RemoveFilter(distance) && !pipeline.RemoveFilter(distance), "Szűrő eltávolítási hiba.");
pipeline.Process(pipeline, decoded);
Check(order.SequenceEqual(new[] { "quality" }) && emitted.Count == 3, "Eltávolított szűrő még futott.");
pipeline.ClearFilters();
var customFilter = new TestPointFilter();
Check(pipeline.AddFilter(customFilter), "Az objektumalapú szűrő nem regisztrálható.");
pipeline.Process(pipeline, decoded);
Check(emitted.Count == 4 && customFilter.CallCount == 1, "Az objektumalapú szűrő nem futott.");
Check(pipeline.RemoveFilter(customFilter), "Az objektumalapú szűrő nem távolítható el.");
LidarPointFilter failing = _ => throw new InvalidOperationException("Teszt szűrőhiba");
pipeline.AddFilter(failing);
pipeline.Process(pipeline, decoded);
Check(emitted.Count == 4 && pipeline.FilterErrorCount == 1 && pipeline.LastFilterError == "Teszt szűrőhiba",
    "Kivételt dobó szűrő nem utasította el a pontot.");
pipeline.RemoveFilter(failing);
pipeline.Process(pipeline, decoded);
Check(emitted.Count == 5, "A szűrőhiba után nem folytatódott a továbbítás.");

var transport = new FakeTransport();
await using var controller = new LidarController(transport);
Check(controller.State.ConnectionState == LidarConnectionState.Disconnected, "Hibás kezdeti állapot.");
Check(!(await controller.Command(LidarCommand.StartMotor)).Success, "Kapcsolat nélkül nem indulhat motor.");
int callbacks = 0;
var ports = await controller.Command(LidarCommand.ListPorts, onCompleted: async result =>
{
    Check(result.Success && result.Ports?.Count == 1, "Hibás felderítési válasz.");
    callbacks++;
    Check((await controller.Command(LidarCommand.GetState)).Success, "A callbackből új parancs indítható.");
});
Check(ports.Success && callbacks == 1, "A sikeres callback egyszer fut.");

var quick = await controller.Command(LidarCommand.QuickSetup);
Check(quick.Success && transport.IsOpen && transport.MotorRunning && transport.ScanMode == LidarScanMode.Normal,
    "QuickSetup nem indította el az összes szükséges lépést.");
Check(controller.State is { ConnectionState: LidarConnectionState.Scanning, OperatingMode: LidarOperatingMode.Normal },
    "QuickSetup állapota hibás.");
Check(!(await controller.Command(LidarCommand.StopMotor)).Success, "Scan alatt nem állhat le közvetlenül a motor.");

// A szűrt esemény akkor is működik, ha nincs egyetlen nyers feliratkozó sem.
using var filteredArrival = new SemaphoreSlim(0);
var filteredEvents = new ConcurrentQueue<LidarPointXYEventArgs>();
EventHandler<LidarPointXYEventArgs> filteredHandler = (sender, e) =>
{
    if (ReferenceEquals(sender, controller))
    {
        filteredEvents.Enqueue(e);
        filteredArrival.Release();
    }
};
controller.FilteredPointReceived += filteredHandler;
transport.Feed(decoded);
Check(await filteredArrival.WaitAsync(TimeSpan.FromSeconds(2)), "Nyers feliratkozó nélkül nincs koordinátás esemény.");
Check(filteredEvents.TryDequeue(out var firstFiltered) && firstFiltered.Point == decoded,
    "A koordinátás esemény adatai vagy a küldő hibás.");
controller.PointFilters.AddFilter(distance);

var events = new ConcurrentQueue<LidarPoint>();
using var arrival = new SemaphoreSlim(0);
controller.PointReceived += (_, _) => throw new InvalidOperationException("Szándékos feliratkozói kivétel.");
controller.PointReceived += (_, e) => { events.Enqueue(e.Point); arrival.Release(); };
transport.Feed(decoded);
Check(await arrival.WaitAsync(TimeSpan.FromSeconds(2)), "Mérés nem érkezett.");
Check(await filteredArrival.WaitAsync(TimeSpan.FromSeconds(2)), "Szűrt mérés nem érkezett.");
Check(events.Count == 1 && controller.State.CollectedPointCount == 0, "A kikapcsolt gyűjtésnek nem szabad mintát tárolnia.");
Check((await controller.Command(LidarCommand.StartDataCollection)).Success, "Nem indult adatgyűjtés.");
transport.Feed(zero);
Check(await arrival.WaitAsync(TimeSpan.FromSeconds(2)), "Nulla távolságú nyers pont nem érkezett meg.");
var collected = await controller.Command(LidarCommand.StopDataCollection);
Check(collected.Points?.Count == 1 && collected.Points[0] == zero
    && !controller.State.IsCollectingData, "Hibás gyűjtött adat.");
transport.Feed(decoded);
Check(await arrival.WaitAsync(TimeSpan.FromSeconds(2)), "A pontesemény nem maradt aktív gyűjtés nélkül.");
Check(await filteredArrival.WaitAsync(TimeSpan.FromSeconds(2)), "Az adatgyűjtéstől független szűrt esemény hiányzik.");
Check(filteredEvents.Count == 2 && filteredEvents.All(e => e.Point.DistanceMillimeters > 0),
    "A nyers nulla távolságú pont szűrés után is megjelent.");
controller.FilteredPointReceived -= filteredHandler;
controller.PointFilters.RemoveFilter(distance);
Check((await controller.Command(LidarCommand.GetCollectedData)).Points?.Count == 1, "A befagyasztott gyűjtés megváltozott.");
Check((await controller.Command(LidarCommand.StopScan)).Success, "Nem állt le a szkennelés.");
Check((await controller.Command(LidarCommand.StartForceScan)).Success && transport.ScanMode == LidarScanMode.Force, "Force scan hiba.");
Check((await controller.Command(LidarCommand.StopScan)).Success, "Force scan leállítása sikertelen.");

// A StartScan a válasz előtti megszakítás után visszaküldi a STOP-ot.
using var cancellation = new CancellationTokenSource();
transport.CancelOnStart = cancellation;
var cancelled = await controller.Command(LidarCommand.StartScan, onCompleted: result =>
{
    Check(result.Cancelled && !result.Success, "Hibás megszakítási eredmény.");
    callbacks++;
    return Task.CompletedTask;
}, cancellationToken: cancellation.Token);
Check(cancelled.Cancelled && callbacks == 2 && transport.ScanMode is null
    && controller.State.ConnectionState == LidarConnectionState.Connected, "A megszakított scan nem takarított.");
transport.CancelOnStart = null;

var invalid = await controller.Command(LidarCommand.StartScan, new Dictionary<LidarCommandArgument, string>
{
    [LidarCommandArgument.ScanMode] = "Express"
});
Check(!invalid.Success, "Nem támogatott scan módot elfogadott.");
Check((await controller.Command(LidarCommand.StartScan)).Success, "Újraindítás hiba.");

transport.FailReading = true;
for (var i = 0; i < 100 && controller.State.ConnectionState != LidarConnectionState.Faulted; i++)
    await Task.Delay(20);
Check(controller.State.ConnectionState == LidarConnectionState.Faulted && !transport.IsOpen,
    "Hibás olvasás után nem záródott a port.");
Check((await controller.Command(LidarCommand.Disconnect)).Success, "A hibás kapcsolat bontása sikertelen.");
transport.FailReading = false;
transport.Devices.Add(transport.Devices[0] with { PortName = "COM8", SerialNumber = "1234" });
var ambiguous = await controller.Command(LidarCommand.QuickSetup);
Check(!ambiguous.Success && ambiguous.Ports?.Count == 2 && !transport.IsOpen, "Több eszköznél választást kell kérni.");
var selected = await controller.Command(LidarCommand.QuickSetup, new Dictionary<LidarCommandArgument, string>
{
    [LidarCommandArgument.PortName] = "COM8"
});
Check(selected.Success && controller.Info?.PortName == "COM8", "A kiválasztott eszköz nem kapcsolódott.");
await controller.DisposeAsync();
Check(controller.State.ConnectionState == LidarConnectionState.Disposed && !transport.IsOpen && !transport.MotorRunning,
    "A felszabadítás nem kapcsolta le a fizikai eszközt.");
Check(!(await controller.Command(LidarCommand.GetState)).Success, "Felszabadított vezérlő parancsot fogadott.");
Console.WriteLine("LiDAR parancs-, állapot-, dekóder- és megszakítási ellenőrzések sikeresek.");

/// <summary>Memóriabeli protokoll-helyettesítő a vezérlési logika hardver nélküli ellenőrzéséhez.</summary>
sealed class FakeTransport : ILidarTransport
{
    private readonly BlockingCollection<LidarPoint> _points = new();
    public List<LidarInfo> Devices { get; } = [new("Teszt LiDAR", "ABCD", "COM7", 1, "1.02", 1)];
    public bool IsOpen { get; private set; }
    public bool MotorRunning { get; private set; }
    public LidarScanMode? ScanMode { get; private set; }
    public CancellationTokenSource? CancelOnStart { get; set; }
    public volatile bool FailReading;

    public IReadOnlyList<LidarInfo> Discover(string? skipPort, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Devices.Where(d => d.PortName != skipPort).ToArray();
    }
    public LidarInfo Open(string portName, string? expectedSerial, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var info = Devices.Single(d => d.PortName == portName && (expectedSerial is null || d.SerialNumber == expectedSerial));
        IsOpen = true;
        return info with { Health = ReadHealth(ct) };
    }
    public LidarHealth ReadHealth(CancellationToken ct) => new(LidarHealthStatus.Good, 0, DateTimeOffset.UtcNow);
    public void SetMotor(bool running) => MotorRunning = running;
    public void StartScan(LidarScanMode mode, CancellationToken ct)
    {
        ScanMode = mode;
        CancelOnStart?.Cancel();
        ct.ThrowIfCancellationRequested();
    }
    public LidarPoint ReadPoint(CancellationToken ct)
    {
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            if (FailReading) throw new IOException("Szimulált portvesztés.");
            if (_points.TryTake(out var p, 20, ct)) return p;
        }
    }
    public void Feed(LidarPoint point) => _points.Add(point);
    public void StopScan() => ScanMode = null;
    public void Close() { IsOpen = false; MotorRunning = false; ScanMode = null; }
}

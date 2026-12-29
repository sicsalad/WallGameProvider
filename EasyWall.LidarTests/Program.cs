using System.Collections.Concurrent;
using EasyWall.Lidar;
using EasyWall.GameHost;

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
var emitted = new List<LidarPointEventArgs>();
var order = new List<string>();
pipeline.FilteredPointReceived += (_, _) => throw new InvalidOperationException("Teszt feliratkozói kivétel.");
pipeline.FilteredPointReceived += (_, e) => emitted.Add(e);
pipeline.Process(pipeline, decoded);
Check(emitted.Count == 1 && emitted[0].Point == decoded
    && Math.Abs(emitted[0].Point.X) < 1e-8 && Math.Abs(emitted[0].Point.Y - 1000) < 1e-8,
    "Hibás XY átalakítás vagy szűrő nélküli esemény.");
var left = decoded with { AngleDegrees = 180 };
var up = decoded with { AngleDegrees = 270 };
Check(Math.Abs(left.X + 1000) < 1e-8 && Math.Abs(left.Y) < 1e-8
    && Math.Abs(up.X) < 1e-8 && Math.Abs(up.Y + 1000) < 1e-8, "Hibás előjel vagy mértékegység.");

LidarPointFilter distance = p => { order.Add("distance"); return p.DistanceMillimeters > 0; };
LidarPointFilter quality = p => { order.Add("quality"); return p.Quality >= 40; };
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

// A számított nyers és a konvertált koordináták függetlenek.
Check(Math.Abs(decoded.ConvertedY - decoded.Y) < 1e-8, "Kezdetben a konvertált és nyers Y eltér.");
var qualityFilter = new LidarQualityFilter { Minimum = 40, Maximum = 50 };
var orientation = new LidarOrientationFilter { ReverseAngle = true, AngleOffset = 90, OffsetX = 100, OffsetY = 200 };
var transformed = decoded;
Check(qualityFilter.Accept(ref transformed) && orientation.Accept(ref transformed)
    && transformed.SameMeasurement(decoded) && Math.Abs(transformed.ConvertedX - 1100) < 1e-7
    && Math.Abs(transformed.ConvertedY - 200) < 1e-7, "Orientáció vagy nyers pontmegőrzés hiba.");
var threshold = new LidarThresholdFilter { Margin = 100 };
threshold.SetStatus(LidarThresholdStatus.Collect);
var background = decoded with { AngleDegrees = 12.9f, DistanceMillimeters = 1000 };
threshold.Accept(ref background);
var closer = background with { DistanceMillimeters = 900 };
threshold.Accept(ref closer);
Check(threshold.Distances[12] == 900 && threshold.Distances[13] is null, "Threshold minimum / szögrekesz hiba.");
threshold.SetStatus(LidarThresholdStatus.Stable);
var foreground = background with { DistanceMillimeters = 800 };
Check(threshold.Accept(ref foreground) && threshold.Distances[12] == 900, "Stable nem szűrhet és nem tanulhat.");
threshold.SetStatus(LidarThresholdStatus.Active);
Check(!threshold.Accept(ref foreground), "A Threshold határérték egyenlősége nem elfogadott.");
foreground = foreground with { DistanceMillimeters = 799 };
Check(threshold.Accept(ref foreground), "A háttér előtti pont kiesett.");
var unknown = foreground with { AngleDegrees = 14 };
Check(threshold.Accept(ref unknown) && threshold.Distances[14] == 900 && threshold.Interpolated[14],
    "Egyetlen mért referencia esetén a hiányzó rekeszek ugyanazt a távolságot kapják.");
threshold.SetStatus(LidarThresholdStatus.Empty);
Check(threshold.Distances.All(x => x is null) && threshold.Interpolated.All(x => !x), "Empty nem törölte a tanulást.");

// Körkörös interpoláció valódi mérések között, a 359°–0° átmenettel együtt.
var circularThreshold = new LidarThresholdFilter { Margin = 100 };
bool noReferenceRejected = false;
try { circularThreshold.SetStatus(LidarThresholdStatus.Active); }
catch (ArgumentException) { noReferenceRejected = true; }
Check(noReferenceRejected && circularThreshold.Status == LidarThresholdStatus.Empty,
    "Mért háttér nélkül nem szabad Active-ra váltani.");
circularThreshold.SetStatus(LidarThresholdStatus.Collect);
foreach (var (angle, distanceMm) in new (int, int)[] { (358, 1000), (2, 1200), (6, 1600), (180, 2000) })
{
    var sample = decoded with { AngleDegrees = angle, DistanceMillimeters = distanceMm };
    circularThreshold.Accept(ref sample);
}
circularThreshold.SetStatus(LidarThresholdStatus.Stable);
Check(circularThreshold.Distances[0] is null, "Stable még nem pótolhatja a hiányzó rekeszeket.");
circularThreshold.SetStatus(LidarThresholdStatus.Active);
Check(circularThreshold.Distances.All(d => d.HasValue)
    && circularThreshold.Distances[359] == 1050 && circularThreshold.Distances[0] == 1100
    && circularThreshold.Distances[1] == 1150 && circularThreshold.Distances[3] == 1300
    && circularThreshold.Distances[4] == 1400 && circularThreshold.Distances[5] == 1500
    && circularThreshold.Distances[358] == 1000 && circularThreshold.Distances[2] == 1200
    && circularThreshold.Distances[6] == 1600 && circularThreshold.Distances[180] == 2000
    && circularThreshold.Interpolated.Count(x => x) == 356,
    "A körkörös interpoláció vagy a mért referencia megőrzése hibás.");
var estimatedForeground = decoded with { AngleDegrees = 0, DistanceMillimeters = 999 };
Check(circularThreshold.Accept(ref estimatedForeground), "A pótolt háttér előtti pontot tovább kell engedni.");
estimatedForeground = estimatedForeground with { DistanceMillimeters = 1000 };
Check(!circularThreshold.Accept(ref estimatedForeground), "A pótolt határ mínusz margin egyenlősége nem elfogadott.");

// JSON roundtrip és régi (még hiányos Active) JSON betöltése.
var circularProfile = new LidarConfig { Name = "Interpoláció", Filters = [circularThreshold] };
var restoredCircular = (LidarThresholdFilter)LidarConfig.FromJson(circularProfile.ToJson()).Filters[0];
Check(restoredCircular.Distances.SequenceEqual(circularThreshold.Distances)
    && restoredCircular.Interpolated.SequenceEqual(circularThreshold.Interpolated),
    "A kiszámított háttér és eredetének jelölése nem maradt meg a JSON-ban.");
const string oldActiveJson = """{"Filters":[{"type":"threshold","Status":"Active","Margin":100,"Distances":DISTANCES}]}""";
string distancesJson = System.Text.Json.JsonSerializer.Serialize(
    Enumerable.Range(0, 360).Select(i => i == 358 ? (int?)1000 : i == 2 ? (int?)1200 : null).ToArray());
var restoredOld = (LidarThresholdFilter)LidarConfig.FromJson(oldActiveJson.Replace("DISTANCES", distancesJson)).Filters[0];
Check(restoredOld.Distances[0] == 1100 && restoredOld.Interpolated[0], "Régi Active JSON hiányzó rekeszeit is pótolni kell.");
restoredCircular.SetStatus(LidarThresholdStatus.Collect);
Check(restoredCircular.Distances.Count(x => x.HasValue) == 4 && restoredCircular.Interpolated.All(x => !x),
    "Újratanuláskor a becsült és a mért referencia elkülönítése hibás.");
var remeasurement = decoded with { AngleDegrees = 0, DistanceMillimeters = 1300 };
restoredCircular.Accept(ref remeasurement);
restoredCircular.SetStatus(LidarThresholdStatus.Active);
Check(restoredCircular.Distances[0] == 1300 && !restoredCircular.Interpolated[0],
    "A valódi új mérés nem írhatatlan a korábbi becslés miatt.");

var converter = new LidarConverterFilter { RefX1 = 0, RefX2 = 2000, RefY1 = 0, RefY2 = 4000 };
void FeedReference(LidarConverterStatus mode, double x, double y)
{
    converter.SetStatus(mode);
    var p = decoded.WithConverted(x, y);
    Check(converter.Accept(ref p) && p.ConvertedX == x && p.ConvertedY == y, "Get mód nem változtathat a ponton.");
}
for (int i = 0; i < 1002; i++) FeedReference(LidarConverterStatus.GetX1, 101, 0);
FeedReference(LidarConverterStatus.GetX1, 750, 0);
FeedReference(LidarConverterStatus.GetX2, 1101, 0);
FeedReference(LidarConverterStatus.GetY1, 0, -199);
FeedReference(LidarConverterStatus.GetY2, 0, 1801);
converter.SetStatus(LidarConverterStatus.Stable);
Check(converter.CountX1 == 1003 && converter.SamplesX1.Count == 1000
    && converter.LearnedX1 == 101 && converter.LearnedY1 == -199, "Converter hisztogram vagy gördülő puffer hiba.");
converter.SetStatus(LidarConverterStatus.Active);
var middle = decoded.WithConverted(601, 801);
Check(converter.Accept(ref middle) && Math.Abs(middle.ConvertedX - 1000) < 1e-8 && Math.Abs(middle.ConvertedY - 2000) < 1e-8
    && middle.SameMeasurement(decoded), "Converter lineáris átszámítás hiba.");

var cut = new LidarCutCountFilter();
var t0 = DateTimeOffset.UtcNow;
var hit = (decoded with { Timestamp = t0 }).WithConverted(100, 100);
Check(cut.Accept(ref hit), "Az első találatnak át kell jutnia.");
var near = (decoded with { Timestamp = t0.AddMilliseconds(500) }).WithConverted(150, 100);
Check(!cut.Accept(ref near), "Ismételt közeli találat túl korán átjutott.");
var later = near with { Timestamp = t0.AddSeconds(1) };
Check(cut.Accept(ref later) && later.ConvertedX == 150, "A tiltási idő végén az eredeti converted koordinátát kell továbbítani.");
var distant = near.WithConverted(500, 500);
Check(cut.Accept(ref distant), "Távoli találat nem juthat ugyanabba a tiltási csoportba.");

// A láncon végighaladó transzformáció komponálódik, és az átrendezés megtartja a szűrőpéldányokat.
var compose = new LidarPointFilterPipeline();
compose.SetFilters([orientation, converter]);
Check(compose.MoveFilter(0, 1) && ReferenceEquals(compose.Filters[1], orientation), "Szűrősorrend áthelyezése hibás.");
LidarPoint? composition = null;
compose.FilteredPointReceived += (_, e) => composition = e.Point;
compose.Process(compose, decoded.WithConverted(601, 801));
Check(composition is LidarPoint composed && composed.SameMeasurement(decoded)
    && Math.Abs(composed.ConvertedX - 2100) < 1e-7 && Math.Abs(composed.ConvertedY - 1200) < 1e-7,
    "A második transzformáció nem az első eredményét kapta, vagy az eredeti mérés megváltozott.");

// Window: a megelőző transzformáció után kapott ConvertedX/Y alapján szűr, a koordinátákat nem változtatja.
var windowFilter = new LidarWindowFilter();
Check(windowFilter.MinimumX == 100 && windowFilter.MaximumX == 8000 &&
    windowFilter.MinimumY == 100 && windowFilter.MaximumY == 8000, "Window alapértelmezés hiba.");
foreach (var (x, y, expected) in new (double, double, bool)[]
{
    (100, 100, true), (8000, 8000, true), (100, 8000, true), (8000, 100, true),
    (99.9, 500, false), (8000.1, 500, false), (500, 99.9, false), (500, 8000.1, false),
    (double.NaN, 500, false), (500, double.PositiveInfinity, false)
})
{
    var p = decoded.WithConverted(x, y);
    var originalPoint = p;
    Check(windowFilter.Accept(ref p) == expected && p == originalPoint, "Window határ vagy koordinátamegőrzés hiba.");
}
var signedWindow = new LidarWindowFilter { MinimumX = -12000, MaximumX = -100, MinimumY = -300, MaximumY = 12000 };
signedWindow.Validate();
var negativePoint = decoded.WithConverted(-12000, 12000);
Check(signedWindow.Accept(ref negativePoint), "Window: az előjeles tartomány szélei érvényesek.");
var invalidWindow = new LidarWindowFilter { MinimumX = 9000, MaximumX = 8000 };
bool rejectedWindow = false;
try { invalidWindow.Validate(); } catch (ArgumentException) { rejectedWindow = true; }
Check(rejectedWindow, "Window: fordított intervallum nem megengedett.");
invalidWindow = new LidarWindowFilter { MaximumY = 12001 };
rejectedWindow = false;
try { invalidWindow.Validate(); } catch (ArgumentException) { rejectedWindow = true; }
Check(rejectedWindow, "Window: a 12000 mm-es korláton kívüli beállítást el kell utasítani.");
var windowPipeline = new LidarPointFilterPipeline();
windowPipeline.SetFilters([orientation, windowFilter]);
int windowEvents = 0;
LidarPoint? acceptedWindowPoint = null;
windowPipeline.FilteredPointReceived += (_, e) => { windowEvents++; acceptedWindowPoint = e.Point; };
windowPipeline.Process(windowPipeline, decoded); // Nyers X ≈ 0, de orientálva X=1100, Y=200.
Check(windowEvents == 1 && acceptedWindowPoint is LidarPoint wp
    && Math.Abs(wp.ConvertedX - 1100) < 1e-7 && Math.Abs(wp.ConvertedY - 200) < 1e-7,
    "Window nem az előző szűrő converted koordinátáját vizsgálta vagy módosította a pontot.");
windowPipeline.Process(windowPipeline, decoded.WithConverted(0, -1000)); // Orientálva X=-900.
Check(windowEvents == 1, "Window-on kívül eső pont eseményt váltott ki.");

threshold.SetStatus(LidarThresholdStatus.Collect);
threshold.Accept(ref background);
threshold.SetStatus(LidarThresholdStatus.Active);
var profile = new LidarConfig
{
    Name = "Teszt", PortName = "COM7", Device = new("Teszt LiDAR", "ABCD", "COM7", 1, "1.02", 1),
    ScanMode = LidarScanMode.Force, StartDataCollection = true, Zoom = 2, PanX = 200, PanY = -300,
    Filters = [qualityFilter, threshold, orientation, converter, signedWindow, cut]
};
var roundtrip = LidarConfig.FromJson(profile.ToJson());
Check(roundtrip.Filters.Count == 6 && roundtrip.Filters[1] is LidarThresholdFilter { Status: LidarThresholdStatus.Active } rt
    && rt.Distances[12] == 1000 && roundtrip.Filters[3] is LidarConverterFilter rc && rc.LearnedX1 == 101
    && rc.SamplesX1.Count == 1000
    && roundtrip.Filters[4] is LidarWindowFilter { MinimumX: -12000, MaximumX: -100, MinimumY: -300, MaximumY: 12000 }
    && roundtrip.ScanMode == LidarScanMode.Force && roundtrip.PanY == -300,
    "A JSON nem őrzi meg a konfigurációt, a tanult értékeket vagy a sorrendet.");
string temp = Path.Combine(Path.GetTempPath(), "EasyWallLidarTests-" + Guid.NewGuid().ToString("N"));
try
{
    var store = new LidarConfigStore(temp);
    store.Save(profile);
    profile.Name = "Másik";
    store.Save(profile);
    Check(new LidarConfigStore(temp).LoadLast()?.Name == "Másik"
        && store.ListNames().Count == 2 && store.Load("Teszt").Name == "Teszt", "A profilmentés/nevezés/újraindítás hibás.");
}
finally { if (Directory.Exists(temp)) Directory.Delete(temp, true); }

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
var filteredEvents = new ConcurrentQueue<LidarPointEventArgs>();
EventHandler<LidarPointEventArgs> filteredHandler = (sender, e) =>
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
// Konfiguráció betöltése már csatlakozott állapotból: régi eszköz bontása, pontos eszközazonosítás, új scan és filterek.
var wrongDevice = roundtrip.Snapshot();
wrongDevice.PortName = "COM8"; // itt más sorozatszámú fizikai eszköz válaszol
var mismatch = await controller.ApplyConfigAsync(wrongDevice);
Check(mismatch.Any(r => !r.Success) && !transport.IsOpen && !transport.MotorRunning,
    "A konfiguráció nem indíthat el eltérő sorozatszámú eszközt.");
var apply = await controller.ApplyConfigAsync(roundtrip);
Check(apply.All(r => r.Success) && controller.Info?.PortName == "COM7"
    && controller.State.ScanMode == LidarScanMode.Force && controller.State.IsCollectingData
    && controller.PointFilters.Filters.Count == 6, "Automatikus profilbetöltés/újraindítás hibás.");
var empty = await controller.ApplyConfigAsync(new LidarConfig());
Check(empty.All(r => r.Success) && !transport.IsOpen && controller.Info is null
    && controller.PointFilters.Filters.Count == 0 && controller.State.CollectedPointCount == 0,
    "Az üres profil nem törölte a munkamenetet.");
await controller.DisposeAsync();
Check(controller.State.ConnectionState == LidarConnectionState.Disposed && !transport.IsOpen && !transport.MotorRunning,
    "A felszabadítás nem kapcsolta le a fizikai eszközt.");
Check(!(await controller.Command(LidarCommand.GetState)).Success, "Felszabadított vezérlő parancsot fogadott.");
Console.WriteLine("LiDAR parancs-, állapot-, dekóder- és megszakítási ellenőrzések sikeresek.");

// Mediános tanulás: rövid közeli zavar ne kerülhessen a végleges háttérbe.
// A folyó tanulás JSON-ból folytatható; az egy-két mintás rekesz csak interpoláció.
var median = new LidarThresholdFilter { LearningMode = LidarThresholdLearningMode.Median, Margin = 40, MinimumDistanceMm = 150 };
median.SetStatus(LidarThresholdStatus.Collect);
foreach (float mm in new[] { 200f, 950f, 1000f })
{
    var sample = decoded with { AngleDegrees = 359.2f, DistanceMillimeters = mm };
    Check(median.Accept(ref sample), "Collect nem adta tovább a pontot.");
}
median = (LidarThresholdFilter)LidarConfig.FromJson(new LidarConfig { Filters = [median] }.ToJson()).Filters[0];
foreach (float mm in new[] { 1050f, 1100f, 1150f })
{
    var sample = decoded with { AngleDegrees = 1.2f, DistanceMillimeters = mm };
    median.Accept(ref sample);
}
var single = decoded with { AngleDegrees = 0.1f, DistanceMillimeters = 100 };
median.Accept(ref single);
Check(median.LearningAngleCount == 2, "A medián fedettségébe egyetlen minta nem számíthat bele.");
median.SetStatus(LidarThresholdStatus.Stable);
Check(median.Distances[359] == 950 && median.Distances[1] == 1100 && median.Distances[0] is null,
    "Hibás medián vagy elégtelen minták elfogadása.");
median.SetStatus(LidarThresholdStatus.Active);
Check(median.Distances[0] == 1025 && median.Interpolated[0] && median.MeasuredAngleCount == 2,
    "Hibás körkörös mediáninterpoláció.");
var medianNear = decoded with { AngleDegrees = 0, DistanceMillimeters = 149 };
Check(!median.Accept(ref medianNear), "A túl közeli mérés nem mehet tovább.");
medianNear = medianNear with { DistanceMillimeters = 150 };
Check(median.Accept(ref medianNear), "A minimum távolságon álló előtérpont elfogadható.");

// Megfigyelt lefedettség: kis rés becsülhető, nagy rés nem válhat fiktív közeli fallá.
var observed=new LidarThresholdFilter { UseObservedCoverage=true, LearningMode=LidarThresholdLearningMode.LowerPercentile,
    Margin=44, MinimumDistanceMm=15 };
observed.RestartLearning();
void ObserveBackground(float a,float d,int count=3)
{
    for(int i=0;i<count;i++)
    {
        var p=decoded with { AngleDegrees=a,DistanceMillimeters=d };
        observed.Accept(ref p);
    }
}
ObserveBackground(10,1000);
ObserveBackground(12,1040);
ObserveBackground(100,0);
ObserveBackground(180,4000);
ObserveBackground(250,1100);
ObserveBackground(252,3800); // mélységi törésnél még rövid rés sem becsülhető
observed.SetStatus(LidarThresholdStatus.Active);
Check(observed.Distances[11]==1020 && observed.Interpolated[11]
    && observed.Distances[60] is null && observed.Distances[251] is null
    && observed.Distances[100] is null && observed.OpenAngles[100]
    && observed.CoveredAngleCount==6 && observed.MeasuredAngleCount==5,
    "A mért, nyitott, rövid interpolált és ismeretlen háttérszektorok különbözzenek.");
var farNew=decoded with { AngleDegrees=100,DistanceMillimeters=2800 };
Check(observed.Accept(ref farNew),"Igazoltan nyitott irányban a távoli új pozitív találatot át kell engedni.");
var farWall=decoded with { AngleDegrees=180,DistanceMillimeters=3500 };
Check(observed.Accept(ref farWall),"A mért távoli háttér előtti pont kiesett.");
var unknownDirection=farNew with { AngleDegrees=60 };
Check(!observed.Accept(ref unknownDirection),"Nem megfigyelt szög nem válhat automatikusan találattá.");
var noReturn=farNew with { DistanceMillimeters=0 };
var nearSensor=farNew with { DistanceMillimeters=10 };
Check(!observed.Accept(ref noReturn) && !observed.Accept(ref nearSensor),"A nyitott irány sem engedhet 0 mm-es vagy túl közeli pontot.");
var savedObserved=(LidarThresholdFilter)LidarConfig.FromJson(new LidarConfig { Filters=[observed] }.ToJson()).Filters[0];
Check(savedObserved.UseObservedCoverage && savedObserved.OpenAngles[100] && savedObserved.Distances[60] is null
    && savedObserved.Interpolated[11] && savedObserved.Accept(ref farNew),"A megfigyelt háttér állapotai nem maradtak meg a JSON-ban.");
observed.RestartLearning();
for(int i=0;i<20;i++) ObserveBackground(10,1000+5*i,1);
observed.SetStatus(LidarThresholdStatus.Active);
Check(observed.Distances[10]==1005,"Az alsó percentilis rossz háttérreferenciát tanult.");
var stationaryWall=decoded with { AngleDegrees=10,DistanceMillimeters=1000 };
Check(!observed.Accept(ref stationaryWall),"A háttér természetes ingadozása nem válhat hamis találattá.");
observed.RestartLearning(); ObserveBackground(90,0);
observed.SetStatus(LidarThresholdStatus.Active);
Check(observed.CoveredAngleCount==1 && observed.MeasuredAngleCount==0 && observed.OpenAngles[90],
    "Csak 0 mm-es megfigyelésekkel is létrehozható nyitott háttér.");
observed.SetStatus(LidarThresholdStatus.Empty);
Check(observed.OpenAngles.All(x=>!x) && observed.NoReturnSamples.All(x=>x==0),
    "Empty nem törölte a nyitott háttér irányait.");

// Friss Threshold tanulás törli a korábbi, túl közeli minimumot.
var relearn = new LidarThresholdFilter { Margin=44, MinimumDistanceMm=15 };
relearn.RestartLearning();
var close = decoded with { AngleDegrees=270, DistanceMillimeters=200 };
relearn.Accept(ref close);
relearn.SetStatus(LidarThresholdStatus.Active);
relearn.RestartLearning();
Check(relearn.Status==LidarThresholdStatus.Collect && relearn.Distances.All(x=>x is null), "A régi háttér nem törlődött.");
var far = close with { DistanceMillimeters=2000 };
relearn.Accept(ref far);
relearn.SetStatus(LidarThresholdStatus.Active);
Check(relearn.Distances[270]==2000 && relearn.MeasuredAngleCount==1, "A távolabbi háttér újratanítása hibás.");
relearn.SetReference(90,1000);
Check(relearn.Distances[180]==1500 && relearn.Interpolated[180], "Kézi háttérreferencia interpolációja hibás.");
relearn.SetReference(90,null);
Check(relearn.Distances[90]==2000 && relearn.Interpolated[90], "A törölt horgony nem lett újrainterpolálva.");

// Lánccsere közben a korábbi pillanatkép eseménye nem jelenhet meg.
var stalePipeline=new LidarPointFilterPipeline();
int staleHits=0;
stalePipeline.FilteredPointReceived+=(_,_)=>staleHits++;
stalePipeline.AddFilter(_=> { stalePipeline.ClearFilters(); return true; });
stalePipeline.Process(stalePipeline,decoded);
Check(staleHits==0,"A lecserélt láncból régi találat érkezett.");
stalePipeline.Process(stalePipeline,decoded);
Check(staleHits==1,"Az üres lánc nem engedte át a pontot.");

// A játékhost ugyanazt a mérési láncot használja, második COM-kapcsolat nélkül.
var sharedTransport = new FakeTransport();
await using var shared = new LidarController(sharedTransport);
Check((await shared.Command(LidarCommand.QuickSetup)).Success, "Közös kapcsolat nem indult.");
var diagnosticFilter = new LidarQualityFilter { Minimum = 10 };
shared.PointFilters.AddFilter(diagnosticFilter);
await using (var host = new GameHostLidarSource(shared, sharedTransport.Devices[0]))
{
    await host.ConnectAsync();
    Check(sharedTransport.OpenCount == 1, "A játékhost második COM-kapcsolatot nyitott.");
    var hits = new List<LidarForegroundEventArgs>();
    host.DeviationDetected += (_, e) => hits.Add(e);
    var raw = decoded with { AngleDegrees = 0, DistanceMillimeters = 500, Timestamp = DateTimeOffset.UtcNow };
    Check(shared.PointFilters.Filters.Count == 1 && !host.HasThreshold, "A felhasználó láncát felülírtuk.");
    shared.PointFilters.Process(shared, raw);
    Check(hits.Count==1, "Rejtett háttérszűrő blokkolta a felhasználó láncát.");
    hits.Clear();
    host.ResetLegacyFilters();
    Check(host.MinimumDistanceMm==15 && host.DeviationThresholdMm==44, "Hibás host alapértékek.");
    Check(shared.PointFilters.Filters[0] is LidarQualityFilter && shared.PointFilters.Filters[1] is LidarOrientationFilter
        && shared.PointFilters.Filters[2] is LidarThresholdFilter,"Az alapértelmezett szűrősorrend hibás.");
    ((LidarQualityFilter)shared.PointFilters.Filters[0]).Minimum=10;
    var emptyConfig = host.CaptureConfig();
    host.StartLearning();
    shared.PointFilters.Process(shared, raw);
    Check(hits.Count==0 && host.IsLearning, "Tanulás közben nem lehet játékhost-találat.");
    host.RestoreConfig(emptyConfig);
    Check(!host.IsLearning && !host.HasActiveBackground, "Megszakított első kalibráció üres háttérrel nem állt helyre.");
    var references = Enumerable.Repeat<float?>(2000f, 360).ToArray();
    host.LoadLearnedDistances(references);
    host.SetBoxLimits(-1000, 1000, 1000, -1000);
    host.SetOrientation(90, true, false);
    shared.PointFilters.Process(shared, raw);
    Check(hits.Count == 1 && Math.Abs(hits[0].Point.ConvertedX) < 1e-8
        && Math.Abs(hits[0].Point.ConvertedY - 500) < 1e-8, "A játékhost orientált koordinátája hibás.");
    shared.PointFilters.Process(shared, raw with { DistanceMillimeters = 990 });
    shared.PointFilters.Process(shared, raw with { DistanceMillimeters = 1100 });
    shared.PointFilters.Process(shared, raw with { DistanceMillimeters = 10 });
    shared.PointFilters.Process(shared, raw with { Quality = 0 });
    Check(hits.Count == 2, "A Window, minimum, Quality vagy a rejtett második margin hibás.");
    var savedConfig = host.CaptureConfig();
    var activeWindow=shared.PointFilters.Filters.OfType<LidarWindowFilter>().Single();
    var draft=(LidarWindowFilter)activeWindow.Snapshot();
    draft.MaximumY=400;
    Check(shared.PointFilters.ReplaceFilter(activeWindow,draft), "A host élő Window-szűrője nem módosítható.");
    shared.PointFilters.Process(shared,raw);
    Check(hits.Count==2 && host.GetBoxLimits().Top==400,"A szerkesztett szűrő nem érvényesült.");
    Check(shared.PointFilters.RemoveFilter(draft), "Az aktív Window nem törölhető.");
    shared.PointFilters.Process(shared,raw with { DistanceMillimeters=1955 });
    shared.PointFilters.Process(shared,raw with { DistanceMillimeters=1956 });
    Check(hits.Count==3,"A Threshold margin nem pontosan egyszer érvényesül.");
    Check(shared.PointFilters.RemoveFilter(shared.PointFilters.Filters.OfType<LidarThresholdFilter>().Single()), "Az aktív Threshold nem törölhető.");
    shared.PointFilters.Process(shared,raw with { DistanceMillimeters=3000 });
    Check(hits.Count==4 && !host.HasThreshold,"A megszüntetett Threshold még szűr.");
    shared.PointFilters.ClearFilters();
    var noFilters=host.CaptureConfig();
    host.RestoreConfig(savedConfig);
    shared.PointFilters.Process(shared,raw);
    Check(hits.Count==5 && host.HasActiveBackground && sharedTransport.OpenCount==1,"A profil visszatöltése hibás.");
    host.StartLearning();
    host.RestoreConfig(savedConfig);
    Check(!host.IsLearning && host.GetBoxLimits().Top==1000,"A kalibráció megszakítása nem állítja vissza a láncot.");
    host.RestoreConfig(noFilters);
    Check(shared.PointFilters.Filters.Count==0,"A mentett üres láncot felülírtuk.");
    shared.PointFilters.SetFilters([new LidarCutCountFilter(),new LidarQualityFilter(),new LidarConverterFilter(),new LidarQualityFilter()]);
    var ordered=host.CaptureConfig();
    host.RestoreConfig(ordered);
    Check(shared.PointFilters.Filters.Select(f=>f.GetType()).SequenceEqual(new[] {typeof(LidarCutCountFilter),typeof(LidarQualityFilter),typeof(LidarConverterFilter),typeof(LidarQualityFilter)}),
        "A tetszőleges, ismételt szűrők sorrendje nem maradt meg.");
}
Check(!sharedTransport.IsOpen && ReferenceEquals(shared.PointFilters.Filters.Single(), diagnosticFilter),
    "A host elengedése nem állította helyre a diagnosztikai láncot.");
Console.WriteLine("Élő szűrőszerkesztés, újratanítás, visszatöltés és közös COM-kapcsolat ellenőrizve.");

// A szonár a valódi köztes pontot kapja, még akkor is, ha a Window elutasítja.
var sonarPipeline = new LidarPointFilterPipeline();
var sonarQuality=new LidarQualityFilter();
var sonarOrientation=new LidarOrientationFilter { AngleOffset=90, OffsetX=200 };
var sonarWindow=new LidarWindowFilter { MinimumX=0, MaximumX=100, MinimumY=0, MaximumY=2000 };
sonarPipeline.SetFilters([sonarQuality,sonarOrientation,sonarWindow]);
var stageEvents = new List<(ILidarPointFilter[] Chain,int Stage,LidarPoint Point)>();
int sonarFinal=0;
Action<ILidarPointFilter[],int,LidarPoint> trace=(chain,stage,point)=>stageEvents.Add((chain,stage,point));
Action<ILidarPointFilter[],int,LidarPoint> brokenTrace=(_,_,_)=>throw new InvalidOperationException("diagnosztikai hiba");
sonarPipeline.StagePointReceived+=brokenTrace;
sonarPipeline.StagePointReceived+=trace;
sonarPipeline.FilteredPointReceived+=(_,_)=>sonarFinal++;
var sonarPoint=decoded with { AngleDegrees=0, DistanceMillimeters=1000 };
sonarPipeline.Process(sonarPipeline,sonarPoint);
Check(stageEvents.Count==2 && stageEvents[0].Stage==0 && stageEvents[1].Stage==1 && sonarFinal==0,
    "A korábbi réteg eltűnt, vagy az elutasított Window még továbbította a pontot.");
Check(Math.Abs(stageEvents[0].Point.ConvertedX-1000)<1e-7 && Math.Abs(stageEvents[0].Point.ConvertedY)<1e-7
    && Math.Abs(stageEvents[1].Point.ConvertedX-200)<1e-7 && Math.Abs(stageEvents[1].Point.ConvertedY-1000)<1e-7
    && stageEvents.All(e=>e.Point.SameMeasurement(sonarPoint)),
    "A szonár nem a szűrő utáni, változatlan nyers mérésű koordinátát kapta.");
sonarWindow.MaximumX=300;
stageEvents.Clear();
sonarPipeline.Process(sonarPipeline,sonarPoint);
Check(stageEvents.Count==3 && sonarFinal==1 && stageEvents[2].Stage==2, "A végső szűrő rétege hiányzik.");
sonarPipeline.StagePointReceived-=trace;
sonarPipeline.StagePointReceived-=brokenTrace;
stageEvents.Clear();
sonarPipeline.Process(sonarPipeline,sonarPoint);
Check(stageEvents.Count==0 && sonarFinal==2,"A diagnosztikai leiratkozás nem szüntette meg a köztes eseményt.");

// Fordulathatárok, kapacitás, teljesen üres fordulat, és lánccsere azonos szűrőtípusok esetén is.
var sweepBuffer=new LidarFilterSweepBuffer(2);
var sonarChain=sonarPipeline.CurrentSnapshot;
sweepBuffer.BeginPoint(sonarChain,false);
Check(sweepBuffer.Append(sonarChain,0,sonarPoint) &&
      sweepBuffer.Append(sonarChain,0,sonarPoint) &&
      !sweepBuffer.Append(sonarChain,0,sonarPoint),"A szűrőréteg fordulatonkénti kapacitása hibás.");
Check(sweepBuffer.Append(sonarChain,1,sonarPoint.WithConverted(200,1000)) &&
    sweepBuffer.Read(sonarChain,2).Current.Length==0,"A különálló köztes pufferek összekeveredtek.");
sweepBuffer.BeginPoint(sonarChain,true);
Check(sweepBuffer.Read(sonarChain,0).Previous.Length==2 && sweepBuffer.Read(sonarChain,1).Previous.Length==1
    && sweepBuffer.Read(sonarChain,0).Current.Length==0,"A nyers fordulathatár nem vitte át a köztes pontokat.");
sweepBuffer.BeginPoint(sonarChain,true);
Check(sweepBuffer.Read(sonarChain,0).Previous.Length==0,"Üres fordulatnál régi találatok maradtak a szonáron.");
sonarPipeline.MoveFilter(0,1);
var reorderedSonarChain=sonarPipeline.CurrentSnapshot;
sweepBuffer.BeginPoint(reorderedSonarChain,false);
Check(!sweepBuffer.Append(sonarChain,0,sonarPoint) && sweepBuffer.Read(reorderedSonarChain,0).Current.Length==0,
    "A régi szűrősorrendből származó mérés az új rétegbe került.");

// A szín és láthatóság a konkrét példányhoz kötődik, menthető és nem módosítja a szűrést.
var colorA=new LidarQualityFilter();
var colorB=new LidarQualityFilter();
var colorWindow=new LidarWindowFilter();
ILidarPointFilter[] colorChain=[colorA,colorB,colorWindow];
LidarSonarPresentation.EnsureColors(colorChain);
Check(colorA.SonarColor!=colorB.SonarColor && colorB.SonarColor!=colorWindow.SonarColor &&
      colorA.SonarColor!=colorWindow.SonarColor, "Azonos típusú szűrőknek automatikusan külön szín kell.");
Check(!LidarSonarPresentation.IsVisible(colorA,0,3) && LidarSonarPresentation.IsVisible(colorWindow,2,3),
    "Alapértelmezésben csak az utolsó szűrő legyen látható.");
colorA.SonarColor="#123456";
colorA.ShowSonarPoints=true;
colorWindow.ShowSonarPoints=false;
colorWindow.ShowSonarBounds=true;
LidarSonarPresentation.EnsureColors([colorWindow,colorA,colorB]);
Check(colorA.SonarColor=="#123456" && LidarSonarPresentation.IsVisible(colorA,1,3)
    && !LidarSonarPresentation.IsVisible(colorWindow,0,3) && LidarSonarPresentation.IsVisible(colorB,2,3),
    "A kézi szín/kapcsoló vagy az automatikus utolsó réteg nem követi a sorrendet.");
var sonarProfile=LidarConfig.FromJson(new LidarConfig { Filters=[colorWindow,colorA,colorB] }.ToJson());
Check(sonarProfile.Filters[0] is LidarWindowFilter { ShowSonarBounds:true, ShowSonarPoints:false }
    && sonarProfile.Filters[1].SonarColor=="#123456" && sonarProfile.Filters[1].ShowSonarPoints==true
    && sonarProfile.Filters[2].ShowSonarPoints is null,
    "A rétegenkénti megjelenítés nem maradt meg a JSON-ban.");
var oldSonarProfile=LidarConfig.FromJson("""{"ShowFiltered":true,"ShowConverted":false,"Filters":[{"type":"quality"},{"type":"window"}]}""");
Check(!LidarSonarPresentation.IsVisible(oldSonarProfile.Filters[0],0,2)
    && LidarSonarPresentation.IsVisible(oldSonarProfile.Filters[1],1,2)
    && oldSonarProfile.Filters[1] is LidarWindowFilter { ShowSonarBounds:false },
    "A régi profil nem az új automatikus alapértelmezéssel töltődött be.");
Console.WriteLine("Szonár: köztes szűrőeredmények, fordulathatárok, sorrend és példányonkénti JSON megjelenítés ellenőrizve.");

// A varázsló és a kézi setup azonos ötpontos leképezést használ, pixel és mm külön csatornán.
static CalibrationMeasurement Reference(int n,double x,double y,double sx,double sy) =>
    new(n,sx,sy,(float)((Math.Atan2(y,x)*180/Math.PI+360)%360),(float)Math.Sqrt(x*x+y*y),20);
CalibrationMeasurement[] calibrationPoints=[
    Reference(1,100,100,0,0),Reference(2,1100,100,1000,0),
    Reference(3,1100,600,1000,500),Reference(4,100,600,0,500),Reference(5,600,350,500,250)];
// The same screen-labelled rectangle can be translated, rotated or mirrored around the scanner.
foreach(var pose in new[]{(Angle:0d,Mirror:false,X:100d,Y:100d),(Angle:Math.PI/2,Mirror:false,X:-2000d,Y:300d),
    (Angle:Math.PI,Mirror:false,X:1500d,Y:-200d),(Angle:-Math.PI/2,Mirror:true,X:-300d,Y:-1700d),
    (Angle:0d,Mirror:true,X:100d,Y:1600d)})
{
    CalibrationMeasurement Pose(int n,double x,double y,double sx,double sy)
    {
        if(pose.Mirror) y=-y;
        return Reference(n,pose.X+x*Math.Cos(pose.Angle)-y*Math.Sin(pose.Angle),
            pose.Y+x*Math.Sin(pose.Angle)+y*Math.Cos(pose.Angle),sx,sy);
    }
    CalibrationMeasurement[] refs=[Pose(1,0,0,0,0),Pose(2,1000,0,1000,0),
        Pose(3,1000,500,1000,500),Pose(4,0,500,0,500),Pose(5,500,250,500,250)];
    var inferred=LidarOrientationFilter.Infer(refs);
    Check(inferred is not null,"Az automatikus tájolás nem számítható.");
    (double X,double Y) OrientPoint(CalibrationMeasurement m)
    {
        var rad=m.Angle*Math.PI/180;
        return inferred!.Transform(m.Distance*Math.Cos(rad),m.Distance*Math.Sin(rad));
    }
    var a=OrientPoint(refs[0]); var b=OrientPoint(refs[1]); var d=OrientPoint(refs[3]);
    Check(Math.Abs(b.X-a.X-1000)<.01 && Math.Abs(b.Y-a.Y)<.01 &&
        Math.Abs(d.X-a.X)<.01 && Math.Abs(d.Y-a.Y-500)<.01,"Forgatott/tükrözött/eltolt tájolás hibás.");
    var map=ProjectionCalibration.TryCreate(refs)?.Transform(refs[4].Angle,refs[4].Distance);
    Check(map is { } q && Math.Abs(q.X-500)<.02 && Math.Abs(q.Y-250)<.02,"A nyers kalibráció hibás a másik oldalról.");
}
var manualPlacement=LidarOrientationFilter.FromPlacement(-.3,1.4,208,true);
Check(manualPlacement.AngleOffset==180 && !manualPlacement.AutoFromCalibration
    && manualPlacement.Transform(0,0)==(0d,0d) && manualPlacement.Transform(1,0)==(-1d,0d)
    && manualPlacement.Transform(0,1)==(0d,1d),"A saroktól eltolt kézi elhelyezés vagy irány hibás.");
var placementCopy=(LidarOrientationFilter)manualPlacement.Snapshot();
Check(placementCopy.PlacementX==-.3 && placementCopy.PlacementY==1.4 && placementCopy.ReverseAngle,
    "A közelítő LiDAR pozíció nem maradt meg a profilban.");
var signedOrientation=new LidarOrientationFilter { OffsetX=-500,OffsetY=-100,MirrorX=true,MirrorY=true };
signedOrientation.Validate();
Check(signedOrientation.Transform(100,200)==(-600d,-300d),"Előjeles eltolás vagy X/Y tükör hibás.");
var calibration=new LidarCalibrationFilter { Points=calibrationPoints, Enabled=true, ReferenceWidth=1000,ReferenceHeight=500,
    DisplayId="teszt",SonarColor="#AABBCC",ShowSonarPoints=true };
calibration.Validate();
var center=calibrationPoints[4];
var calibrationInput=decoded with { AngleDegrees=center.Angle,DistanceMillimeters=center.Distance };
calibrationInput=calibrationInput.WithConverted(123,456);
var mappedPoint=calibrationInput;
Check(calibration.Accept(ref mappedPoint) && mappedPoint.GetScreenXY() is {} mapped
    && Math.Abs(mapped.X-500)<.01 && Math.Abs(mapped.Y-250)<.01
    && mappedPoint.GetConvertedXY()==(123d,456d) && mappedPoint.SameMeasurement(calibrationInput),
    "Az ötpontos szűrő koordinátája vagy mértékegysége hibás.");
var outsideRef=Reference(6,1400,350,1300,250);
var outsidePoint=decoded with { AngleDegrees=outsideRef.Angle,DistanceMillimeters=outsideRef.Distance };
Check(!calibration.Accept(ref outsidePoint),"Kalibrált képen kívüli találat nem juthat tovább.");
var badCalibration=(LidarCalibrationFilter)calibration.Snapshot();
badCalibration.Points=calibrationPoints.Select((p,i)=>i==4?p with { ScreenX=p.ScreenX+250 }:p).ToArray();
Check(!badCalibration.IsReady && !badCalibration.Accept(ref calibrationInput),"Nagy középhibájú kalibráció nem lehet aktív.");
Check(calibration.TryGetScale(2000,1000,out var scaleX,out var scaleY) && scaleX==2 && scaleY==2
    && !calibration.TryGetScale(1600,1000,out _,out _),"A kalibráció képarányvédelme hibás.");
var resetThreshold=new LidarThresholdFilter { Margin=44,ShowSonarBounds=true };
resetThreshold.SetStatus(LidarThresholdStatus.Stable); resetThreshold.SetReference(0,1500); resetThreshold.SetStatus(LidarThresholdStatus.Active);
var resetConverter=new LidarConverterFilter { LearnedX1=0,LearnedX2=100,LearnedY1=0,LearnedY2=100 };
resetConverter.SetStatus(LidarConverterStatus.Active);
var resetPipeline=new LidarPointFilterPipeline();
resetPipeline.SetFilters([new LidarQualityFilter{Minimum=17},signedOrientation,resetThreshold,
    resetConverter,new LidarWindowFilter(),calibration,new LidarCutCountFilter()]);
var oldPlacement=resetPipeline.CurrentSnapshot;
resetPipeline.ResetPlacement(oldPlacement);
Check(resetPipeline.Filters[0] is LidarQualityFilter{Minimum:17} &&
    resetPipeline.Filters[1] is LidarOrientationFilter{OffsetX:-500,MirrorY:true} &&
    resetPipeline.Filters[2] is LidarThresholdFilter { Status:LidarThresholdStatus.Empty,Margin:44,ShowSonarBounds:true } resetThresholdState
    && resetThresholdState.MeasuredAngleCount==0 && resetPipeline.Filters[3] is LidarConverterFilter { Status:LidarConverterStatus.Empty,LearnedX1:null }
    && resetPipeline.Filters[4] is LidarWindowFilter { MinimumX:-12000,MaximumY:12000 }
    && resetPipeline.Filters[5] is LidarCalibrationFilter { IsReady:false } resetInvalidCalibration && resetInvalidCalibration.Points.Length==0
    && resetThreshold.Status==LidarThresholdStatus.Active && calibration.IsReady,
    "Új fizikai elhelyezés: nem minden régi geometria érvénytelenedett, vagy az eredeti profil sérült.");
resetPipeline.ResetPlacement(oldPlacement,keepFreshBackground:true);
Check(resetPipeline.Filters[2] is LidarThresholdFilter { Status:LidarThresholdStatus.Active } resetFreshThreshold && resetFreshThreshold.MeasuredAngleCount==1
    && resetPipeline.Filters[5] is LidarCalibrationFilter { IsReady:false },"A frissen tanult nyers háttér elveszett az automatikus tájoláskor.");
var thresholdLayer=new LidarThresholdFilter { ShowSonarBounds=true,ShowSonarPoints=false };
var calibrationConfig=LidarConfig.FromJson(new LidarConfig { Filters=[thresholdLayer,calibration] }.ToJson());
Check(calibrationConfig.Filters[0] is LidarThresholdFilter { ShowSonarBounds:true,ShowSonarPoints:false }
    && calibrationConfig.Filters[1] is LidarCalibrationFilter { IsReady:true,DisplayId:"teszt",SonarColor:"#AABBCC",ShowSonarPoints:true },
    "A háttérgörbe vagy az ötpontos szűrő JSON mentése hibás.");
var updatedCalibration=(LidarCalibrationFilter)calibrationConfig.Filters[1];
updatedCalibration.Points=updatedCalibration.Points.Select(p=>p with { ScreenX=p.ScreenX+50 }).ToArray();
var calPipeline=new LidarPointFilterPipeline();
calPipeline.SetFilters([calibration,new LidarOrientationFilter{OffsetX=200},updatedCalibration]);
LidarPoint calResult=default;
calPipeline.FilteredPointReceived+=(_,e)=>calResult=e.Point;
calPipeline.Process(calPipeline,calibrationInput);
Check(calResult.GetScreenXY() is {} shifted && Math.Abs(shifted.X-550)<.01
    && Math.Abs(calResult.ConvertedX-323)<.01,"A szerkesztett utolsó kalibráció nem a láncban érvényesül.");
updatedCalibration.Enabled=false;
calPipeline.Process(calPipeline,calibrationInput);
Check(calResult.GetScreenXY() is {} originalMap && Math.Abs(originalMap.X-500)<.01,"A kikapcsolt kalibráció felülírta az előzőt.");
calPipeline.RemoveFilter(calibration);
calPipeline.Process(calPipeline,calibrationInput);
Check(calResult.GetScreenXY() is null,"A törölt/kikapcsolt kalibráció továbbra is pixelt adott.");
await using (var calibrationController=new LidarController(new FakeTransport()))
{
    var calibrationTransport=new FakeTransport();
    await using var calibrationHost=new GameHostLidarSource(calibrationController,calibrationTransport.Devices[0]);
    calibrationController.PointFilters.ClearFilters();
    var guidedThreshold=new LidarThresholdFilter{Margin=44};
    guidedThreshold.SetStatus(LidarThresholdStatus.Stable);
    guidedThreshold.SetReference(0,2500);
    guidedThreshold.SetStatus(LidarThresholdStatus.Active);
    var guideCut=new LidarCutCountFilter{MaxDistance=10000,MaxTimeDiff=1000};
    var oldGuideWindow=new LidarWindowFilter{MinimumX=100,MaximumX=200,MinimumY=100,MaximumY=200};
    var oldGuideWindow2=new LidarWindowFilter{MinimumX=50,MaximumX=80,MinimumY=50,MaximumY=80};
    var guideConverter=new LidarConverterFilter{RefX1=20,RefX2=2020,RefY1=10,RefY2=1010};
    calibrationController.PointFilters.SetFilters([new LidarQualityFilter{Minimum=10},guidedThreshold,oldGuideWindow,guideConverter,oldGuideWindow2,guideCut]);
    CalibrationMeasurement[] perimeterRefs=[
        Reference(1,-1940,1170,60,30),Reference(2,-1000,1170,1000,30),Reference(3,-60,1170,1940,30),
        Reference(4,-60,700,1940,500),Reference(5,-60,230,1940,970),Reference(6,-1000,230,1000,970),
        Reference(7,-1940,230,60,970),Reference(8,-1940,700,60,500),Reference(9,-1940,1170,60,30)];
    var perimeter=CalibrationBoundary.TryCreate(perimeterRefs,new CalibrationBoundaryRect(0,0,2000,1000));
    Check(perimeter is not null,"Tükrözött kerület nem számítható.");
    var geometry=calibrationHost.ApplyBoundaryGeometry(perimeter!);
    Check(geometry.Mirrored && geometry.Left<=-2000 && geometry.Right>=0 && geometry.Top<=-1200 && geometry.Bottom>=-200
        && calibrationController.PointFilters.Filters[1] is LidarOrientationFilter{MirrorY:true}
        && calibrationController.PointFilters.Filters[2] is LidarThresholdFilter kept && ReferenceEquals(kept,guidedThreshold)
        && calibrationController.PointFilters.Filters[3] is LidarWindowFilter {ShowSonarBounds:true},
        "A kerület határa/tájolása vagy a változatlan nyers Threshold hibás.");
    var guidedWindows=calibrationController.PointFilters.Filters.OfType<LidarWindowFilter>().ToArray();
    Check(guidedWindows.Length==2 && guidedWindows.All(w=>w.MinimumX==geometry.Left && w.MaximumX==geometry.Right && w.MinimumY==geometry.Top && w.MaximumY==geometry.Bottom),
        "Minden Window az új fizikai koordinátarendszerben kap határt.");
    var newGuideConverter=calibrationController.PointFilters.Filters.OfType<LidarConverterFilter>().Single();
    Check(newGuideConverter.Status==LidarConverterStatus.Active && newGuideConverter.LearnedX1 is double gx1 && Math.Abs(gx1+2000)<.1
        && newGuideConverter.LearnedX2 is double gx2 && Math.Abs(gx2)<.1
        && newGuideConverter.RefX1==20 && newGuideConverter.RefX2==2020,"A Converter nincs automatikusan újratanítva.");

    int guideHits=0;
    calibrationHost.DeviationDetected+=(_,_)=>guideHits++;
    calibrationHost.SetCalibrationSampling(true);
    var guideSample=decoded with { AngleDegrees=0,DistanceMillimeters=500, Quality=50 };
    calibrationController.PointFilters.Process(calibrationController,guideSample);
    calibrationController.PointFilters.Process(calibrationController,guideSample);
    Check(guideHits==2,"A vezetett kalibrációt nem szabad a játék Window/CutCount szűrőjének blokkolnia.");
    calibrationController.PointFilters.Process(calibrationController,guideSample with { DistanceMillimeters=2500 });
    calibrationController.PointFilters.Process(calibrationController,guideSample with { Quality=1 });
    Check(guideHits==2,"A vezetett kalibráció csak a Quality és a Threshold által átengedett pontokat kaphatja.");
    calibrationHost.SetCalibrationSampling(false);
    calibrationController.PointFilters.Process(calibrationController,guideSample);
    Check(guideHits==2,"Kalibráció után a teljes játékszűrésnek vissza kell állnia.");
    calibrationHost.PrepareManualCalibration(LidarOrientationFilter.FromPlacement(-.2,-.4,0,false),false,false);
    Check(calibrationController.PointFilters.Filters.Count==3
        && calibrationController.PointFilters.Filters[0] is LidarOrientationFilter { AutoFromCalibration:false }
        && calibrationController.PointFilters.Filters[1] is LidarThresholdFilter { Status:LidarThresholdStatus.Empty, UseObservedCoverage:true }
        && calibrationController.PointFilters.Filters[2] is LidarCalibrationFilter { Enabled:false },
        "A kézi kalibráció alaplánca nem egyszerű vagy a régi háttér megmaradt.");
    Check(calibrationHost.IsOrientationAligned(calibrationPoints),"A helyes kézi irányt nem ismeri fel.");
    calibrationHost.PrepareManualCalibration(LidarOrientationFilter.FromPlacement(-.2,-.4,0,false),false,true);
    calibrationHost.InstallCalibration(calibrationPoints,1000,500,"teszt",10,20,90);
    Check(calibrationHost.ActiveCalibration is { IsReady:true,ProjectionOffsetX:10,ProjectionOffsetY:20,DisplayOrientationDegrees:90 },"A varázsló nem telepíti a tényleges szűrőt.");
    calibrationHost.FitWindowsToCalibration();
    var fittedWindow=calibrationController.PointFilters.Filters.OfType<LidarWindowFilter>().Single();
    Check(fittedWindow.MinimumX<=100 && fittedWindow.MaximumX>=1100 && fittedWindow.MinimumY<=100 && fittedWindow.MaximumY>=600,
        "A Window nem a végleges kalibrált vászonra illeszkedik.");
    var calibrationJson=calibrationHost.CaptureConfig();
    calibrationController.PointFilters.ClearFilters();
    Check(calibrationHost.ActiveCalibration is null,"A törölt szűrő a hostban aktív maradt.");
    calibrationHost.RestoreConfig(calibrationJson);
    Check(calibrationHost.ActiveCalibration is { IsReady:true },"A kalibrációs szűrő nem töltődött vissza.");
}
// A Setup előnézete ugyanazt a láncot futtatja, de Cancel visszaállítja a korábbi modellt.
var editOriginal=(LidarCalibrationFilter)calibration.Snapshot();
editOriginal.ShowSonarPoints=false;
var editDraft=(LidarCalibrationFilter)editOriginal.Snapshot();
editDraft.Points=editDraft.Points.Select(p=>p with { ScreenX=p.ScreenX+25 }).ToArray();
var editPipeline=new LidarPointFilterPipeline();
var editNeighbor=new LidarOrientationFilter{OffsetX=200};
editPipeline.SetFilters([editNeighbor,editOriginal]);
LidarPoint editResult=default;
editPipeline.FilteredPointReceived+=(_,e)=>editResult=e.Point;
using (var editSession=new LidarCalibrationEditSession(editPipeline,editOriginal))
{
    editSession.Preview(editDraft);
    editPipeline.Process(editPipeline,calibrationInput);
    Check(editResult.GetScreenXY() is {} editMapped && Math.Abs(editMapped.X-525)<.01
        && ReferenceEquals(editPipeline.Filters[0],editNeighbor)
        && editPipeline.Filters[1] is LidarCalibrationFilter { ShowSonarPoints:true }
        && editDraft.ShowSonarPoints==false,"A kalibráció előnézete nem a tényleges láncban fut.");
    var validPreview=editPipeline.Filters[1];
    var invalidDraft=(LidarCalibrationFilter)editDraft.Snapshot();
    invalidDraft.Points=[];
    bool invalidRejected=false;
    try { editSession.Preview(invalidDraft); } catch (ArgumentException) { invalidRejected=true; }
    Check(invalidRejected && ReferenceEquals(editPipeline.Filters[1],validPreview),
        "Hibás próbakalibráció felülírta az utolsó érvényes beállítást.");
}
editPipeline.Process(editPipeline,calibrationInput);
Check(ReferenceEquals(editPipeline.Filters[1],editOriginal)
    && editResult.GetScreenXY() is {} restoredMap && Math.Abs(restoredMap.X-500)<.01,
    "Cancel után nem állt vissza az eredeti kalibráció.");
using (var editSession=new LidarCalibrationEditSession(editPipeline,editOriginal))
{
    editSession.Preview(editDraft);
    editSession.Commit(editDraft);
}
editPipeline.Process(editPipeline,calibrationInput);
Check(editPipeline.Filters[1] is LidarCalibrationFilter { ShowSonarPoints:false,IsReady:true }
    && editResult.GetScreenXY() is {} committedMap && Math.Abs(committedMap.X-525)<.01,
    "Save után nem az új kalibráció fut, vagy megváltozott a pontok láthatósága.");

// A Threshold görbe kapcsolása nem módosíthatja sem a tanult adatot, sem a szűrést.
var boundsOnly=new LidarThresholdFilter { Margin=100,Distances=Enumerable.Repeat<int?>(1200,360).ToArray() };
boundsOnly.SetStatus(LidarThresholdStatus.Active);
var storedBounds=boundsOnly.GetDistances();
var boundsInside=decoded with { DistanceMillimeters=900 };
var boundsOutside=decoded with { DistanceMillimeters=1150 };
foreach (bool showBounds in new[]{true,false,true})
{
    boundsOnly.Edit(()=> { boundsOnly.ShowSonarBounds=showBounds; boundsOnly.ShowSonarPoints=false; });
    var insideCopy=boundsInside; var outsideCopy=boundsOutside;
    Check(boundsOnly.Accept(ref insideCopy) && !boundsOnly.Accept(ref outsideCopy)
        && boundsOnly.GetDistances().SequenceEqual(storedBounds)
        && boundsOnly.Snapshot() is LidarThresholdFilter persistedBounds && persistedBounds.ShowSonarBounds==showBounds,
        "A határgörbe megjelenítése megváltoztatta a szűrést vagy a tárolt adatot.");
}
Console.WriteLine("Ötpontos kalibráció: referencia, élő előnézet, Cancel/Save, sorrend, kikapcsolás, törlés és JSON ellenőrizve.");

var perfThreshold = new LidarThresholdFilter { Margin = 10, Distances = Enumerable.Repeat<int?>(10_000, 360).ToArray() };
perfThreshold.SetStatus(LidarThresholdStatus.Active);
var perfConverter = new LidarConverterFilter { LearnedX1 = 0, LearnedX2 = 1000, LearnedY1 = 0, LearnedY2 = 1000 };
perfConverter.SetStatus(LidarConverterStatus.Active);
var perf = new LidarPointFilterPipeline();
perf.SetFilters([new LidarQualityFilter(), perfThreshold, new LidarOrientationFilter { AngleOffset = 10 },
    perfConverter, new LidarWindowFilter { MinimumX = -12000, MaximumX = 12000, MinimumY = -12000, MaximumY = 12000 }, new LidarCutCountFilter(),calibration]);
int passed = 0;
perf.FilteredPointReceived += (_, _) => passed++;
var perfStart = System.Diagnostics.Stopwatch.GetTimestamp();
long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
for (int i = 0; i < 100_000; i++)
    perf.Process(perf, decoded with { AngleDegrees = (i % 3600) / 10f, DistanceMillimeters = 1000 + (i % 80) * 70,
        Timestamp = decoded.Timestamp.AddMilliseconds(i) });
long allocated = GC.GetAllocatedBytesForCurrentThread() - bytesBefore;
Check(perf.FilterErrorCount == 0 && passed > 0, "A hét szűrőből álló lánc hibás.");
Console.WriteLine($"100 000 pont, 7 szűrő: {System.Diagnostics.Stopwatch.GetElapsedTime(perfStart).TotalMilliseconds:0.0} ms, {allocated:N0} allokált bájt, {passed} továbbított pont.");

/// <summary>Memóriabeli protokoll-helyettesítő a vezérlési logika hardver nélküli ellenőrzéséhez.</summary>
sealed class FakeTransport : ILidarTransport
{
    private readonly BlockingCollection<LidarPoint> _points = new();
    public List<LidarInfo> Devices { get; } = [new("Teszt LiDAR", "ABCD", "COM7", 1, "1.02", 1)];
    public bool IsOpen { get; private set; }
    public int OpenCount { get; private set; }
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
        IsOpen = true; OpenCount++;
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

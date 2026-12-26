using System.IO;
using System.IO.Ports;

namespace EasyWall.RPLIDAR;

/// <summary>
/// Az A1 szabványos soros protokollját, életciklusát és folyamatos méréseit kezelő vezérlő.
/// A Normal és Force mód támogatott; az Express külön kapszuladekódert igényel, ezért szándékosan elutasítjuk.
/// </summary>
public sealed class RplidarController : IRplidarController
{
    /// <summary>
    /// A kapcsolatot, motort, szkennelést és felszabadítást módosító aszinkron műveleteket sorosítja, hogy ne ütközzenek a COM-porton.
    /// </summary>
    private readonly SemaphoreSlim _gate = new(1, 1);
    /// <summary>
    /// A pontpufferek, távolságtérkép és szögkorrekció közös zárolása a mérőszál és az olvasók között.
    /// </summary>
    private readonly object _pointsLock = new();
    /// <summary>
    /// Az éppen gyűjtött fordulat dekódolt pontjai; új fordulatkor vagy túl nagy puffernél ürül.
    /// </summary>
    private readonly List<RplidarPoint> _points = new();
    /// <summary>
    /// A kiválasztott fizikai LiDAR sorozatszáma, új COM-port esetén is ehhez ragaszkodik.
    /// </summary>
    private readonly string _expectedSerial;
    /// <summary>
    /// A 360 rekeszes háttértávolság-tanítás és előtérszűrés állapotát kezeli.
    /// </summary>
    private readonly RplidarLearning _learning = new();
    /// <summary>
    /// A kézi XY-referenciapontok affin leképezését tárolja; nem azonos a GameHost ötpontos vetítési modelljével.
    /// </summary>
    private readonly RplidarCoordinateCalibration _coordinates = new();
    /// <summary>
    /// Igaz, ha a kézi koordinátaleképezés kiszámítható és aktív.
    /// </summary>
    public bool HasCoordinateCalibration => _coordinates.IsCalibrated;
    /// <summary>
    /// A kézi XY-kalibráció referenciapontjainak másolatát adja.
    /// </summary>
    public IReadOnlyList<RplidarCalibrationPoint> GetCalibrationPoints() => _coordinates.GetPoints();
    /// <summary>
    /// Kiszámítja az affin leképezést a referenciapontokból, majd az eszköz és szögbeállítás szerint menti azokat.
    /// </summary>
    public void SetCalibrationPoints(IEnumerable<RplidarCalibrationPoint> points)
    {
        ThrowIfDisposed();
        _coordinates.SetPoints(points);
        RplidarCoordinateCalibration.Save(_expectedSerial, AngleDirection, AngleOffsetDegrees, _coordinates.GetPoints());
    }
    /// <summary>
    /// Az aktív kézi XY-leképezést törli; a korábban mentett fájl megmarad.
    /// </summary>
    public void ClearCalibrationPoints() { ThrowIfDisposed(); _coordinates.Clear(); }
    /// <summary>
    /// A szűrt előtér-eltérés eseménye; a szkennelő háttérszál hívja, az opcionális XY az affin modellből származik.
    /// </summary>
    public event EventHandler<RplidarDeviationEventArgs>? DeviationDetected;
    /// <summary>
    /// Jelzi, hogy a háttértávolságok tanítása folyamatban van.
    /// </summary>
    public bool IsLearning => _learning.IsLearning;
    /// <summary>
    /// A kész referencia nem üres rekeszeinek száma interpolációval együtt.
    /// </summary>
    public int LearnedAngleCount => _learning.LearnedAngleCount;
    /// <summary>
    /// Tárolt százalékos beállítás; jelenleg az eltérés elfogadását a milliméteres küszöb szabályozza.
    /// </summary>
    public float DeviationThresholdPercent { get => _learning.ThresholdPercent; set => _learning.ThresholdPercent = value; }
    /// <summary>
    /// A LiDAR-tól elfogadható legkisebb mérési távolság milliméterben.
    /// </summary>
    public float MinimumDistanceMm { get => _learning.MinimumDistanceMm; set => _learning.MinimumDistanceMm = value; }
    /// <summary>
    /// A háttérreferenciánál ennyivel közelebbi pont számít potenciális találatnak, milliméterben.
    /// </summary>
    public float DeviationThresholdMm { get => _learning.DeviationThresholdMm; set => _learning.DeviationThresholdMm = value; }
    /// <summary>
    /// A kész háttérreferencia 360 elemű, független másolatát kéri le.
    /// </summary>
    public float?[] GetLearnedDistances() => _learning.Snapshot();
    /// <summary>
    /// A még folyó tanítás mediánjainak pillanatképét adja a szonáros előnézethez.
    /// </summary>
    public float?[] GetLearningPreview() => _learning.LearningPreview();
    /// <summary>
    /// A folyó tanítás azon rekeszeinek száma, amelyekben legalább három minta van.
    /// </summary>
    public int LearningAngleCount => _learning.LearningAngleCount;
    /// <summary>
    /// Az utolsó befejezett tanítás során ténylegesen mért rekeszek száma interpoláció előtt.
    /// </summary>
    public int MeasuredAngleCount => _learning.MeasuredAngleCount;
    /// <summary>
    /// A találatok téglalapos szűréséhez használt forgatást és tükrözést továbbítja a tanuló komponensnek.
    /// </summary>
    public void SetOrientation(int rotationDegrees, bool mirrorX, bool mirrorY) => _learning.SetOrientation(rotationDegrees, mirrorX, mirrorY);
    /// <summary>
    /// A LiDAR körüli érzékelési téglalap előjeles milliméteres határait továbbítja.
    /// </summary>
    public void SetBoxLimits(float left, float right, float top, float bottom) => _learning.SetBoxLimits(left, right, top, bottom);
    /// <summary>
    /// Az ellenőrzött háttérreferenciát a memóriába tölti; nem ír automatikusan fájlt.
    /// </summary>
    public void LoadLearnedDistances(float?[] distances)
    {
        ThrowIfDisposed();
        _learning.Load(distances);
    }
    /// <summary>
    /// Új háttérmintagyűjtést indít, törölve a régi referenciaértékeket.
    /// </summary>
    public void StartLearning() { ThrowIfDisposed(); _learning.Begin(); }
    /// <summary>
    /// Befejezi a folyó tanítást, kiszámolja a mediánokat és interpolál, majd lemezre menti a kész referenciát.
    /// </summary>
    public void StopLearning()
    {
        ThrowIfDisposed();
        if (!_learning.IsLearning) return;
        _learning.Finish();
        RplidarLearning.Save(_expectedSerial, AngleDirection, AngleOffsetDegrees, _learning.Snapshot());
    }
    /// <summary>
    /// Törli az aktív háttérreferenciát és a folyó tanítás mintáit, de nem a profilfájlt.
    /// </summary>
    public void ClearLearnedDistances() { ThrowIfDisposed(); _learning.Clear(); }

    /// <summary>
    /// Az aktuálisan gyűjtött fordulat pozitív távolságú mérései, ha a távolságtérkép be van kapcsolva.
    /// </summary>
    private readonly List<AngleMeasurement> _currentRevolution = new();
    /// <summary>
    /// A legutóbb lezárt fordulat pillanatképe a szög szerinti lekérdezésekhez.
    /// </summary>
    private AngleMeasurement[] _lastCompleteRevolution = Array.Empty<AngleMeasurement>();
    /// <summary>
    /// A teljes fordulatok külön távolságpufferének gyűjtését engedélyezi.
    /// </summary>
    private bool _enableDistanceMap;
    /// <summary>
    /// A nyers szög szorzója: +1 eredeti, -1 fordított szögirány.
    /// </summary>
    private int _angleDirection = 1;
    /// <summary>
    /// A szögirány alkalmazása után hozzáadott fokban mért eltolás.
    /// </summary>
    private float _angleOffsetDegrees;

    /// <summary>A nyers szög iránya: +1 megőrzi, -1 megfordítja. Változtatáskor a mérési pufferek és a nem illeszkedő kalibrációk törlődnek.</summary>
    public int AngleDirection
    {
        get { lock (_pointsLock) return _angleDirection; }
        set
        {
            if (value != 1 && value != -1) throw new ArgumentOutOfRangeException(nameof(value));
            lock (_pointsLock)
            {
                if (_angleDirection == value) return;
                _angleDirection = value;
                ClearMeasurements();
                RestoreMatchingProfile();
                RestoreMatchingCoordinates();
            }
        }
    }

    /// <summary>A szögszorzás után hozzáadott eltolás fokban. Változtatáskor üríti a puffereket és visszatölti az illeszkedő mentéseket; a mért szög [0, 360) tartományba kerül.</summary>
    public float AngleOffsetDegrees
    {
        get { lock (_pointsLock) return _angleOffsetDegrees; }
        set
        {
            if (!float.IsFinite(value)) throw new ArgumentOutOfRangeException(nameof(value));
            lock (_pointsLock)
            {
                if (_angleOffsetDegrees == value) return;
                _angleOffsetDegrees = value;
                ClearMeasurements();
                RestoreMatchingProfile();
                RestoreMatchingCoordinates();
            }
        }
    }

    /// <summary>
    /// Törli a memóriabeli háttérreferenciát, majd csak azonos sorozatszámhoz, szögirányhoz és eltoláshoz mentett referenciát tölt vissza.
    /// </summary>
    private void RestoreMatchingProfile()
    {
        _learning.Clear();
        var profile = RplidarLearning.TryLoad(_expectedSerial);
        if (profile is not null && profile.SerialNumber == _expectedSerial &&
            profile.AngleDirection == _angleDirection && profile.AngleOffsetDegrees == _angleOffsetDegrees)
            _learning.Load(profile.DistancesMillimeters);
    }

    /// <summary>
    /// Törli az aktív affin modellt és csak a sorozatszámhoz és szögkorrekcióhoz illeszkedő kézi pontokat tanítja vissza.
    /// </summary>
    private void RestoreMatchingCoordinates()
    {
        _coordinates.Clear();
        var profile = RplidarCoordinateCalibration.TryLoad(_expectedSerial);
        if (profile is not null && profile.SerialNumber == _expectedSerial &&
            profile.AngleDirection == _angleDirection && profile.AngleOffsetDegrees == _angleOffsetDegrees)
            _coordinates.SetPoints(profile.Points);
    }

    /// <summary>
    /// Üríti a pontlistát és mindkét fordulatpuffert. Szögbeállítás módosításakor hívódik, hogy régi koordináták ne keveredjenek az újakkal.
    /// </summary>
    private void ClearMeasurements()
    {
        _points.Clear();
        _currentRevolution.Clear();
        _lastCompleteRevolution = Array.Empty<AngleMeasurement>();
    }

    /// <summary>
    /// A szöget a [0, 360) fokos tartományba forgatja vissza, negatív szög esetén is.
    /// </summary>
    private static float NormalizeAngle(float degrees)
    {
        degrees %= 360f;
        return degrees < 0 ? degrees + 360f : degrees;
    }

    /// <summary>
    /// Minden dekódolt LiDAR-pont eseménye a mérőszálról, az eltérésfigyeléstől függetlenül.
    /// </summary>
    public event EventHandler<RplidarPointEventArgs>? PointReceived;

    /// <summary>
    /// A fordulatpuffer gyűjtését kapcsolja. Minden beállításkor törli mindkét fordulatpuffert; a normál pontesemények ettől függetlenek.
    /// </summary>
    public bool EnableDistanceMap
    {
        get { lock (_pointsLock) return _enableDistanceMap; }
        set
        {
            lock (_pointsLock)
            {
                _enableDistanceMap = value;
                _currentRevolution.Clear();
                _lastCompleteRevolution = Array.Empty<AngleMeasurement>();
            }
        }
    }

    /// <summary>
    /// A legutóbb lezárt fordulatból megkeresi a kért szöghöz körkörösen legközelebbi mérést a tolerancián belül. Kikapcsolt térkép vagy hiányzó pont esetén null.
    /// </summary>
    public AngleMeasurement? GetDistanceAtAngle(float angleDegrees, float toleranceDegrees = 0.5f)
    {
        if (!float.IsFinite(angleDegrees) || !float.IsFinite(toleranceDegrees) ||
            toleranceDegrees < 0 || toleranceDegrees > 180)
            throw new ArgumentOutOfRangeException(nameof(angleDegrees));
        angleDegrees = ((angleDegrees % 360f) + 360f) % 360f;
        lock (_pointsLock)
        {
            if (!_enableDistanceMap) return null;
            AngleMeasurement? nearest = null;
            var minDelta = toleranceDegrees;
            foreach (var m in _lastCompleteRevolution)
            {
                var delta = MathF.Abs(m.ActualAngle - angleDegrees);
                delta = MathF.Min(delta, 360f - delta);
                if (delta <= minDelta)
                {
                    minDelta = delta;
                    nearest = m;
                }
            }
            return nearest;
        }
    }

    /// <summary>
    /// Zárolás alatt másolatot készít a legutóbbi lezárt fordulatról.
    /// </summary>
    public IReadOnlyList<AngleMeasurement> GetLastCompleteRevolution()
    {
        lock (_pointsLock) return _lastCompleteRevolution.ToArray();
    }

    /// <summary>
    /// A megnyitott soros kapcsolat; bontáskor és sikertelen csatlakozáskor null lesz.
    /// </summary>
    private SerialPort? _port;
    /// <summary>
    /// A futó mérőszál megszakítási jelének forrása; leállításkor jelzi a kilépést.
    /// </summary>
    private CancellationTokenSource? _scanCancel;
    /// <summary>
    /// A folyamatos bináris adatfolyamot feldolgozó háttérfeladat; leállításkor bevárjuk.
    /// </summary>
    private Task? _scanTask;
    /// <summary>
    /// Jelzi, hogy az objektum végleg felszabadult és már nem csatlakoztatható újra.
    /// </summary>
    private bool _disposed;
    /// <summary>
    /// A konstruktorban rögzített fizikai sorozatszám.
    /// </summary>
    public string SerialNumber => _expectedSerial;
    /// <summary>
    /// A felderítéskor vagy csatlakozáskor megállapított COM-port neve.
    /// </summary>
    public string? PortName { get; private set; }
    /// <summary>
    /// Az utolsó felderítésből ismert eszközazonosító adatok.
    /// </summary>
    public RplidarInfo? Info { get; private set; }
    /// <summary>
    /// A GET_HEALTH parancs utoljára sikeresen dekódolt válasza időponttal.
    /// </summary>
    public RplidarHealth? Health { get; private set; }
    /// <summary>
    /// A vezérlő nyilvántartott életciklusállapota; a háttérszál váratlan leállása önmagában nem módosítja.
    /// </summary>
    public RplidarConnectionState State { get; private set; } = RplidarConnectionState.Disconnected;
    /// <summary>
    /// A DTR motorvezérlés beállított állapotát jelzi, nem tényleges fordulatszám-visszajelzést.
    /// </summary>
    public bool IsMotorRunning { get; private set; }

    /// <summary>
    /// Csak GET_INFO válasszal igazolt eszközből hoz létre vezérlőt; az illeszkedő mentéseket visszatölti, de portot még nem nyit.
    /// </summary>
    /// <param name="discovered">A felderítés során GET_INFO válasszal igazolt RPLIDAR-eszköz.</param>
    public RplidarController(RplidarDevice discovered)
    {
        if (discovered.Info is null) throw new ArgumentException("Only confirmed RPLIDAR devices can be opened.", nameof(discovered));
        _expectedSerial = discovered.Info.SerialNumber;
        Info = discovered.Info;
        PortName = discovered.PortName;
        RestoreMatchingProfile();
        RestoreMatchingCoordinates();
    }

    /// <summary>
    /// Újrafelderíti a fizikai eszközt a sorozatszáma alapján, megnyitja 115200 baud sebességgel és ellenőrzi az állapotot. Hibánál a portot bezárja.
    /// </summary>
    public async Task ConnectAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            ThrowIfDisposed();
            if (_port is { IsOpen: true }) return;
            if (_port is not null) { _port.Dispose(); _port = null; }
            // A COM-szám változhat: a GET_INFO sorozatszáma alapján ugyanazt a fizikai szenzort keressük.
            var found = (await new WindowsRplidarDeviceDiscovery().DiscoverAsync(cancellationToken))
                .FirstOrDefault(d => string.Equals(d.Info?.SerialNumber, _expectedSerial, StringComparison.OrdinalIgnoreCase));
            if (found is null) throw new IOException("The selected RPLIDAR serial number was not found.");
            var port = new SerialPort(found.PortName, 115200, Parity.None, 8, StopBits.One)
            { ReadTimeout = 500, WriteTimeout = 500, DtrEnable = false, RtsEnable = false };
            try
            {
                port.Open();
                _port = port;
                PortName = found.PortName;
                Info = found.Info;
                State = RplidarConnectionState.Connected;
                await RefreshHealthCoreAsync(cancellationToken);
            }
            catch
            {
                port.Dispose();
                _port = null;
                State = RplidarConnectionState.Disconnected;
                throw;
            }
        }
        finally { _gate.Release(); }
    }

    /// <summary>
    /// Zárolva lekéri a csatlakoztatott eszköz állapotát; szkennelés közben nem küld állapotparancsot.
    /// </summary>
    public async Task<RplidarHealth> RefreshHealthAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            ThrowIfDisposed();
            if (_port is not { IsOpen: true })
                throw new InvalidOperationException("A LiDAR nincs csatlakoztatva. Előbb csatlakozz az eszközhöz; ha az EasyWall már használja, ne nyiss második COM-kapcsolatot.");
            if (State == RplidarConnectionState.Scanning)
                throw new InvalidOperationException("Stop scanning before querying health.");
            return await RefreshHealthCoreAsync(cancellationToken);
        }
        finally { _gate.Release(); }
    }

    /// <summary>
    /// A GET_HEALTH parancsot küldi, ellenőrzi a hétbájtos válaszleírót, dekódolja a három bájt állapotadatot, majd eltárolja az eredményt.
    /// </summary>
    private Task<RplidarHealth> RefreshHealthCoreAsync(CancellationToken ct) => Task.Run(() =>
    {
        var port = RequirePort();
        port.DiscardInBuffer();
        port.Write(new byte[] { 0xA5, 0x52 }, 0, 2);
        var descriptor = ReadExactly(port, 7, ct, 2500);
        if (descriptor[0] != 0xA5 || descriptor[1] != 0x5A || descriptor[2] != 3 ||
            descriptor[3] != 0 || descriptor[4] != 0 || descriptor[5] != 0 || descriptor[6] != 6)
            throw new InvalidDataException("Invalid GET_HEALTH response descriptor.");
        var payload = ReadExactly(port, 3, ct, 2500);
        var status = payload[0] switch
        {
            0 => RplidarHealthStatus.Good,
            1 => RplidarHealthStatus.Warning,
            2 => RplidarHealthStatus.Error,
            _ => throw new InvalidDataException("Unknown health status.")
        };
        return Health = new RplidarHealth(status, (ushort)(payload[1] | payload[2] << 8), DateTimeOffset.UtcNow);
    }, ct);

    /// <summary>
    /// Nyitott porton aktív alacsony DTR jellel bekapcsolja az A1 adapter motorvezérlését.
    /// </summary>
    public async Task StartMotorAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            ThrowIfDisposed();
            var port = RequirePort();
            // A gyakori CP2102 adapteren a motorvezérlés aktív alacsony DTR jelű.
            port.DtrEnable = false;
            IsMotorRunning = true;
        }
        finally { _gate.Release(); }
    }

    /// <summary>
    /// Letapogatás közben nem engedélyezi a leállítást; egyébként a DTR jel magasra állításával kikapcsolja a motort.
    /// </summary>
    public async Task StopMotorAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            ThrowIfDisposed();
            if (State == RplidarConnectionState.Scanning)
                throw new InvalidOperationException("Stop scan before stopping the motor.");
            if (_port is not null) _port.DtrEnable = true;
            IsMotorRunning = false;
        }
        finally { _gate.Release(); }
    }

    /// <summary>
    /// Ellenőrzi a motor és a kapcsolat állapotát, elküldi a Normal vagy Force scan parancsot, ellenőrzi az ötbájtos mérési formátum leíróját, üríti a puffereket és elindítja az olvasófeladatot.
    /// </summary>
    public async Task StartScanAsync(RplidarScanMode mode = RplidarScanMode.Normal, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            ThrowIfDisposed();
            if (mode == RplidarScanMode.Express)
                throw new NotSupportedException("Express scan capsule decoding is not implemented yet.");
            if (State == RplidarConnectionState.Scanning) throw new InvalidOperationException("Already scanning.");
            if (!IsMotorRunning) throw new InvalidOperationException("Start the motor first.");
            var port = RequirePort();
            port.DiscardInBuffer();
            port.Write(new byte[] { 0xA5, mode == RplidarScanMode.Force ? (byte)0x21 : (byte)0x20 }, 0, 2);
            var descriptor = await Task.Run(() => ReadExactly(port, 7, cancellationToken, 2500), cancellationToken);
            if (descriptor[0] != 0xA5 || descriptor[1] != 0x5A || descriptor[2] != 5 ||
                descriptor[3] != 0 || descriptor[4] != 0 || descriptor[5] != 0x40 || descriptor[6] != 0x81)
                throw new InvalidDataException("Invalid SCAN response descriptor.");
            lock (_pointsLock)
            {
                _points.Clear();
                _currentRevolution.Clear();
                _lastCompleteRevolution = Array.Empty<AngleMeasurement>();
            }
            _scanCancel = new CancellationTokenSource();
            State = RplidarConnectionState.Scanning;
            _scanTask = Task.Run(() => ReadScanLoop(port, _scanCancel.Token));
        }
        finally { _gate.Release(); }
    }

    /// <summary>
    /// Folyamatosan ötbájtos mintákat olvas, ellenőrzi a szinkronbiteket, dekódol és korrigál, kezeli a fordulatpuffereket, majd a tanuló/szűrő komponens eredményét eseményként továbbítja. Megszakítás vagy kezelt portolvasási hiba esetén kilép.
    /// </summary>
    private void ReadScanLoop(SerialPort port, CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                // Egy normál mérési csomag öt bájtos; az új fordulatot jelző bit és a fordított párja ellenőrizhető.
                var b = ReadExactly(port, 5, ct);
                var start = (b[0] & 1) != 0;
                if (((b[0] >> 1) & 1) == (start ? 1 : 0) || (b[1] & 1) == 0) continue;
                RplidarPoint point;
                lock (_pointsLock)
                {
                    // A szög Q6 (1/64 fok), a távolság Q2 (1/4 mm), a minőség a felső hat bit.
                    var rawAngle = ((b[1] >> 1) | (b[2] << 7)) / 64f;
                    point = new RplidarPoint(
                        NormalizeAngle(rawAngle * _angleDirection + _angleOffsetDegrees),
                        (b[3] | (b[4] << 8)) / 4f,
                        (byte)(b[0] >> 2), start);
                    if (start)
                    {
                        // Az új fordulat első mintája előtt lezárjuk és elmentjük az előzőt.
                        if (_enableDistanceMap && _currentRevolution.Count > 0)
                            _lastCompleteRevolution = _currentRevolution.ToArray();
                        _currentRevolution.Clear();
                        _points.Clear();
                    }
                    _points.Add(point);
                    if (_points.Count > 8192) _points.Clear();
                    if (_enableDistanceMap && point.DistanceMillimeters > 0)
                        _currentRevolution.Add(new AngleMeasurement(
                            point.AngleDegrees, point.DistanceMillimeters, DateTimeOffset.UtcNow));
                    if (_currentRevolution.Count > 8192) _currentRevolution.Clear();
                }
                // A tanítás vagy szűrés a pufferzáron kívül fut: az eseménykezelőkkel nem tartjuk fogva a pontlistát.
                var deviation = _learning.Process(point);
                if (deviation is not null)
                {
                    // A kézi XY-modell az aktuális mért pontot képezi le, nem egy referenciapontra illeszti.
                    var xy = _coordinates.Transform(deviation.AngleDegrees, deviation.DistanceMillimeters);
                    if (xy is { } position)
                        deviation = new RplidarDeviationEventArgs(deviation.AngleDegrees, deviation.DistanceMillimeters,
                            deviation.ReferenceDistanceMillimeters, deviation.DifferenceMillimeters, deviation.DifferencePercent)
                        { X = position.X, Y = position.Y };
                    try { DeviationDetected?.Invoke(this, deviation); }
                    catch (Exception) { /* Egy feliratkozó kivétele nem állíthatja le a mérést. */ }
                }
                try { PointReceived?.Invoke(this, new RplidarPointEventArgs(point)); }
                catch (Exception) { /* A feliratkozó hibája nem szakíthatja meg a mérőszálat. */ }
            }
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or InvalidOperationException or OperationCanceledException)
        {
            // A következő vezérlőművelet jelezheti a kapcsolat megszakadását; itt a ciklus véget ér.
        }
    }

    /// <summary>
    /// Az aktuális fordulat pontjainak zárolt, független pillanatképét adja.
    /// </summary>
    public IReadOnlyList<RplidarPoint> GetLatestPoints()
    {
        lock (_pointsLock) return _points.ToArray();
    }

    /// <summary>
    /// A vezérlőműveletek kapuját megszerezve kezdeményezi a szkennelés leállítását.
    /// </summary>
    public async Task StopScanAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            ThrowIfDisposed();
            await StopScanCoreAsync();
        }
        finally { _gate.Release(); }
    }

    /// <summary>
    /// Ha szkennel, megszakítja és bevárja az olvasófeladatot, felszabadítja a megszakítási forrást, STOP parancsot küld és Connected állapotra vált. A port és motor megmarad. A hívó tartja a kaput.
    /// </summary>
    private async Task StopScanCoreAsync()
    {
        if (State != RplidarConnectionState.Scanning) return;
        _scanCancel?.Cancel();
        if (_scanTask is not null) await _scanTask;
        _scanCancel?.Dispose();
        _scanCancel = null;
        _scanTask = null;
        if (_port?.IsOpen == true)
        {
            _port.Write(new byte[] { 0xA5, 0x25 }, 0, 2);
            _port.DiscardInBuffer();
        }
        State = RplidarConnectionState.Connected;
    }

    /// <summary>
    /// Sorba áll a többi kapcsolati művelettel, majd bontja a kapcsolatot; felszabadított objektumnál nincs teendő.
    /// </summary>
    public async Task DisconnectAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_disposed) return;
            await DisconnectCoreAsync();
        }
        finally { _gate.Release(); }
    }

    /// <summary>
    /// Megpróbálja leállítani a szkennelést, és végül leállítja a motort, felszabadítja a portot, Disconnected állapotra vált. A hívó tartja a kaput.
    /// </summary>
    private async Task DisconnectCoreAsync()
    {
        try { await StopScanCoreAsync(); }
        finally
        {
            if (_port is not null)
            {
                try { if (_port.IsOpen) _port.DtrEnable = true; }
                catch (Exception ex) when (ex is IOException or InvalidOperationException) { }
                _port.Dispose();
                _port = null;
            }
            IsMotorRunning = false;
            State = RplidarConnectionState.Disconnected;
        }
    }

    /// <summary>
    /// Visszaadja a nyitott portot, hiánya esetén egyértelmű kivételt dob.
    /// </summary>
    private SerialPort RequirePort() => _port is { IsOpen: true } p ? p :
        throw new InvalidOperationException("RPLIDAR is not connected.");

    /// <summary>
    /// Megakadályozza a végleg felszabadított vezérlő további használatát.
    /// </summary>
    private void ThrowIfDisposed()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(RplidarController));
    }

    /// <summary>
    /// Pontosan count bájtot olvas, részleges időtúllépésnél újrapróbálkozik, amíg a port nyitott és a teljes határidő nem telt le. A nulla határidő korlátlan várást jelent, megszakítási jelre kilép.
    /// </summary>
    private static byte[] ReadExactly(SerialPort port, int count, CancellationToken ct, int timeoutMilliseconds = 0)
    {
        var deadline = timeoutMilliseconds > 0 ? DateTime.UtcNow.AddMilliseconds(timeoutMilliseconds) : DateTime.MaxValue;
        var data = new byte[count];
        for (var i = 0; i < count; i++)
        {
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                try { data[i] = (byte)port.ReadByte(); break; }
                catch (TimeoutException)
                {
                    if (!port.IsOpen || DateTime.UtcNow >= deadline) throw;
                }
            }
        }
        return data;
    }

    /// <summary>
    /// A többi művelettel sorosítva bontja a kapcsolatot és végleg Disposed állapotba teszi az objektumot.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        await _gate.WaitAsync();
        try
        {
            if (_disposed) return;
            await DisconnectCoreAsync();
            _disposed = true;
            State = RplidarConnectionState.Disposed;
        }
        finally { _gate.Release(); }
    }

    /// <summary>
    /// A szinkron IDisposable hívóknak bevárja az aszinkron felszabadítás befejezését.
    /// </summary>
    public void Dispose() => DisposeAsync().AsTask().GetAwaiter().GetResult();
}

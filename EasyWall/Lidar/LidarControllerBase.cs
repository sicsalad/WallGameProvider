namespace EasyWall.Lidar;

/// <summary>A LiDAR vezérlő belső működését megvalósító absztrakt alaposztály.
/// Itt található a parancsok sorosítása, a fizikai kapcsolat, a szkennelés, az állapot,
/// az események közzététele, a mintagyűjtés és a felszabadítás logikája.
/// A leszármazott csak a szükséges védett műveleteket éri el; a belső állapot és zárolások privátak.</summary>
public abstract class LidarControllerBase
{
    /// <summary>A fizikai kommunikáció önálló belső implementációja.</summary>
    private readonly ILidarTransport _transport;
    /// <summary>A kapcsolatot módosító parancsokat sorosítja, hogy ne ütközzenek a COM-porton.</summary>
    private readonly SemaphoreSlim _commandGate = new(1, 1);
    /// <summary>A mérőszál és a parancsok közös állapotának rövid zárolása.</summary>
    private readonly object _stateGate = new();
    /// <summary>Az utoljára azonosított LiDAR adatai.</summary>
    private LidarInfo? _info;
    /// <summary>Az állapot módosítása mindig a közös zároláson belül történik.</summary>
    private LidarState _state = new();
    /// <summary>A külön adatgyűjtési munkamenet memóriapuffere, a legrégebbi minta elöl.</summary>
    private readonly Queue<LidarPoint> _collectedPoints = new();
    /// <summary>A gyűjtéskor megengedett memóriahatár; betelés után a legrégebbi pontot dobjuk.</summary>
    private const int CollectionCapacity = 100_000;
    /// <summary>A puffer betelése miatt eldobott pontok száma az aktuális munkamenetben.</summary>
    private long _droppedPoints;
    /// <summary>A folyamatos olvasás megszakítási forrása, független a StartScan parancs tokenjétől.</summary>
    private CancellationTokenSource? _scanCancellation;
    /// <summary>A háttérben futó mérőfeladat, amelyet leállításkor bevárunk.</summary>
    private Task? _scanTask;
    /// <summary>Vezérlőnként külön szűrőlánc; minden nyers ponthoz meghívjuk a nyers esemény után.</summary>
    private readonly LidarPointFilterPipeline _pointFilters = new();

    /// <summary>Az A1 standard soros kommunikációval létrehozott, kezdetben bontott vezérlő.</summary>
    protected LidarControllerBase() : this(new LidarSerialTransport()) { }

    /// <summary>A belső protokoll cseréjét teszi lehetővé hardver nélküli ellenőrzéshez.</summary>
    private protected LidarControllerBase(ILidarTransport transport) => _transport = transport;

    /// <summary>A legutóbb azonosított eszköz információinak zárolt, változtathatatlan pillanatképe.</summary>
    protected ILidarInfo? InfoCore { get { lock (_stateGate) return _info; } }

    /// <summary>Az aktuális állapot és a gyűjtési számlálók zárolt pillanatképe.</summary>
    protected ILidarState StateCore { get { lock (_stateGate) return SnapshotLocked(); } }

    /// <summary>A belső mérőszál ponteseménye; a publikus vezérlő erre irányítja a feliratkozásokat.</summary>
    private readonly object _rawSubscriberGate = new();
    private EventHandler<LidarPointEventArgs>? _rawEvent;
    private Delegate[] _rawSubscribers = [];
    protected event EventHandler<LidarPointEventArgs>? PointReceivedCore
    {
        add { lock (_rawSubscriberGate) { _rawEvent += value; Volatile.Write(ref _rawSubscribers, _rawEvent?.GetInvocationList() ?? []); } }
        remove { lock (_rawSubscriberGate) { _rawEvent -= value; Volatile.Write(ref _rawSubscribers, _rawEvent?.GetInvocationList() ?? []); } }
    }
    
    /// <summary>A publikus vezérlő által továbbadott, állandó szűrőlánc.</summary>
    protected LidarPointFilterPipeline PointFiltersCore => _pointFilters;

    /// <summary>Aszinkron parancs. A siker, hiba és megszakítás egyaránt eredményobjektumot ad.
    /// A callbacket a parancszár felengedése után pontosan egyszer hívja meg, így onnan új parancs is indítható.
    /// A callback saját kivétele a hívóhoz jut, nem minősíti át a már végrehajtott hardverparancsot.</summary>
    protected async Task<LidarCommandResult> CommandCoreAsync(
        LidarCommand command,
        IReadOnlyDictionary<LidarCommandArgument, string>? arguments = null,
        Func<LidarCommandResult, Task>? onCompleted = null,
        CancellationToken cancellationToken = default)
    {
        LidarCommandResult result;
        bool entered = false;
        try
        {
            // A hívó módosítható szótárát nem használjuk közvetlenül a háttérszálon.
            var args = arguments?.ToDictionary(pair => pair.Key, pair => pair.Value)
                ?? new Dictionary<LidarCommandArgument, string>();
            await _commandGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            entered = true;
            cancellationToken.ThrowIfCancellationRequested();
            if (StateCore.ConnectionState == LidarConnectionState.Disposed)
                throw new ObjectDisposedException(GetType().Name);
            ValidateArguments(command, args);
            result = await Task.Run(() => ExecuteAsync(command, args, cancellationToken)).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            result = Result(command, false, "A parancs megszakítva.", cancelled: true);
        }
        catch (Exception ex)
        {
            result = Result(command, false, ex.Message);
        }
        finally
        {
            if (entered) _commandGate.Release();
        }
        if (onCompleted is not null) await onCompleted(result).ConfigureAwait(false);
        return result;
    }

    /// <summary>A teljes konfiguráció alkalmazása egyetlen hardverparancs-zár alatt.
    /// Előbb a régi scan/port áll le, majd a szűrőlánc cseréje után csatlakozik és indít.
    /// Hiba vagy megszakítás után nem hagy félig elindított eszközt.</summary>
    protected async Task<IReadOnlyList<LidarCommandResult>> ApplyConfigCoreAsync(LidarConfig config,
        CancellationToken cancellationToken = default)
    {
        var snapshot = config.Snapshot();
        var results = new List<LidarCommandResult>();
        await _commandGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (StateCore.ConnectionState == LidarConnectionState.Disposed)
                throw new ObjectDisposedException(GetType().Name);
            await Task.Run(async () =>
            {
                LidarCommand step = LidarCommand.Disconnect;
                var args = new Dictionary<LidarCommandArgument, string>();
                try
                {
                    // A Disconnect takarítása nem szakítható félbe.
                    await DisconnectCoreAsync().ConfigureAwait(false);
                    // A profilok külön munkamenetek: a régi mérést és eszközazonosítót is töröljük.
                    lock (_stateGate)
                    {
                        _collectedPoints.Clear(); _droppedPoints = 0; _info = null;
                    }
                    results.Add(Result(step, true, "Régi kapcsolat bontva."));
                    cancellationToken.ThrowIfCancellationRequested();
                    _pointFilters.SetFilters(snapshot.Filters);
                    string? port = snapshot.PortName ?? snapshot.Device?.PortName;
                    string? serial = snapshot.Device?.SerialNumber;
                    if (!string.IsNullOrWhiteSpace(port)) args[LidarCommandArgument.PortName] = port;
                    if (!string.IsNullOrWhiteSpace(serial)) args[LidarCommandArgument.SerialNumber] = serial;
                    if (args.Count == 0) return; // Üres profil: bontott állapot.
                    async Task Run(LidarCommand command, IReadOnlyDictionary<LidarCommandArgument, string>? arguments = null)
                    {
                        step = command;
                        var result = await ExecuteAsync(command, arguments ?? new Dictionary<LidarCommandArgument, string>(), cancellationToken).ConfigureAwait(false);
                        if (!result.Success) throw new InvalidOperationException(result.Message);
                        results.Add(result);
                    }
                    await Run(LidarCommand.Connect, args).ConfigureAwait(false);
                    if (snapshot.StartMotor) await Run(LidarCommand.StartMotor).ConfigureAwait(false);
                    if (snapshot.StartScan) await Run(LidarCommand.StartScan, new Dictionary<LidarCommandArgument, string>
                    {
                        [LidarCommandArgument.ScanMode] = snapshot.ScanMode.ToString()
                    }).ConfigureAwait(false);
                    if (snapshot.StartDataCollection) await Run(LidarCommand.StartDataCollection).ConfigureAwait(false);
                    cancellationToken.ThrowIfCancellationRequested();
                }
                catch (Exception ex)
                {
                    try { await DisconnectCoreAsync().ConfigureAwait(false); }
                    catch (Exception cleanup) { results.Add(Result(LidarCommand.Disconnect, false, cleanup.Message)); }
                    results.Add(Result(step, false, ex.Message, cancelled: ex is OperationCanceledException));
                }
            }).ConfigureAwait(false);
            return results;
        }
        finally { _commandGate.Release(); }
    }

    /// <summary>Csak a kiválasztott parancshoz tartozó szöveges paramétereket engedélyezi.</summary>
    private static void ValidateArguments(LidarCommand command, IReadOnlyDictionary<LidarCommandArgument, string> args)
    {
        foreach (var (key, value) in args)
        {
            bool permitted = command switch
            {
                LidarCommand.Connect or LidarCommand.QuickSetup =>
                    key is LidarCommandArgument.PortName or LidarCommandArgument.SerialNumber,
                LidarCommand.StartScan => key == LidarCommandArgument.ScanMode,
                _ => false
            };
            if (!permitted || string.IsNullOrWhiteSpace(value))
                throw new ArgumentException($"Érvénytelen argumentum: {key} a(z) {command} parancshoz.");
        }
    }

    /// <summary>A parancsok elosztója. Blokkoló soros műveletet csak háttérszálon végez.</summary>
    private async Task<LidarCommandResult> ExecuteAsync(LidarCommand command,
        IReadOnlyDictionary<LidarCommandArgument, string> args, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        switch (command)
        {
            case LidarCommand.ListPorts:
                var ports = DiscoverPorts(ct);
                return Result(command, true, $"{ports.Count} igazolt LiDAR található.", ports: ports);
            case LidarCommand.Connect:
                if (!StateCore.IsConnected && args.Count == 0)
                    throw new ArgumentException("Adj meg COM-portot vagy sorozatszámot, illetve használd a QuickSetup parancsot.");
                await ConnectCoreAsync(args, ct).ConfigureAwait(false);
                return Result(command, true, "Csatlakoztatva.");
            case LidarCommand.Disconnect:
                await DisconnectCoreAsync().ConfigureAwait(false);
                return Result(command, true, "Kapcsolat bontva.");
            case LidarCommand.GetInfo:
                if (InfoCore is null) return Result(command, false, "Még nincs azonosított LiDAR.");
                if (StateCore.ConnectionState == LidarConnectionState.Connected)
                {
                    var health = _transport.ReadHealth(ct);
                    lock (_stateGate)
                    {
                        if (_info is not null) _info = _info with { Health = health };
                    }
                }
                return Result(command, true, StateCore.ConnectionState == LidarConnectionState.Connected
                    ? "Eszközadatok és friss health." : "Utolsó ismert eszközadatok.");
            case LidarCommand.GetState:
                return Result(command, true, "Aktuális állapot.");
            case LidarCommand.StartMotor:
                StartMotorCore();
                return Result(command, true, "Motor BE.");
            case LidarCommand.StopMotor:
                RequireConnection();
                if (StateCore.ConnectionState == LidarConnectionState.Scanning)
                    throw new InvalidOperationException("Előbb állítsd le a szkennelést.");
                _transport.SetMotor(false);
                lock (_stateGate) _state = _state with { IsMotorRunning = false };
                return Result(command, true, "Motor KI.");
            case LidarCommand.StartScan:
                LidarScanMode mode = LidarScanMode.Normal;
                if (args.TryGetValue(LidarCommandArgument.ScanMode, out var value)
                    && (!Enum.TryParse(value, true, out mode) || !Enum.IsDefined(mode)))
                    throw new ArgumentException("A ScanMode értéke Normal vagy Force lehet.");
                StartScanCore(mode, ct);
                return Result(command, true, $"{mode} scan BE.");
            case LidarCommand.StartForceScan:
                StartScanCore(LidarScanMode.Force, ct);
                return Result(command, true, "Force scan BE.");
            case LidarCommand.StopScan:
                await StopScanCoreAsync().ConfigureAwait(false);
                return Result(command, true, "Scan KI.");
            case LidarCommand.StartDataCollection:
                lock (_stateGate)
                {
                    if (_state.ConnectionState != LidarConnectionState.Scanning)
                        throw new InvalidOperationException("Adatgyűjtéshez előbb indítsd a szkennelést.");
                    if (!_state.IsCollectingData)
                    {
                        _collectedPoints.Clear();
                        _droppedPoints = 0;
                        _state = _state with { IsCollectingData = true };
                    }
                }
                return Result(command, true, "Adatgyűjtés BE.");
            case LidarCommand.StopDataCollection:
                lock (_stateGate)
                {
                    _state = _state with { IsCollectingData = false };
                    return Result(command, true, "Adatgyűjtés KI.", points: _collectedPoints.ToArray());
                }
            case LidarCommand.GetCollectedData:
                lock (_stateGate) return Result(command, true, "Gyűjtött minták.", points: _collectedPoints.ToArray());
            case LidarCommand.QuickSetup:
                return await QuickSetupCoreAsync(args, ct).ConfigureAwait(false);
            default:
                throw new ArgumentOutOfRangeException(nameof(command));
        }
    }

    /// <summary>Válaszoló eszközök, beleértve a saját nyitott porton már azonosított LiDAR-t.
    /// Ezen a porton nem nyitunk második kapcsolatot a felderítéshez.</summary>
    private IReadOnlyList<LidarInfo> DiscoverPorts(CancellationToken ct)
    {
        var current = StateCore.IsConnected ? InfoCore as LidarInfo : null;
        var found = _transport.Discover(current?.PortName, ct).ToList();
        if (current is not null && StateCore.IsConnected) found.Add(current);
        return found.OrderBy(x => x.PortName, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    /// <summary>Megkeresi a kiválasztott fizikai eszközt a port vagy a sorozatszám alapján; a kapcsolatot és health adatot ellenőrzi.</summary>
    private async Task ConnectCoreAsync(IReadOnlyDictionary<LidarCommandArgument, string> args, CancellationToken ct)
    {
        args.TryGetValue(LidarCommandArgument.PortName, out var port);
        args.TryGetValue(LidarCommandArgument.SerialNumber, out var serial);
        if (StateCore.IsConnected)
        {
            if ((port is not null && !string.Equals(InfoCore?.PortName, port, StringComparison.OrdinalIgnoreCase))
                || (serial is not null && !string.Equals(InfoCore?.SerialNumber, serial, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("Másik LiDAR van csatlakoztatva. Előbb bontsd a kapcsolatot.");
            return;
        }

        // Egy hibás korábbi scan feladatát is le kell zárni, mielőtt új portot nyitnánk.
        await DisconnectCoreAsync().ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        if (port is null)
        {
            var matches = DiscoverPorts(ct).Where(d => string.Equals(d.SerialNumber, serial, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (matches.Length != 1) throw new InvalidOperationException("A megadott sorozatszámú LiDAR nem azonosítható egyértelműen.");
            port = matches[0].PortName;
        }

        var info = _transport.Open(port, serial, ct);
        lock (_stateGate)
        {
            _info = info;
            _state = new LidarState(LidarConnectionState.Connected);
        }
    }

    /// <summary>Bekapcsolja a motort; hibás health állapot mellett nem enged indítást.</summary>
    private void StartMotorCore()
    {
        RequireConnection();
        if (InfoCore?.Health?.Status == LidarHealthStatus.Error)
            throw new InvalidOperationException("A LiDAR health hibát jelzett.");
        if (StateCore.IsMotorRunning) return;
        _transport.SetMotor(true);
        lock (_stateGate) _state = _state with { IsMotorRunning = true };
    }

    /// <summary>Elindítja a scan parancsot és csak sikeres válasz után hozza létre a folyamatos olvasófeladatot.
    /// Ha indítás közben megszakítás vagy hiba történik, STOP parancsot kísérel meg; ennek hibájánál bontja a portot.</summary>
    private void StartScanCore(LidarScanMode mode, CancellationToken ct)
    {
        RequireConnection();
        var state = StateCore;
        if (state.ConnectionState == LidarConnectionState.Scanning)
        {
            if (state.ScanMode == mode) return;
            throw new InvalidOperationException("A módváltáshoz előbb állítsd le az aktív scan-t.");
        }
        if (!state.IsMotorRunning) throw new InvalidOperationException("Előbb indítsd a motort.");
        if (InfoCore?.Health?.Status == LidarHealthStatus.Error)
            throw new InvalidOperationException("A LiDAR health hibát jelzett.");
        ct.ThrowIfCancellationRequested();
        try
        {
            _transport.StartScan(mode, ct);
            ct.ThrowIfCancellationRequested();
        }
        catch
        {
            try { _transport.StopScan(); }
            catch (Exception cleanupError) { MarkFaultAndClose(cleanupError); }
            throw;
        }

        var cancellation = new CancellationTokenSource();
        _scanCancellation = cancellation;
        lock (_stateGate)
            _state = _state with
            {
                ConnectionState = LidarConnectionState.Scanning,
                OperatingMode = LidarOperatingMode.Normal,
                ScanMode = mode, LastError = null
            };
        _scanTask = Task.Run(() => ReadLoop(cancellation.Token));
    }

    /// <summary>Minden dekódolt pontot nyersen közzétesz, majd a külön szűrőláncot is lefuttatja.
    /// A külön gyűjtési puffer csak akkor fogad mintát, ha a gyűjtés be van kapcsolva.</summary>
    private void ReadLoop(CancellationToken ct)
    {
        try
        {
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                var point = _transport.ReadPoint(ct);
                lock (_stateGate)
                {
                    if (_state.IsCollectingData)
                    {
                        if (_collectedPoints.Count >= CollectionCapacity)
                        {
                            _collectedPoints.Dequeue();
                            _droppedPoints++;
                        }
                        _collectedPoints.Enqueue(point);
                    }
                }

                // A feliratkozók kivételei nem állíthatják le a fizikai szkennelést.
                var handlers = Volatile.Read(ref _rawSubscribers);
                if (handlers.Length > 0)
                {
                    var e = new LidarPointEventArgs(point);
                    foreach (EventHandler<LidarPointEventArgs> handler in handlers)
                    {
                        try { handler(this, e); }
                        catch (Exception) { }
                    }
                }

                // A lánc nem egy külső feliratkozótól függ. Minden nyers pont után lefut,
                // még akkor is, ha senki nem figyeli a nyers eseményt.
                _pointFilters.Process(this, point);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (!ct.IsCancellationRequested) MarkFaultAndClose(ex);
        }
    }

    /// <summary>Megszakítja és bevárja a mérőszálat, majd leállítja a scan-t. A motor és kapcsolat megmarad,
    /// az adatgyűjtés befagy, a már összegyűjtött pontok visszakérhetők.</summary>
    private async Task StopScanCoreAsync()
    {
        _scanCancellation?.Cancel();
        try
        {
            if (_scanTask is not null) await _scanTask.ConfigureAwait(false);
            if (StateCore.ConnectionState == LidarConnectionState.Scanning)
            {
                try { _transport.StopScan(); }
                catch (Exception ex)
                {
                    MarkFaultAndClose(ex);
                    throw;
                }
                lock (_stateGate) _state = _state with
                {
                    ConnectionState = LidarConnectionState.Connected,
                    OperatingMode = LidarOperatingMode.Idle, ScanMode = null, IsCollectingData = false
                };
            }
        }
        finally
        {
            _scanCancellation?.Dispose();
            _scanCancellation = null;
            _scanTask = null;
            lock (_stateGate) _state = _state with { IsCollectingData = false };
        }
    }

    /// <summary>Minden folyamatot leállít, a portot hibás STOP esetén is megpróbálja felszabadítani.</summary>
    private async Task DisconnectCoreAsync()
    {
        try { await StopScanCoreAsync().ConfigureAwait(false); }
        finally
        {
            try { _transport.Close(); }
            finally
            {
                lock (_stateGate) _state = new LidarState(LidarConnectionState.Disconnected);
            }
        }
    }

    /// <summary>Az aktív kapcsolatot felhasználja, egyébként felderít és egyetlen egyértelmű eszközt választ.
    /// Ha a saját maga által megnyitott kapcsolat indítása sikertelen, visszabontja azt.</summary>
    private async Task<LidarCommandResult> QuickSetupCoreAsync(IReadOnlyDictionary<LidarCommandArgument, string> args, CancellationToken ct)
    {
        bool openedHere = !StateCore.IsConnected;
        IReadOnlyList<LidarInfo>? ports = null;
        try
        {
            if (openedHere)
            {
                ports = DiscoverPorts(ct);
                args.TryGetValue(LidarCommandArgument.PortName, out var port);
                args.TryGetValue(LidarCommandArgument.SerialNumber, out var serial);
                var matches = ports.Where(p =>
                    (port is null || string.Equals(port, p.PortName, StringComparison.OrdinalIgnoreCase)) &&
                    (serial is null || string.Equals(serial, p.SerialNumber, StringComparison.OrdinalIgnoreCase))).ToArray();
                if (matches.Length != 1)
                    return Result(LidarCommand.QuickSetup, false, matches.Length == 0
                        ? "Nem található megfelelő, szabad LiDAR."
                        : "Több LiDAR található. Válassz ki egyet a listából.", ports: ports);
                await ConnectCoreAsync(new Dictionary<LidarCommandArgument, string>
                {
                    [LidarCommandArgument.PortName] = matches[0].PortName,
                    [LidarCommandArgument.SerialNumber] = matches[0].SerialNumber
                }, ct).ConfigureAwait(false);
            }
            else await ConnectCoreAsync(args, ct).ConfigureAwait(false);

            ct.ThrowIfCancellationRequested();
            if (StateCore is { ConnectionState: LidarConnectionState.Scanning, ScanMode: LidarScanMode.Force })
                await StopScanCoreAsync().ConfigureAwait(false);
            StartMotorCore();
            StartScanCore(LidarScanMode.Normal, ct);
            if (StateCore.ConnectionState != LidarConnectionState.Scanning)
                throw new InvalidOperationException(StateCore.LastError ?? "A szkennelés nem fut.");
            return Result(LidarCommand.QuickSetup, true, "Kapcsolat, motor és Normal scan rendben.", ports: ports);
        }
        catch
        {
            if (openedHere)
            {
                try { await DisconnectCoreAsync().ConfigureAwait(false); }
                catch (Exception) { }
            }
            throw;
        }
    }

    /// <summary>Váratlan adatfolyamhiba esetén nem marad Scanning állapotban a vezérlő;
    /// bezárja a portot és eltárolja a hibát a felület számára.</summary>
    private void MarkFaultAndClose(Exception error)
    {
        try { _transport.Close(); }
        catch (Exception) { }
        lock (_stateGate) _state = new LidarState(LidarConnectionState.Faulted, LastError: error.Message);
    }

    /// <summary>Ellenőrzi a nyitott fizikai és logikai kapcsolatot.</summary>
    private void RequireConnection()
    {
        if (!StateCore.IsConnected || !_transport.IsOpen)
            throw new InvalidOperationException("A LiDAR nincs csatlakoztatva.");
    }

    /// <summary>A puffer számlálóival kiegészített állapot. A hívó tartja a közös zárolást.</summary>
    private LidarState SnapshotLocked() => _state with
    {
        CollectedPointCount = _collectedPoints.Count,
        DroppedCollectedPointCount = _droppedPoints
    };

    /// <summary>A befejezett parancs önálló adatai az éppen érvényes állapotképpel.</summary>
    private LidarCommandResult Result(LidarCommand command, bool success, string message, bool cancelled = false,
        IReadOnlyList<LidarInfo>? ports = null, IReadOnlyList<LidarPoint>? points = null)
    {
        lock (_stateGate) return new(command, success, cancelled, message, _info, SnapshotLocked(), ports, points);
    }

    /// <summary>A vezérlő végleges bezárása; megvárja a parancsot és az olvasófeladat leállását.
    /// A kaput szándékosan nem felszabadítandó objektumként kezeljük, hogy a késői hívás szabályos eredményt kapjon.</summary>
    protected async ValueTask DisposeCoreAsync()
    {
        await _commandGate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (StateCore.ConnectionState == LidarConnectionState.Disposed) return;
            try { await Task.Run(DisconnectCoreAsync).ConfigureAwait(false); }
            finally
            {
                lock (_stateGate) _state = new LidarState(LidarConnectionState.Disposed);
            }
        }
        finally { _commandGate.Release(); }
    }
}

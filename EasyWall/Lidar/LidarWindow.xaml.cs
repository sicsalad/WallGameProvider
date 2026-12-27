using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;
using Button = System.Windows.Controls.Button;

namespace EasyWall.Lidar;

/// <summary>Az új vezérlő önálló diagnosztikai ablaka. A régi játékvezérlővel nem oszt meg kapcsolatot vagy kalibrációt.</summary>
public partial class LidarWindow : Window
{
    /// <summary>A felület saját vezérlője, amelyet az ablak bezárásakor felszabadít.</summary>
    private readonly ILidarController _controller = new LidarController();
    /// <summary>A mérőszál és az UI közötti rövid pufferzár.</summary>
    private readonly object _pointGate = new();
    /// <summary>A pontlista gördülő története, érkezési sorrendben.</summary>
    private readonly Queue<LidarPoint> _history = new();
    /// <summary>Az élő lista memóriahatára; a teljes érkezésszám ettől függetlenül megmarad.</summary>
    private const int HistoryCapacity = 20_000;
    /// <summary>Az aktuális fordulat és a megelőző fordulat szonár-pufferei.</summary>
    private readonly List<LidarPoint> _currentSweep = new();
    /// <summary>A legutóbbi lezárt fordulat független rajzolási másolata.</summary>
    private LidarPoint[] _previousSweep = [];
    /// <summary>A szűrőlánc aktuális nyers fordulathoz tartozó túlélő pontjai.</summary>
    private readonly List<LidarPointXYEventArgs> _currentFilteredSweep = new();
    /// <summary>Az előző nyers fordulat teljes szűrt pontkészlete, akár üres is lehet.</summary>
    private LidarPointXYEventArgs[] _previousFilteredSweep = [];
    /// <summary>Az utolsó nyers eseményhez tartozhat a következő szűrt esemény; törléskor érvénytelenítjük.</summary>
    private LidarPoint? _lastRawPoint;
    /// <summary>A szűrt események száma a felületi számláló legutóbbi törlése óta.</summary>
    private long _totalFilteredPoints;
    /// <summary>Védelmi korlát, ha a hardver nem küld újfordulat-jelzőt.</summary>
    private const int SweepCapacity = 8192;
    /// <summary>Az összes beérkezett nyers pont száma és a puffer változásjelzése.</summary>
    private long _totalPoints;
    /// <summary>Igaz, ha új UI-pillanatképet kell átadni.</summary>
    private bool _pointsChanged;
    /// <summary>A feldolgozást kötegelő UI-időzítő, hogy pontonként ne terheljük meg a Dispatchert.</summary>
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    /// <summary>A folyamatban lévő felületi parancs megszakítási forrása.</summary>
    private CancellationTokenSource? _activeCommand;
    /// <summary>A bezáráskor elindított, megosztott felszabadítási feladat.</summary>
    private Task? _shutdown;
    /// <summary>A párhuzamos bezárási kérések védelme.</summary>
    private bool _closeRequested;
    /// <summary>Az XAML-kezdőértékek eseményei alatt még nem rajzolunk.</summary>
    private bool _ready;
    /// <summary>Ugyanazt a mérési hibát csak egyszer írjuk ki a naplóba.</summary>
    private string? _lastLoggedFault;
    /// <summary>Felszabadítás alatt további UI-parancsok nem indíthatók.</summary>
    private bool _closing;
    /// <summary>Az ablak ténylegesen bezárult, nem hívunk rá ismét Close műveletet.</summary>
    private bool _closed;

    /// <summary>Inicializálja a saját vezérlőt és elindítja a kötegelt UI-frissítést.</summary>
    public LidarWindow()
    {
        InitializeComponent();
        Closed += (_, _) => _closed = true;
        _controller.PointReceived += OnPointReceived;
        _controller.FilteredPointReceived += OnFilteredPointReceived;
        _ready = true;
        _timer.Tick += (_, _) => RenderTick();
        _timer.Start();
        RenderTick();
        Log("Új LiDAR vezérlő kész. Keress eszközt vagy indíts QuickSetup-ot.");
    }

    /// <summary>A fizikai mérések fogadása háttérszálon; itt nincs WPF vezérlő-hozzáférés.</summary>
    private void OnPointReceived(object? sender, LidarPointEventArgs e)
    {
        lock (_pointGate)
        {
            if (_history.Count >= HistoryCapacity) _history.Dequeue();
            _history.Enqueue(e.Point);
            _totalPoints++;
            // Mindkét réteg fordulathatára a NYERS eseményé, akkor is, ha a határpontot
            // vagy a következő teljes fordulatot a szűrők elutasítják.
            if ((e.Point.NewRevolution && _currentSweep.Count > 0) || _currentSweep.Count >= SweepCapacity)
            {
                _previousSweep = _currentSweep.ToArray();
                _currentSweep.Clear();
                _previousFilteredSweep = _currentFilteredSweep.ToArray();
                _currentFilteredSweep.Clear();
            }
            _currentSweep.Add(e.Point);
            _lastRawPoint = e.Point;
            _pointsChanged = true;
        }
    }

    /// <summary>A nyers pont után érkező szűrt X/Y esemény fogadása ugyanazon a háttérszálon.
    /// A fordulathatárokat a nyers esemény kezeli; nem a szűrt pont NewRevolution bitjére hagyatkozunk.</summary>
    private void OnFilteredPointReceived(object? sender, LidarPointXYEventArgs e)
    {
        lock (_pointGate)
        {
            if (_lastRawPoint != e.Point) return; // A felület közben törölhette a régi mérést.
            if (_currentFilteredSweep.Count < SweepCapacity) _currentFilteredSweep.Add(e);
            _totalFilteredPoints++;
            _pointsChanged = true;
        }
    }

    /// <summary>Mindkét szonárréteg ürítése. A hívó tartja a pontpuffer zárolását.</summary>
    private void ClearSweepsLocked()
    {
        _currentSweep.Clear();
        _previousSweep = [];
        _currentFilteredSweep.Clear();
        _previousFilteredSweep = [];
        _lastRawPoint = null;
        _pointsChanged = true;
    }

    /// <summary>Az enum nevét a gomb Tag mezőjéből olvassa ki, a küldést és a callback eredményét naplózza.</summary>
    private async void Command_Click(object sender, RoutedEventArgs e)
    {
        if (_closing || _activeCommand is not null || sender is not Button button
            || button.Tag is not string tag || !Enum.TryParse<LidarCommand>(tag, out var command)) return;

        var args = new Dictionary<LidarCommandArgument, string>();
        if ((command is LidarCommand.Connect or LidarCommand.QuickSetup) && PortPicker.SelectedItem is LidarInfo info)
        {
            args[LidarCommandArgument.PortName] = info.PortName;
            args[LidarCommandArgument.SerialNumber] = info.SerialNumber;
        }
        if (command == LidarCommand.Connect && args.Count == 0)
        {
            Log("Kapcsolódás: előbb keress és válassz ki egy LiDAR-t.");
            return;
        }

        // A külön scan munkamenet szonárképe tiszta lappal indul; a történeti lista megmarad.
        if ((command is LidarCommand.StartScan or LidarCommand.StartForceScan or LidarCommand.QuickSetup)
            && (_controller.State.ConnectionState != LidarConnectionState.Scanning
                || (_controller.State.ScanMode == LidarScanMode.Force && command == LidarCommand.QuickSetup)))
        {
            lock (_pointGate)
            {
                ClearSweepsLocked();
            }
        }

        var cts = new CancellationTokenSource();
        _activeCommand = cts;
        CommandPanel.IsEnabled = false;
        CancelCommandButton.IsEnabled = true;
        Log($"> {command}" + (args.Count > 0 ? $" | {string.Join(", ", args.Select(p => $"{p.Key}={p.Value}"))}" : ""));
        try
        {
            await _controller.Command(command, args, async result =>
            {
                if (Dispatcher.HasShutdownStarted) return;
                await Dispatcher.InvokeAsync(() => { if (!_closing) ApplyResult(result); });
            }, cts.Token);
        }
        catch (Exception ex) { if (!_closing) Log($"Hiba a parancs feldolgozásakor: {ex.Message}"); }
        finally
        {
            _activeCommand = null;
            cts.Dispose();
            if (!_closing)
            {
                CommandPanel.IsEnabled = true;
                CancelCommandButton.IsEnabled = false;
                RenderTick();
            }
        }
    }

    /// <summary>A parancsválasz részletes naplózása és a felderített eszközlista aktualizálása.</summary>
    private void ApplyResult(LidarCommandResult result)
    {
        Log($"< {result.Command}: {(result.Cancelled ? "MEGSZAKÍTVA" : result.Success ? "OK" : "HIBA")} | {result.Message}");
        if (result.Ports is { } ports)
        {
            var selected = (PortPicker.SelectedItem as LidarInfo)?.SerialNumber;
            PortPicker.ItemsSource = ports;
            PortPicker.SelectedItem = ports.FirstOrDefault(x => x.SerialNumber == selected)
                ?? ports.FirstOrDefault(x => x.SerialNumber == result.Info?.SerialNumber)
                ?? (ports.Count == 1 ? ports[0] : null);
            foreach (var p in ports) Log($"  {p.PortName} | {p.Name} | SN: {p.SerialNumber} | FW: {p.Firmware}");
        }
        if (result.Info is { } info)
            Log($"  {info.Name} | {info.PortName} | SN: {info.SerialNumber} | modell: {info.ModelId} | FW: {info.Firmware} | HW: {info.HardwareVersion} | health: {info.Health?.Status.ToString() ?? "nincs"}, hibakód: {info.Health?.ErrorCode.ToString() ?? "–"}");
        Log($"  {result.State.ConnectionState} / {result.State.OperatingMode} | motor: {result.State.IsMotorRunning} | scan: {result.State.ScanMode?.ToString() ?? "KI"} | gyűjtés: {result.State.IsCollectingData} ({result.State.CollectedPointCount} pont, {result.State.DroppedCollectedPointCount} eldobva)");
        if (result.Points is { } points)
        {
            Log($"  Visszaadott minták: {points.Count}.");
            if (points.Count > 0)
            {
                Log($"  Első: {points[0].AngleDegrees:F2}° / {points[0].DistanceMillimeters:F1} mm");
                Log($"  Utolsó: {points[^1].AngleDegrees:F2}° / {points[^1].DistanceMillimeters:F1} mm");
            }
        }

    }

    /// <summary>A kiválasztott parancs megszakítása, a folyamatos scan ettől független marad.</summary>
    private void CancelCommand_Click(object sender, RoutedEventArgs e)
    {
        _activeCommand?.Cancel();
        Log("Megszakítás kérve.");
    }

    /// <summary>A legújabb mérések kerülnek a lista tetejére; csak a timer hoz létre UI-pillanatképet.</summary>
    private void RenderTick(bool force = false)
    {
        if (!_ready || _closing) return;
        LidarPoint[]? history = null;
        LidarPoint[]? previous = null, current = null;
        LidarPointXYEventArgs[]? filteredPrevious = null, filteredCurrent = null;
        long total, filteredTotal;
        lock (_pointGate)
        {
            if (_pointsChanged)
            {
                history = _history.Reverse().ToArray();
                _pointsChanged = false;
            }
            if (history is not null || force)
            {
                previous = _previousSweep;
                current = _currentSweep.ToArray();
                filteredPrevious = _previousFilteredSweep;
                filteredCurrent = _currentFilteredSweep.ToArray();
            }
            total = _totalPoints;
            filteredTotal = _totalFilteredPoints;
        }
        if (history is not null)
        {
            PointList.ItemsSource = history;
            PointCountText.Text = $"Összes: {total:N0} | listában: {history.Length:N0} (max. {HistoryCapacity:N0})";
        }
        if (previous is not null && current is not null && filteredPrevious is not null && filteredCurrent is not null)
            Sonar.Update(previous, current, filteredPrevious, filteredCurrent, ZoomSlider.Value,
                ShowPointReceived.IsChecked == true, ShowFilteredPointReceived.IsChecked == true);
        ZoomText.Text = $"{ZoomSlider.Value:0.0}×";
        SonarInfo.Text = $"Külső kör: {6000 / ZoomSlider.Value:0} mm · Zöld: nyers · Narancssárga: szűrt X/Y · Szűrt események: {filteredTotal:N0}";

        var info = _controller.Info;
        var state = _controller.State;
        DeviceStatus.Text = info is null ? "Nincs azonosított LiDAR"
            : $"{info.Name} | {info.PortName} | SN: {info.SerialNumber} | FW: {info.Firmware} | Health: {info.Health?.Status.ToString() ?? "–"}";
        StateStatus.Text = $"Kapcsolat: {state.ConnectionState} | Üzemmód: {state.OperatingMode} | Motor: {(state.IsMotorRunning ? "BE" : "KI")} | Scan: {state.ScanMode?.ToString() ?? "KI"} | Adatgyűjtés: {(state.IsCollectingData ? "BE" : "KI")} ({state.CollectedPointCount:N0} pont; {state.DroppedCollectedPointCount:N0} eldobva)";
        if (state.LastError is { } error && error != _lastLoggedFault) Log("Mérőszál hibája: " + error);
        _lastLoggedFault = state.LastError;
    }

    /// <summary>A zoom és pontmegjelenítés csak a szonár rajzolását módosítja.</summary>
    private void SonarOption_Changed(object sender, RoutedEventArgs e)
    {
        if (_ready) RenderTick(force: true);
    }

    /// <summary>A felületi pontlista és szonár törlése; a vezérlő adatgyűjtési puffere ettől független.</summary>
    private void ClearPoints_Click(object sender, RoutedEventArgs e)
    {
        lock (_pointGate)
        {
            _history.Clear();
            ClearSweepsLocked();
            _totalPoints = 0;
            _totalFilteredPoints = 0;
        }
        RenderTick(force: true);
    }

    /// <summary>Időbélyeggel hozzáfűz a parancsnaplóhoz; a felület memóriájának védelmére a legrégebbi szöveget korlátozza.</summary>
    private void Log(string message)
    {
        LogBox.AppendText($"[{DateTime.Now:HH:mm:ss.fff}] {message}{Environment.NewLine}");
        if (LogBox.Text.Length > 90_000)
        {
            int cut = LogBox.Text.IndexOf('\n', LogBox.Text.Length - 70_000);
            if (cut >= 0) LogBox.Text = LogBox.Text[(cut + 1)..];
        }
        LogBox.ScrollToEnd();
    }

    /// <summary>Megszakítja a felületi parancsot, megállítja a timert és bevárja a fizikai vezérlő felszabadítását.</summary>
    internal Task ShutdownAsync()
    {
        if (_shutdown is not null) return _shutdown;
        _closing = true;
        _timer.Stop();
        _controller.PointReceived -= OnPointReceived;
        _controller.FilteredPointReceived -= OnFilteredPointReceived;
        _activeCommand?.Cancel();
        CommandPanel.IsEnabled = false;
        CancelCommandButton.IsEnabled = false;
        _shutdown = CloseControllerAsync();
        return _shutdown;
    }

    /// <summary>Az ablak és a főablak bezárási folyamatából is biztonságosan bevárható takarítás.</summary>
    private async Task CloseControllerAsync()
    {
        try { await _controller.DisposeAsync(); }
        catch (Exception ex) { Log("Bezárási hiba: " + ex.Message); }
    }

    /// <summary>A WPF tényleges ablakbezárását a port felszabadítása után engedélyezi.</summary>
    private async void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (_shutdown?.IsCompleted == true) return;
        e.Cancel = true;
        if (_closeRequested) return;
        _closeRequested = true;
        await ShutdownAsync();
        if (!_closed)
            Dispatcher.BeginInvoke(new Action(() => { if (!_closed) Close(); }));
    }
}

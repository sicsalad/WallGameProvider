using System.ComponentModel;
using System.Windows;
using Size = System.Windows.Size;
using System.Windows.Threading;
using System.Windows.Input;
using Wpf = System.Windows.Controls;
using Media = System.Windows.Media;
using Button = System.Windows.Controls.Button;

namespace EasyWall.Lidar;

/// <summary>A LiDAR diagnosztikai ablaka, önálló vagy a játékhosttal közös vezérlővel.</summary>
public partial class LidarWindow : Window
{
    /// <summary>A felület saját vezérlője, amelyet az ablak bezárásakor felszabadít.</summary>
    private readonly ILidarController _controller;
    private readonly bool _ownsController;
    private bool _hostOwned;
    private bool _hostEditAllowed;
    private Func<bool>? _beginHostFilterChange;
    private Action<bool,bool>? _endHostFilterChange;
    private bool _placementReset;
    private Func<string>? _saveHostCalibration, _reloadHostCalibration;
    private bool _editingFilter;
    internal bool IsBusy => _activeCommand is not null || _closing || _editingFilter;

    /// <summary>A közös portot a főablak vezérli, de a teljes aktív lánc a kezelőben szerkeszthető.
    /// A callback a játékbemenetet és a varázslót szünetelteti a szerkesztés idejére.</summary>
    internal void SetHostContext(bool owned, bool editable, Func<bool>? begin, Action<bool,bool>? end,
        string? activeCalibration, Func<string>? saveCalibration, Func<string>? reloadCalibration)
    {
        bool ownershipChanged = _hostOwned != owned;
        _hostOwned=owned; _hostEditAllowed=editable;
        _beginHostFilterChange=begin; _endHostFilterChange=end;
        _saveHostCalibration=saveCalibration; _reloadHostCalibration=reloadCalibration;
        HostCalibrationPanel.Visibility=owned ? Visibility.Visible : Visibility.Collapsed;
        HostCalibrationName.Text=activeCalibration ?? "Nincs mentett aktív kalibráció";
        SetBusy(_activeCommand is not null);
        if (!_editingFilter) RefreshFilterCards();
        if (ownershipChanged) Log(owned
            ? "A játékhost vezérli a hardvert. Az aktív szűrők szabadon szerkeszthetők; a mentés nem bontja a portot."
            : "A közös vezérlő szerkeszthető.");
    }
    internal void RefreshHostFilters() { if (!_editingFilter) RefreshFilterCards(); }

    private bool CanEditFilters => !_closing && _activeCommand is null && (!_hostOwned || _hostEditAllowed);

    /// <summary>Rövid tranzakció egy láncváltoztatáshoz. A mérés végig fut, a játékbemenet nem.</summary>
    private bool ChangeFilters(Func<bool> action)
    {
        if (!CanEditFilters || _editingFilter) return false;
        var end = _hostOwned ? _endHostFilterChange : null;
        if (_hostOwned && _beginHostFilterChange?.Invoke()!=true) return false;
        _editingFilter=true;
        bool changed=false;
        _placementReset=false;
        try { changed=action(); return changed; }
        catch (Exception ex) { Log("Szűrő módosítása: "+ex.Message); return false; }
        finally
        {
            _editingFilter=false;
            end?.Invoke(changed,changed && _placementReset);
            if (!_closing) { SetBusy(false); RefreshFilterCards(); ClearFilteredView(); }
        }
    }

    private bool ResetPlacement(IEnumerable<ILidarPointFilter> chain)
    {
        if (System.Windows.MessageBox.Show(this,
            "A LiDAR új helyzete/tájolása miatt a Threshold, Converter, Window és ötpontos kalibráció helyfüggő adatai alaphelyzetbe kerülnek. A Quality, a színek és a mentett profilfájlok megmaradnak. Folytatod?",
            "Új LiDAR-elhelyezés",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes) return false;
        _controller.PointFilters.ResetPlacement(chain);
        _placementReset=true;
        Log("Új elhelyezés: új háttérbetanítás és öt pontos kalibráció szükséges.");
        return true;
    }

    private void SaveHostCalibration_Click(object sender,RoutedEventArgs e)
    {
        if (_saveHostCalibration is null || !CanEditFilters || _editingFilter) return;
        try { Log(_saveHostCalibration()); }
        catch(Exception ex) { Log("Kalibráció mentési hiba: "+ex.Message); }
    }

    private void ReloadHostCalibration_Click(object sender,RoutedEventArgs e)
    {
        var reload = _reloadHostCalibration;
        if (reload is null) return;
        ChangeFilters(() => { Log(reload()); return true; });
    }
    /// <summary>A mérőszál és az UI közötti rövid pufferzár.</summary>
    private readonly object _pointGate = new();
    /// <summary>A pontlista gördülő története, érkezési sorrendben.</summary>
    private readonly Queue<LidarPoint> _history = new();
    private readonly Queue<LidarPoint> _filteredHistory = new();
    private readonly LidarConfigStore _configStore = new();
    private LidarConfig _currentConfig = new();
    private LidarInfo? _profileDevice;
    private LidarScanMode _preferredScanMode = LidarScanMode.Normal;
    private bool _changingProfiles;
    private volatile bool _suspendPoints;
    private readonly List<(LidarConfiguredFilter Filter, Wpf.TextBlock Summary)> _filterSummaries = new();
    private readonly List<Button> _filterEditButtons = new();
    private const string FilterDragFormat = "EasyWall.Lidar.FilterIndex";
    /// <summary>Az élő lista memóriahatára; a teljes érkezésszám ettől függetlenül megmarad.</summary>
    private const int HistoryCapacity = 1_000;
    /// <summary>Az aktuális fordulat és a megelőző fordulat szonár-pufferei.</summary>
    private readonly List<LidarPoint> _currentSweep = new();
    /// <summary>A legutóbbi lezárt fordulat független rajzolási másolata.</summary>
    private LidarPoint[] _previousSweep = [];
    /// <summary>Szűrőnként az aktuális és az előző nyers fordulat köztes eredményei.</summary>
    private readonly LidarFilterSweepBuffer _filterSweeps = new(SweepCapacity);
    /// <summary>A kártyákhoz tartozó láncazonosító, hogy külső profilbetöltéskor se maradjon régi réteg.</summary>
    private ILidarPointFilter[]? _cardsChain;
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
    public LidarWindow() : this(new LidarController(), true) { }
    internal LidarWindow(ILidarController controller, bool ownsController = false)
    {
        _controller = controller;
        _ownsController = ownsController;
        InitializeComponent();
        Closed += (_, _) => _closed = true;
        _controller.PointReceived += OnPointReceived;
        _controller.FilteredPointReceived += OnFilteredPointReceived;
        _controller.PointFilters.StagePointReceived += OnStagePointReceived;
        _ready = true;
        _timer.Tick += (_, _) => RenderTick();
        _timer.Start();
        RenderTick();
        Log("Új LiDAR vezérlő kész. Keress eszközt vagy indíts QuickSetup-ot.");
        UpdateSections();
        RefreshFilterCards();
        Loaded += async (_, _) => { if (!_hostOwned && !_controller.State.IsConnected) await LoadLastProfileAsync(); else ReloadProfileNames(null); };
    }

    /// <summary>A fizikai mérések fogadása háttérszálon; itt nincs WPF vezérlő-hozzáférés.</summary>
    private void OnPointReceived(object? sender, LidarPointEventArgs e)
    {
        lock (_pointGate)
        {
            if (_suspendPoints) return;
            if (_history.Count >= HistoryCapacity) _history.Dequeue();
            _history.Enqueue(e.Point);
            _totalPoints++;
            // Minden réteg fordulathatára a NYERS eseményé, akkor is, ha a szűrők
            // a következő teljes fordulat valamennyi pontját elutasítják.
            bool newSweep=(e.Point.NewRevolution && _currentSweep.Count>0) || _currentSweep.Count>=SweepCapacity;
            if (newSweep)
            {
                _previousSweep = _currentSweep.ToArray();
                _currentSweep.Clear();
            }
            _filterSweeps.BeginPoint(_controller.PointFilters.CurrentSnapshot,newSweep);
            _currentSweep.Add(e.Point);
            _lastRawPoint = e.Point;
            _pointsChanged = true;
        }
    }

    /// <summary>Az adott láncszem utáni pont értékmásolatát a megfelelő rétegbe tesszük.
    /// A későbbi szűrők módosítása vagy elutasítása nem írja felül ezt a másolatot.</summary>
    private void OnStagePointReceived(ILidarPointFilter[] chain,int stage,LidarPoint point)
    {
        lock (_pointGate)
        {
            if (_suspendPoints || !ReferenceEquals(chain,_controller.PointFilters.CurrentSnapshot)
                || _lastRawPoint is not LidarPoint raw || !raw.SameMeasurement(point)) return;
            if (_filterSweeps.Append(chain,stage,point)) _pointsChanged=true;
        }
    }

    /// <summary>A teljes láncon átjutott pont megmarad a diagnosztikai listában és a számlálóban.</summary>
    private void OnFilteredPointReceived(object? sender, LidarPointEventArgs e)
    {
        lock (_pointGate)
        {
            if (_suspendPoints || !ReferenceEquals(e.FilterSnapshot,_controller.PointFilters.CurrentSnapshot)
                || _lastRawPoint is not LidarPoint raw || !raw.SameMeasurement(e.Point)) return;
            if (_filteredHistory.Count >= HistoryCapacity) _filteredHistory.Dequeue();
            _filteredHistory.Enqueue(e.Point);
            _totalFilteredPoints++;
            _pointsChanged = true;
        }
    }

    /// <summary>Mindkét szonárréteg ürítése. A hívó tartja a pontpuffer zárolását.</summary>
    private void ClearSweepsLocked()
    {
        _currentSweep.Clear();
        _previousSweep = [];
        _filterSweeps.Clear();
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
        SetBusy(true);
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
                SetBusy(false);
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
        if (result.Success && result.State.IsConnected && result.Info is LidarInfo actual)
            _profileDevice = actual;
        if (result.Success && result.State.ScanMode is LidarScanMode scanMode)
            _preferredScanMode = scanMode;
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
        LidarPoint[]? history = null, filteredHistory = null;
        LidarPoint[]? previous = null, current = null;
        List<LidarSonarLayer>? layers = null;
        var chain=_controller.PointFilters.CurrentSnapshot;
        if (!ReferenceEquals(_cardsChain,chain) && !_editingFilter)
        {
            RefreshFilterCards();
            force=true;
        }
        // A Setup alatt a kézzel módosított háttérgörbe új mérés nélkül is frissül.
        if (_editingFilter && chain.Any(f => f is LidarThresholdFilter or LidarGeometricThresholdFilter)) force=true;
        long total, filteredTotal;
        lock (_pointGate)
        {
            if (ReferenceEquals(chain,_controller.PointFilters.CurrentSnapshot) && _filterSweeps.EnsureChain(chain)) force=true;
            if (_pointsChanged || force)
            {
                if (RawExpander.IsExpanded) history = _history.Reverse().ToArray();
                if (FilteredExpander.IsExpanded) filteredHistory = _filteredHistory.Reverse().ToArray();
                force = true;
                _pointsChanged = false;
            }
            if (force)
            {
                previous = _previousSweep;
                current = _currentSweep.ToArray();
                layers = CaptureSonarLayers(chain);
            }
            total = _totalPoints;
            filteredTotal = _totalFilteredPoints;
        }
        if (history is not null) PointList.ItemsSource = history;
        if (filteredHistory is not null) FilteredPointList.ItemsSource = filteredHistory;
        PointCountText.Text = $"Összes: {total:N0} · listában: {Math.Min(total, HistoryCapacity):N0}";
        FilteredCountText.Text = $"Összes: {filteredTotal:N0} · listában: {Math.Min(filteredTotal, HistoryCapacity):N0}";
        if (FiltersExpander.IsExpanded)
            foreach (var item in _filterSummaries) item.Summary.Text = item.Filter.Summary();
        if (previous is not null && current is not null && layers is not null)
        {
            Sonar.Update(previous, current, layers, ZoomSlider.Value, PanXSlider.Value, PanYSlider.Value,
                ShowPointReceived.IsChecked == true);
            SonarInfo.Text=$"Szonár: {layers.Count(l=>l.ShowPoints)} szűrőréteg · {layers.Count(l=>l.WindowBounds.HasValue)} határkeret · {layers.Count(l=>l.ThresholdDistances is not null || l.GeometricBackground is not null)} háttérgörbe · Végső találatok: {filteredTotal:N0}";
        }
        ZoomText.Text = $"{ZoomSlider.Value:0.0}×";
        PanXText.Text = $"{PanXSlider.Value:0} mm";
        PanYText.Text = $"{PanYSlider.Value:0} mm";

        var info = _controller.Info;
        var state = _controller.State;
        DeviceStatus.Text = info is null ? "Nincs azonosított LiDAR"
            : $"{info.Name} | {info.PortName} | SN: {info.SerialNumber} | FW: {info.Firmware} | Health: {info.Health?.Status.ToString() ?? "–"}";
        StateStatus.Text = $"Kapcsolat: {state.ConnectionState} | Üzemmód: {state.OperatingMode} | Motor: {(state.IsMotorRunning ? "BE" : "KI")} | Scan: {state.ScanMode?.ToString() ?? "KI"} | Adatgyűjtés: {(state.IsCollectingData ? "BE" : "KI")} ({state.CollectedPointCount:N0} pont; {state.DroppedCollectedPointCount:N0} eldobva)";
        if (state.LastError is { } error && error != _lastLoggedFault) Log("Mérőszál hibája: " + error);
        _lastLoggedFault = state.LastError;
    }

    /// <summary>Csak a látható szűrők ponttömbjét másoljuk ki; a Window határa önálló réteg.
    /// A hívó tartja a pontpuffer zárolását.</summary>
    private List<LidarSonarLayer> CaptureSonarLayers(ILidarPointFilter[] chain)
        => BuildSonarLayers(chain,i=>_filterSweeps.Read(chain,i));

    internal static List<LidarSonarLayer> BuildSonarLayers(ILidarPointFilter[] chain,
        Func<int,(LidarPoint[] Previous,LidarPoint[] Current)> read,bool showLast=false)
    {
        var result=new List<LidarSonarLayer>();
        for (int i=0; i<chain.Length; i++)
        {
            if (chain[i] is not LidarConfiguredFilter filter) continue;
            bool show=showLast ? i==chain.Length-1 || filter.ShowSonarPoints==true : LidarSonarPresentation.IsVisible(filter,i,chain.Length);
            Rect? bounds=null;
            if (filter is LidarWindowFilter { ShowSonarBounds:true } window)
                window.Edit(()=>bounds=new Rect(window.MinimumX,window.MinimumY,
                    window.MaximumX-window.MinimumX,window.MaximumY-window.MinimumY));
            float?[]? thresholdDistances=null;
            bool[]? thresholdInterpolated=null, thresholdOpen=null;
            int margin=0; float minimum=0; bool active=false;
            if (filter is LidarThresholdFilter { ShowSonarBounds:true } threshold)
                threshold.Edit(()=>
                {
                    thresholdDistances=threshold.Status==LidarThresholdStatus.Collect ? threshold.GetLearningPreview() : threshold.GetDistances();
                    thresholdInterpolated=threshold.Interpolated.ToArray();
                    thresholdOpen=threshold.GetOpenAnglesPreview();
                    margin=threshold.Margin; minimum=threshold.MinimumDistanceMm; active=threshold.Status==LidarThresholdStatus.Active;
                });
            GeometricBackgroundView? geometric=null;
            if(filter is LidarGeometricThresholdFilter { ShowSonarBounds:true } g)
                g.Edit(()=>{geometric=g.GetGeometry();margin=g.Margin;minimum=g.MinimumDistanceMm;active=g.Status==LidarThresholdStatus.Active;});
            Size? projection=null;
            Point[]? targets=null, outline=null;
            // Background is stored in raw polar coordinates. Use the same preceding geometric
            // transforms as the stage's points, without invoking any learning/rejecting filters.
            Func<double,double,(double X,double Y)>? physicalTransform=null;
            if (thresholdDistances is not null || geometric is not null || filter is LidarCalibrationFilter)
            {
                var transforms=chain.Take(i).Where(f=>f is LidarOrientationFilter
                    or LidarConverterFilter { Status:LidarConverterStatus.Active }).ToArray();
                if (transforms.Length>0) physicalTransform=(x,y)=>
                {
                    foreach (var transform in transforms)
                    {
                        if (transform is LidarOrientationFilter orientation)
                            (x,y)=orientation.Transform(x,y);
                        else if (transform is LidarConverterFilter converter)
                            (x,y)=converter.TransformForDisplay(x,y);
                    }
                    return (x,y);
                };
            }
            if (filter is LidarCalibrationFilter calibration)
            {
                calibration.Edit(() =>
                {
                    if (calibration.IsReady)
                    {
                        projection=new Size(calibration.ReferenceWidth,calibration.ReferenceHeight);
                        if (show)
                        {
                            targets=calibration.Points.Select(p=>new Point(p.ScreenX,p.ScreenY)).ToArray();
                            var physical=new List<Point>();
                            foreach(var corner in new[]{new Point(0,0),new Point(calibration.ReferenceWidth,0),
                                new Point(calibration.ReferenceWidth,calibration.ReferenceHeight),new Point(0,calibration.ReferenceHeight)})
                            {
                                if (calibration.Inverse(corner.X,corner.Y) is not { } raw) break;
                                var (sin,cos)=Math.SinCos(raw.Angle*Math.PI/180);
                                var xy=physicalTransform?.Invoke(raw.Distance*cos,raw.Distance*sin) ?? (raw.Distance*cos,raw.Distance*sin);
                                if (!double.IsFinite(xy.Item1)||!double.IsFinite(xy.Item2)) break;
                                physical.Add(new Point(xy.Item1,xy.Item2));
                            }
                            if (physical.Count==4) outline=physical.ToArray();
                        }
                    }
                    else show=false; // Kikapcsolt szűrő nem saját leképezés.
                });
            }
            if (!show && bounds is null && thresholdDistances is null && geometric is null) continue;
            (LidarPoint[] prev,LidarPoint[] curr)=show ? read(i) : ([],[]);
            result.Add(new LidarSonarLayer($"{i+1}. {filter.Name}",SonarColorOf(filter),show,prev,curr,bounds,thresholdDistances,margin,minimum,active,projection,targets,physicalTransform,outline,thresholdInterpolated,thresholdOpen,geometric));
        }
        return result;
    }

    /// <summary>Régi profil esetén a kártyák kiosztják a színt; a rövid ideig élő szerkesztési másolat is biztonságosan rajzolható.</summary>
    private static Media.Color SonarColorOf(LidarConfiguredFilter filter)
    {
        if (LidarSonarPresentation.IsColor(filter.SonarColor))
            return (Media.Color)Media.ColorConverter.ConvertFromString(filter.SonarColor!)!;
        return Media.Colors.LightGreen;
    }

    /// <summary>A zoom és pontmegjelenítés csak a szonár rajzolását módosítja.</summary>
    private void SonarOption_Changed(object sender, RoutedEventArgs e)
    {
        if (_ready) RenderTick(force: true);
    }

    /// <summary>A felületi pontlista és szonár törlése; a vezérlő adatgyűjtési puffere ettől független.</summary>
    private void ClearPoints_Click(object sender, RoutedEventArgs e)
    {
        ClearPointHistory();
    }

    /// <summary>Visszaállítja a nagyítást és a vászon eltolását; a kalibrációt nem érinti.</summary>
    private void ResetView_Click(object sender, RoutedEventArgs e)
    {
        ZoomSlider.Value = 1; PanXSlider.Value = 0; PanYSlider.Value = 0;
    }

    /// <summary>A három kinyitott szekció azonos magasságot kap, a zárt csak a fejlécet foglalja.</summary>
    private void Section_Changed(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        UpdateSections();
        RenderTick(force: true);
    }

    private void UpdateSections()
    {
        RawSectionRow.Height = RawExpander.IsExpanded ? new GridLength(1, GridUnitType.Star) : GridLength.Auto;
        FilteredSectionRow.Height = FilteredExpander.IsExpanded ? new GridLength(1, GridUnitType.Star) : GridLength.Auto;
        FiltersSectionRow.Height = FiltersExpander.IsExpanded ? new GridLength(1, GridUnitType.Star) : GridLength.Auto;
    }

    /// <summary>Mindkét pontlista és szonár előzményeinek közös törlése.</summary>
    private void ClearPointHistory()
    {
        lock (_pointGate)
        {
            _history.Clear(); _filteredHistory.Clear(); ClearSweepsLocked();
            _totalPoints = _totalFilteredPoints = 0;
        }
        PointList.ItemsSource = null; FilteredPointList.ItemsSource = null;
        RenderTick(force: true);
    }

    /// <summary>A hardverparancs alatt ne lehessen másik profilt vagy szűrőt betölteni.</summary>
    private void SetBusy(bool busy)
    {
        CommandPanel.IsEnabled = !busy && !_hostOwned;
        bool editable = !busy && (!_hostOwned || _hostEditAllowed);
        ConfigPanel.IsEnabled = editable;
        // A szín, a pontok és a határgörbe csak megjelenítés: scan/parancs közben is állíthatók.
        FilterCards.IsEnabled = !_closing;
        FilterTypePicker.IsEnabled = AddFilterButton.IsEnabled = editable;
        foreach (var button in _filterEditButtons) button.IsEnabled=editable;
        HostSaveCalibrationButton.IsEnabled = editable && _saveHostCalibration is not null;
        HostReloadCalibrationButton.IsEnabled = editable && _reloadHostCalibration is not null;
        CancelCommandButton.IsEnabled = busy;
    }

    /// <summary>Profilnévlista frissítése anélkül, hogy az automatikus SelectionChanged újra csatlakozna.</summary>
    private void ReloadProfileNames(string? name)
    {
        _changingProfiles = true;
        try
        {
            ConfigPicker.ItemsSource = _configStore.ListNames();
            ConfigPicker.SelectedItem = name;
            ConfigPicker.Text = name ?? "";
        }
        finally { _changingProfiles = false; }
    }

    /// <summary>Induláskor a legutoljára mentett konfiguráció indítása, új gépindítás után is.</summary>
    private async Task LoadLastProfileAsync()
    {
        try
        {
            ReloadProfileNames(null);
            var profile = _configStore.LoadLast();
            ReloadProfileNames(profile?.Name);
            if (profile is not null) await ApplyProfileAsync(profile);
        }
        catch (Exception ex) { Log("Konfiguráció betöltési hiba: " + ex.Message); }
    }

    private async void Config_SelectionChanged(object sender, Wpf.SelectionChangedEventArgs e)
    {
        if (!_ready || _changingProfiles || _closing || !CanEditFilters || _editingFilter || _activeCommand is not null || ConfigPicker.SelectedItem is not string name) return;
        try { await ApplyProfileAsync(_configStore.Load(name)); }
        catch (Exception ex) { Log("Konfiguráció betöltési hiba: " + ex.Message); }
    }

    /// <summary>Az éppen látható hardver/beállítások és a szűrők konzisztens pillanatképe.</summary>
    private LidarConfig CaptureProfile(string name)
    {
        var device = (_controller.State.IsConnected ? _controller.Info as LidarInfo : null)
            ?? PortPicker.SelectedItem as LidarInfo ?? _profileDevice;
        var filters = _controller.PointFilters.Filters;
        if (filters.Any(f => f is not LidarConfiguredFilter))
            throw new InvalidOperationException("Egy saját, nem szerializálható szűrő van a láncban.");
        return new LidarConfig
        {
            Name = name, Device = device, PortName = device?.PortName ?? _currentConfig.PortName,
            StartMotor = _currentConfig.StartMotor || _controller.State.IsMotorRunning,
            StartScan = _currentConfig.StartScan || _controller.State.ScanMode.HasValue,
            ScanMode = _controller.State.ScanMode ?? _preferredScanMode,
            StartDataCollection = _controller.State.IsCollectingData,
            Filters = filters.Cast<LidarConfiguredFilter>().Select(f => f.Snapshot()).ToList(),
            Zoom = ZoomSlider.Value, PanX = PanXSlider.Value, PanY = PanYSlider.Value,
            ShowRaw = ShowPointReceived.IsChecked == true,
            RawExpanded = RawExpander.IsExpanded, FilteredExpanded = FilteredExpander.IsExpanded,
            FiltersExpanded = FiltersExpander.IsExpanded
        };
    }

    /// <summary>Új név új JSON-t készít; meglévő név a hozzátartozó profilt frissíti.</summary>
    private void SaveConfig_Click(object sender, RoutedEventArgs e)
    {
        if (!CanEditFilters || _editingFilter) return;
        try
        {
            var config = CaptureProfile(ConfigPicker.Text);
            _configStore.Save(config);
            _currentConfig = config;
            ReloadProfileNames(config.Name);
            Log($"Mentett konfiguráció: {config.Name} | {_configStore.DirectoryPath}");
        }
        catch (Exception ex) { Log("Konfiguráció mentési hiba: " + ex.Message); }
    }

    /// <summary>A lemezen mentett profilt újraolvassa, majd bontja és újraépíti a kapcsolatot.</summary>
    private async void RefreshConfig_Click(object sender, RoutedEventArgs e)
    {
        if (!CanEditFilters || _editingFilter) return;
        try
        {
            string name = ConfigPicker.Text.Trim();
            var existing = _configStore.ListNames().FirstOrDefault(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
            if (_hostOwned && existing is null) throw new InvalidOperationException("Válassz mentett konfigurációt a visszatöltéshez.");
            await ApplyProfileAsync(existing is null ? CaptureProfile(name) : _configStore.Load(existing));
        }
        catch (Exception ex) { Log("Konfiguráció frissítési hiba: " + ex.Message); }
    }

    /// <summary>Üres munkaprofil: bontás, szűrők/pontok és felületi beállítások törlése.
    /// A lemezen lévő, már mentett profilokat nem töröljük.</summary>
    private async void ResetConfig_Click(object sender, RoutedEventArgs e)
    {
        if (!CanEditFilters || _editingFilter) return;
        try
        {
            ReloadProfileNames(null);
            await ApplyProfileAsync(new LidarConfig());
            Log("Üres aktuális konfiguráció. A mentett profilok megmaradtak.");
        }
        catch (Exception ex) { Log("Konfiguráció törlési hiba: " + ex.Message); }
    }

    /// <summary>Konfiguráció beolvasása és hardver újraindítása. A régi pontokat nem keverjük az új rendszerrel.</summary>
    private async Task ApplyProfileAsync(LidarConfig config)
    {
        if (_closing || _activeCommand is not null) return;
        if (_hostOwned)
        {
            // A játékhost mellett kizárólag a szűrőket és a diagnosztikai nézetet cseréljük.
            // A COM, a motor, a scan és az ötpontos leképezés változatlan.
            ChangeFilters(() =>
            {
                config.Validate();
                if (config.Device is not null && _controller.Info is { } info
                    && !string.Equals(config.Device.SerialNumber,info.SerialNumber,StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("A profil másik fizikai LiDAR-hoz tartozik.");
                _controller.PointFilters.SetFilters(config.Filters);
                _currentConfig=config;
                ZoomSlider.Value=config.Zoom; PanXSlider.Value=config.PanX; PanYSlider.Value=config.PanY;
                ShowPointReceived.IsChecked=config.ShowRaw;
                RawExpander.IsExpanded=config.RawExpanded; FilteredExpander.IsExpanded=config.FilteredExpanded; FiltersExpander.IsExpanded=config.FiltersExpanded;
                Log("A mentett szűrőlánc betöltve, a mérés folytatódik.");
                return true;
            });
            return;
        }
        var cts = new CancellationTokenSource();
        _activeCommand = cts;
        SetBusy(true);
        _suspendPoints = true;
        Log($"> Konfiguráció alkalmazása: {(string.IsNullOrEmpty(config.Name) ? "(üres)" : config.Name)}");
        try
        {
            config.Validate();
            _currentConfig = config;
            _profileDevice = config.Device;
            _preferredScanMode = config.ScanMode;
            PortPicker.ItemsSource = config.Device is null ? Array.Empty<LidarInfo>() : new[] { config.Device };
            PortPicker.SelectedItem = config.Device;
            ZoomSlider.Value = config.Zoom; PanXSlider.Value = config.PanX; PanYSlider.Value = config.PanY;
            ShowPointReceived.IsChecked = config.ShowRaw;
            RawExpander.IsExpanded = config.RawExpanded; FilteredExpander.IsExpanded = config.FilteredExpanded; FiltersExpander.IsExpanded = config.FiltersExpanded;
            var results = await _controller.ApplyConfigAsync(config, cts.Token);
            if (_closing) return;
            foreach (var result in results) ApplyResult(result);
            if (_controller.State.IsConnected && _controller.Info is LidarInfo actual)
            {
                PortPicker.ItemsSource = new[] { actual };
                PortPicker.SelectedItem = actual;
            }
            Log(results.All(r => r.Success) ? "Konfiguráció alkalmazva." : "A konfiguráció alkalmazása nem sikerült teljesen; a naplóban látható a hibás lépés.");
        }
        catch (Exception ex) { if (!_closing) Log("Konfiguráció hiba: " + ex.Message); }
        finally
        {
            _activeCommand = null; cts.Dispose();
            if (!_closing)
            {
                ClearPointHistory();
                _suspendPoints = false;
                RefreshFilterCards();
                SetBusy(false);
                RenderTick(force: true);
            }
        }
    }

    /// <summary>Új, önálló szűrőpéldány a lánc végén.</summary>
    private void AddFilter_Click(object sender, RoutedEventArgs e)
    {
        LidarConfiguredFilter? filter = FilterTypePicker.SelectedIndex switch
        {
            0 => new LidarQualityFilter(), 1 => _hostOwned ? new LidarThresholdFilter { LearningMode=LidarThresholdLearningMode.LowerPercentile, UseObservedCoverage=true, Margin=44, MinimumDistanceMm=15, ShowSonarBounds=true } : new LidarThresholdFilter(), 2 => new LidarOrientationFilter(),
            3 => new LidarConverterFilter(), 4 => new LidarCutCountFilter(), 5 => new LidarWindowFilter(), 6 => new LidarCalibrationFilter(), 7 => new LidarGeometricThresholdFilter(), _ => null
        };
        if (filter is null) return;
        ChangeFilters(() =>
        {
            var chain=_controller.PointFilters.CurrentSnapshot.ToList();
            if (filter is LidarQualityFilter)
            {
                chain.Insert(chain.TakeWhile(f=>f is LidarQualityFilter).Count(),filter);
                _controller.PointFilters.SetFilters(chain);
                return true;
            }
            if (filter is LidarOrientationFilter)
            {
                chain.Insert(chain.TakeWhile(f=>f is LidarQualityFilter).Count(),filter);
                return ResetPlacement(chain);
            }
            return _controller.PointFilters.AddFilter(filter);
        });
    }

    /// <summary>A tárolt sorrendből építi fel a kártyákat, konfiguráló/törlőgombbal és húzható fejléccel.</summary>
    private void RefreshFilterCards()
    {
        FilterCards.Children.Clear();
        _filterSummaries.Clear();
        _filterEditButtons.Clear();
        var filters = _controller.PointFilters.CurrentSnapshot;
        _cardsChain=filters;
        LidarSonarPresentation.EnsureColors(filters);
        for (int index = 0; index < filters.Length; index++)
        {
            if (filters[index] is not LidarConfiguredFilter filter) continue;
            int currentIndex = index;
            var card = new Wpf.Border
            {
                BorderBrush = new Media.SolidColorBrush(SonarColorOf(filter)), BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(5), Padding = new Thickness(5), Margin = new Thickness(0, 3, 0, 3),
                Background = Brushes.AliceBlue, AllowDrop = true
            };
            var row = new Wpf.DockPanel();
            var remove = new Button { IsEnabled = CanEditFilters, Content = "🗑", ToolTip = "Eltávolítás az aktív láncból", Padding = new Thickness(3), Margin = new Thickness(2) };
            Wpf.DockPanel.SetDock(remove, Wpf.Dock.Right); row.Children.Add(remove);
            remove.Click += (_, _) => ChangeFilters(() => filter is LidarOrientationFilter
                ? ResetPlacement(_controller.PointFilters.CurrentSnapshot.Where(f=>!ReferenceEquals(f,filter)))
                : _controller.PointFilters.RemoveFilter(filter));
            var edit = new Button { IsEnabled = CanEditFilters, Content = "Setup", ToolTip = "Szűrő paraméterei", Padding = new Thickness(3), Margin = new Thickness(2) };
            _filterEditButtons.Add(remove); _filterEditButtons.Add(edit);
            Wpf.DockPanel.SetDock(edit, Wpf.Dock.Right); row.Children.Add(edit);
            edit.Click += (_, _) => EditFilter(filter);
            var label = new Wpf.StackPanel();
            var header = new Wpf.TextBlock { Text = $"☰  {index+1}. {filter.Name}", FontWeight = FontWeights.SemiBold, Cursor = System.Windows.Input.Cursors.SizeAll, ToolTip = "Húzd másik szűrő helyére." };
            Point? dragStart = null;
            header.PreviewMouseLeftButtonDown += (_, e) => dragStart = e.GetPosition(header);
            header.PreviewMouseLeftButtonUp += (_, _) => dragStart = null;
            header.PreviewMouseMove += (_, e) =>
            {
                if (!CanEditFilters || _editingFilter || dragStart is not Point start || e.LeftButton != MouseButtonState.Pressed) return;
                Point at = e.GetPosition(header);
                if (Math.Abs(at.X - start.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(at.Y - start.Y) < SystemParameters.MinimumVerticalDragDistance) return;
                dragStart = null;
                System.Windows.DragDrop.DoDragDrop(header, new System.Windows.DataObject(FilterDragFormat, currentIndex), System.Windows.DragDropEffects.Move);
            };
            label.Children.Add(header);
            var summary = new Wpf.TextBlock { Text = filter.Summary(), FontSize = 11, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DarkSlateGray };
            label.Children.Add(summary); row.Children.Add(label);
            _filterSummaries.Add((filter, summary));
            var content=new Wpf.StackPanel();
            content.Children.Add(row);
            var sonarOptions=new Wpf.WrapPanel { Margin=new Thickness(0,5,0,0) };
            var colorButton=new Button { Content="Szín", Padding=new Thickness(5,2,5,2), Margin=new Thickness(0,0,7,0),
                MinWidth=36, VerticalAlignment=VerticalAlignment.Center };
            void UpdateSwatch()
            {
                var c=SonarColorOf(filter);
                colorButton.Background=new Media.SolidColorBrush(c);
                colorButton.Foreground=(0.299*c.R+0.587*c.G+0.114*c.B)>140 ? Brushes.Black : Brushes.White;
                colorButton.ToolTip=$"Szonárszín: {filter.SonarColor} – kattints a módosításhoz";
                card.BorderBrush=colorButton.Background;
            }
            UpdateSwatch();
            colorButton.Click+=(_,_) =>
            {
                var c=SonarColorOf(filter);
                using var dialog = new System.Windows.Forms.ColorDialog
                {
                    Color=System.Drawing.Color.FromArgb(c.R,c.G,c.B), FullOpen=true
                };
                if (dialog.ShowDialog(new SonarColorDialogOwner(new System.Windows.Interop.WindowInteropHelper(this).Handle))
                    != System.Windows.Forms.DialogResult.OK) return;
                var selected=dialog.Color;
                filter.Edit(()=>filter.SonarColor=$"#{selected.R:X2}{selected.G:X2}{selected.B:X2}");
                UpdateSwatch();
                RenderTick(force:true);
            };
            sonarOptions.Children.Add(colorButton);
            var show=new Wpf.CheckBox { Content="Pontok", IsChecked=LidarSonarPresentation.IsVisible(filter,index,filters.Length),
                Margin=new Thickness(0,0,8,0), VerticalAlignment=VerticalAlignment.Center,
                ToolTip="Az ezen a szűrőn átjutott pontok megjelenítése a szűrő utáni koordinátákkal." };
            show.Checked+=(_,_)=> { filter.Edit(()=>filter.ShowSonarPoints=true); RenderTick(force:true); };
            show.Unchecked+=(_,_)=> { filter.Edit(()=>filter.ShowSonarPoints=false); RenderTick(force:true); };
            // A jobb gombos helyi menüből az utolsó láncszemhez igazodó automatikus mód is visszaállítható.
            var menu=new Wpf.ContextMenu();
            var automatic=new Wpf.MenuItem { Header="Automatikus (utolsó szűrő)" };
            automatic.Click+=(_,_)=> { filter.Edit(()=>filter.ShowSonarPoints=null); RefreshFilterCards(); RenderTick(force:true); };
            menu.Items.Add(automatic); show.ContextMenu=menu;
            sonarOptions.Children.Add(show);
            if (filter is LidarThresholdFilter threshold)
            {
                var limits=new Wpf.CheckBox { Content="Határgörbe (tárolt)", IsChecked=threshold.ShowSonarBounds,
                    VerticalAlignment=VerticalAlignment.Center, ToolTip="A tárolt 360°-os háttér és aktív állapotban a margin-nal csökkentett szűrési határ külön rajzolása." };
                limits.Checked+=(_,_)=> { threshold.Edit(()=>threshold.ShowSonarBounds=true); RenderTick(force:true); };
                limits.Unchecked+=(_,_)=> { threshold.Edit(()=>threshold.ShowSonarBounds=false); RenderTick(force:true); };
                sonarOptions.Children.Add(limits);
            }
            if(filter is LidarGeometricThresholdFilter geometric)
            {
                var limits=new Wpf.CheckBox { Content="Geometriai határ", IsChecked=geometric.ShowSonarBounds,
                    VerticalAlignment=VerticalAlignment.Center };
                limits.Checked+=(_,_)=>{geometric.Edit(()=>geometric.ShowSonarBounds=true);RenderTick(force:true);};
                limits.Unchecked+=(_,_)=>{geometric.Edit(()=>geometric.ShowSonarBounds=false);RenderTick(force:true);};
                sonarOptions.Children.Add(limits);
            }
            if (filter is LidarWindowFilter window)
            {
                var limits=new Wpf.CheckBox { Content="Határkeret", IsChecked=window.ShowSonarBounds,
                    VerticalAlignment=VerticalAlignment.Center, ToolTip="A Window X/Y határainak külön kirajzolása a szonáron." };
                limits.Checked+=(_,_)=> { window.Edit(()=>window.ShowSonarBounds=true); RenderTick(force:true); };
                limits.Unchecked+=(_,_)=> { window.Edit(()=>window.ShowSonarBounds=false); RenderTick(force:true); };
                sonarOptions.Children.Add(limits);
            }
            if (filter is LidarOrientationFilter)
            {
                var reset=new Button { Content="Új elhelyezés / újrakalibrálás", Margin=new Thickness(0,4,0,0),
                    IsEnabled=CanEditFilters, ToolTip="Akkor is használd, ha a LiDAR helye változott, de a forgatási szög nem." };
                _filterEditButtons.Add(reset);
                reset.Click+=(_,_)=>ChangeFilters(()=>ResetPlacement(_controller.PointFilters.CurrentSnapshot));
                content.Children.Add(reset);
            }
            content.Children.Add(sonarOptions);
            card.Child = content;
            card.DragOver += (_, e) => { e.Effects = CanEditFilters && !_editingFilter && e.Data.GetDataPresent(FilterDragFormat) ? System.Windows.DragDropEffects.Move : System.Windows.DragDropEffects.None; e.Handled = true; };
            card.Drop += (_, e) =>
            {
                if (e.Data.GetData(FilterDragFormat) is int from)
                    ChangeFilters(() =>
                    {
                        var chain=_controller.PointFilters.CurrentSnapshot.ToList();
                        if (from<0 || from>=chain.Count || from==currentIndex) return false;
                        // Moving across an orientation changes the coordinate frame of the affected filters.
                        if (chain.Skip(Math.Min(from,currentIndex)).Take(Math.Abs(from-currentIndex)+1)
                            .Any(f=>f is LidarOrientationFilter))
                        {
                            var moved=chain[from]; chain.RemoveAt(from); chain.Insert(currentIndex,moved);
                            return ResetPlacement(chain);
                        }
                        return _controller.PointFilters.MoveFilter(from,currentIndex);
                    });
                e.Handled = true;
            };
            FilterCards.Children.Add(card);
        }
    }

    /// <summary>A Windows színválasztó a kezelő saját ablakához tartozik, nem kerül mögé.</summary>
    private sealed class SonarColorDialogOwner(IntPtr handle) : System.Windows.Forms.IWin32Window
    {
        public IntPtr Handle => handle;
    }

    /// <summary>A tanuló szűrők szerkesztési másolata a lánc azonos pozíciójában élő adatokat kap.
    /// Cancel esetén az eredeti példányt állítjuk vissza; a többi szűrő állapota megmarad.</summary>
    private void EditFilter(LidarConfiguredFilter filter)
    {
        ChangeFilters(() =>
        {
            var draft = filter.Snapshot();
            // A kalibráció ellenőrzött másolata a valódi láncon fut az előnézet alatt.
            // A host tranzakció végig tiltja a játékbemenetet; Cancel visszaállítja az eredetit.
            if (filter is LidarCalibrationFilter original && draft is LidarCalibrationFilter calibration)
            {
                using var session=new LidarCalibrationEditSession(_controller.PointFilters,original);
                var editor=new LidarFilterEditorWindow(calibration, preview =>
                {
                    session.Preview(preview);
                    ClearFilteredView();
                }) { Owner=this };
                if (editor.ShowDialog()!=true) return false;
                session.Commit(calibration);
                return true;
            }
            bool learningPreview = draft is LidarThresholdFilter or LidarGeometricThresholdFilter or LidarConverterFilter;
            if (learningPreview && !_controller.PointFilters.ReplaceFilter(filter,draft)) return false;
            bool accepted=false;
            try
            {
                var window=new LidarFilterEditorWindow(draft) { Owner=this };
                accepted=window.ShowDialog()==true;
                if (!accepted) return false;
                if (learningPreview)
                    return _controller.PointFilters.Filters.Any(f => ReferenceEquals(f,draft));
                if (filter is LidarOrientationFilter oldOrientation && draft is LidarOrientationFilter newOrientation
                    && !oldOrientation.SameGeometry(newOrientation))
                    return ResetPlacement(_controller.PointFilters.CurrentSnapshot.Select(f=>ReferenceEquals(f,filter)?newOrientation:f));
                return _controller.PointFilters.ReplaceFilter(filter,draft);
            }
            finally
            {
                if (learningPreview && !accepted) _controller.PointFilters.ReplaceFilter(draft,filter);
            }
        });
    }

    /// <summary>Szűrőváltozás után az előző konverziós eredményeket ne jelenítsük meg tovább.</summary>
    private void ClearFilteredView()
    {
        lock (_pointGate)
        {
            _filteredHistory.Clear(); _filterSweeps.Clear();
            _lastRawPoint = null; _totalFilteredPoints = 0; _pointsChanged = true;
        }
        FilteredPointList.ItemsSource = null;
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
        _controller.PointFilters.StagePointReceived -= OnStagePointReceived;
        _activeCommand?.Cancel();
        CommandPanel.IsEnabled = false;
        ConfigPanel.IsEnabled = false;
        FiltersExpander.IsEnabled = false;
        CancelCommandButton.IsEnabled = false;
        _shutdown = CloseControllerAsync();
        return _shutdown;
    }

    /// <summary>Az ablak és a főablak bezárási folyamatából is biztonságosan bevárható takarítás.</summary>
    private async Task CloseControllerAsync()
    {
        try
        {
            if (_ownsController) await _controller.DisposeAsync();
            else
            {
                // A közös portot nem zárjuk, de az éppen megszakított profil/parancs takarítását
                // megvárjuk; a host csak az ablak tényleges zárása után veheti át a láncot.
                while (_activeCommand is not null) await Task.Delay(20);
            }
        }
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

using System.ComponentModel;
using System.IO;
using System.IO.Pipes;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using EasyWall.GameHost;
using EasyWall.Lidar;

namespace EasyWall;

public partial class GameHostWindow : Window
{
    private readonly GameHostSettings _settings = GameHostSettings.Load();
    private List<DisplayProfile> _displays = [];
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private readonly LidarController _sharedLidar = new();
    private GameHostLidarSource? _lidar;
    private bool _lidarTransition, _closeApproved, _closingHost;
    private const int HitHistoryCapacity = 200;
    private readonly Queue<(LidarForegroundEventArgs Hit, bool Forward, long Generation)> _pendingHits = new();
    private bool _hitDrainScheduled, _testHitsDirty;
    private static readonly SemaphoreSlim PipeSendGate = new(1, 1);
    private static int _pipePending;
    private long _inputGeneration;
    private volatile bool _recordForeground;
    private Lidar.LidarWindow? _lidarControllerWindow;
    private readonly CalibrationSession _calibration = new();
    private string? _wizardBackupConfig;
    private volatile bool _calibrationStarting;
    private volatile bool _hostFilterChange;
    private bool _wizardFiltersChanged;
    private bool _wizardBoundaryEnabled;
    private ILidarPointFilter[] _wizardPreparedFilters=[];
    private bool _wizardPreviewInstalled;
    private CalibrationStage _wizardLastStage=CalibrationStage.Inactive;
    private string? _wizardBoundarySummary;
    private string? _activeProfilePath;
    private long _wizardStartGeneration;
    private bool GameInputSuspended => _calibrationStarting || _calibration.Active;
    private bool _updatingScanMode;
    private Visibility _browserBeforeCalibration;
    private LidarScanMode SelectedScanMode => ScanForceRadio.IsChecked == true ? LidarScanMode.Force : LidarScanMode.Normal;
    private readonly BuiltInGameInputTracker _gameInputTracker = new();
    private bool _embeddedBuiltInGame;
    private readonly object _lidarDiagnosticsGate = new();
    private LidarHitTestWindow? _lidarHitTestWindow;
    private int _lidarTestHitNumber;
    private readonly List<(int Number, double X, double Y)> _projectedTestHits = new();
    private CalibrationProfile? _activeProfile;
    private WebProjectionWindow? _webProjection;
    private bool _webCaptureBusy;
    private DateTimeOffset _lastWebCapture;
    private DateTimeOffset _lastDisplayRefresh;
    private bool _refreshingDisplays;
    private volatile bool _touchEnabled;
    private DateTimeOffset _lastBallImpactAt;
    private (double X, double Y)? _lastBallImpactPosition;
    private const int BallImpactCooldownMs = 180;
    private CalibrationProjectionWindow? _projectionCalibration;
    private bool _ready;
    private bool _updatingLidarSelectors, _lidarFault, _refreshingTeams, _applicationBusy, _updatingProjection;
    private GameSourceKind? _activeSource;
    private Process? _ownedWallGames;
    private string? _lastWallGamesDisplayId;
    private DateTimeOffset _wallGamesDisplaySyncAfter;
    private DateTimeOffset? _wallGamesWindowMissingSince;
    private string? _activeMiniGameId, _activeWebUrl;
    private string _activeApplicationName = "";
    private GameSourceKind SelectedSource => (GameSourceKind)Math.Clamp(ApplicationTypeCombo.SelectedIndex, 0, 3);
    private string CalibrationKey(string serial) => serial + "|" + _settings.TargetDisplayId;
    private sealed record SavedCalibrationChoice(string Path, CalibrationProfile Profile)
    {
        public override string ToString() => string.IsNullOrWhiteSpace(Profile.Name)
            ? Profile.SavedAt.LocalDateTime.ToString("yyyy.MM.dd HH:mm:ss")
            : $"{Profile.Name} ({Profile.SavedAt.LocalDateTime:yyyy.MM.dd HH:mm})";
    }

    private void SaveHostSettings()
    {
        try { _settings.Save(); }
        catch (Exception ex) { GameStatus.Text = "Beállítások mentése: " + ex.Message; }
    }
    private DateTimeOffset _lastPreviewCapture;
    private bool _previewErrorReported;
    public GameHostWindow()
    {
        InitializeComponent();
        Themes.DarkWindowCaption.Attach(this);
        _displays = DisplayProfiles.Discover();
        PersistDetectedDisplayProfiles();
        RefreshDisplayList();
        MiniGameResultLog.SetTeam(_settings.ActiveTeam);
        RefreshTeamList();
        MiniGamesCombo.ItemsSource = MiniGameCatalog.Discover();
        MiniGamesCombo.SelectedItem = MiniGamesCombo.Items.OfType<MiniGameEntry>().FirstOrDefault(g => g.Id == _settings.LastMiniGameId);
        if (MiniGamesCombo.SelectedIndex < 0 && MiniGamesCombo.Items.Count > 0) MiniGamesCombo.SelectedIndex = 0;
        UrlCombo.ItemsSource = _settings.UrlHistory;
        UrlCombo.Text = _settings.Url;
        GameW.Text = _settings.GameWidth.ToString();
        GameH.Text = _settings.GameHeight.ToString();
        ProjectionW.Text = _settings.ProjectionWidth.ToString();
        ProjectionH.Text = _settings.ProjectionHeight.ToString();
        ProjectionOffsetX.Text = _settings.ProjectionOffsetX.ToString();
        ProjectionOffsetY.Text = _settings.ProjectionOffsetY.ToString();
        FullDisplayProjectionCheck.IsChecked = _settings.ProjectionUseFullDisplay;
        OffsetProjectionRadio.IsChecked = !_settings.ProjectionUseFullDisplay;
        UpdateFullDisplayProjectionFields();
        _externalGame.MouseMode = _settings.MouseMode == ExternalMouseMode.NamedPipe ? ExternalMouseMode.Background : _settings.MouseMode;
        ExternalMouseModeCombo.SelectedIndex = (int)_settings.MouseMode;
        ActiveInputModeText.Text = "Kiválasztott kommunikáció: " + InputModeLabel(_settings.MouseMode);
        ApplyPreviewStretch();
        PreviewMode.SelectedIndex = (int)_settings.PreviewMode;
        ProjectionMode.SelectedIndex = (int)_settings.ProjectionMode;
        ApplicationTypeCombo.SelectedIndex = Math.Clamp((int)_settings.SourceKind, 0, 3);
        LidarGameClicksCheck.IsChecked = _settings.LidarGameClicksEnabled;
        SetScanModeRadio(_settings.LidarForceScan == true ? LidarScanMode.Force : LidarScanMode.Normal);
        CalibrationSamplesText.Text = Math.Clamp(_settings.CalibrationRequiredSamples,1,1000).ToString();
        SampleWidthText.Text = Math.Clamp(_settings.CalibrationSampleWidthMm,1,12000).ToString();
        SampleHeightText.Text = Math.Clamp(_settings.CalibrationSampleHeightMm,1,12000).ToString();
        _ready = true;
        UpdateApplicationControls();
        if (!_settings.ProjectionUseFullDisplay) RememberCustomProjection();
        UpdateFullDisplayProjectionFields();
        if (_settings.ProjectionUseFullDisplay && DisplayCombo.SelectedItem is DisplayProfile startupDisplay && startupDisplay.Online)
        { _settings.ProjectionWidth = startupDisplay.PhysicalWidth; _settings.ProjectionHeight = startupDisplay.PhysicalHeight; _settings.ProjectionOffsetX = _settings.ProjectionOffsetY = 0; }
        Loaded += async (_, _) => { SaveHostSettings(); await RestartLidarAsync(discover: true); };
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += DisplaySettingsChanged;
    }
    private void PersistDetectedDisplayProfiles()
    {
        try { DisplayProfiles.Save(_displays); }
        catch (Exception ex) { GameStatus.Text="Kijelzőprofil mentése: "+ex.Message; }
    }

    private void RefreshDisplayList()
    {
        var selected = _settings.TargetDisplayId;
        DisplayCombo.ItemsSource = null;
        DisplayCombo.ItemsSource = _displays;
        DisplayCombo.SelectedItem = _displays.FirstOrDefault(x => x.Id == selected) ?? (string.IsNullOrEmpty(selected) ? _displays.FirstOrDefault() : null);
    }
    private void DisplayCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DisplayCombo.SelectedItem is not DisplayProfile d)
        {
            DisplayDetectedInfo.Text = "Nincs kiválasztott kijelző.";
            return;
        }
        DisplayDetectedInfo.Text = d.Online
            ? $"Windows: {d.DeviceName} · Tényleges: {d.PhysicalX},{d.PhysicalY} · {d.PhysicalWidth}×{d.PhysicalHeight} px · DPI {d.DpiX}/{d.DpiY} · forgatás {d.OrientationDegrees}° · EDID: {d.EdidManufacturer} {d.EdidModel} {d.EdidSerial} · {(d.Primary ? "elsődleges" : "másodlagos")}"
            : "Offline profil – nincs ellenőrizhető fizikai kijelző.";
        var changedDisplay = _settings.TargetDisplayId != d.Id;
        if (_ready && changedDisplay && GameInputSuspended)
            CancelCalibration_Click(sender, e);
        _settings.TargetDisplayId = d.Id;
        if (_ready && _activeProfile is not null && _activeProfile.DisplayId != d.Id)
        {
            InvalidatePendingHits(); _calibrationLoadFailed = true; _activeProfile = null; _activeProfilePath = null;
            ClearLidarHitTest_Click(this, new RoutedEventArgs());
            RefreshSavedCalibrations();
        }
        UpdateFullDisplayProjectionFields();
        if (_ready && !_refreshingDisplays && changedDisplay)
        {
            if (_settings.ProjectionUseFullDisplay && d.Online)
            { _settings.ProjectionWidth = d.PhysicalWidth; _settings.ProjectionHeight = d.PhysicalHeight; _settings.ProjectionOffsetX = _settings.ProjectionOffsetY = 0; }
            SaveHostSettings();
            RefreshSavedCalibrations();
            if (d.Online && _lidar is not null && !_lidarTransition && SavedCalibrationCombo.SelectedItem is SavedCalibrationChoice)
                LoadCalibration_Click(this, new RoutedEventArgs());
        }
        if (_ready && !_refreshingDisplays && (_webProjection is not null || _externalGame.IsRunning))
        {
            try { ApplyProjectionToRunningGame(); }
            catch (Exception ex) { GameStatus.Text = "Célkijelző váltása: " + ex.Message; }
        }
    }
    private void DisplaySettingsChanged(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(() => RefreshDetectedDisplays());
    }
    private void RefreshDetectedDisplays(bool force = false)
    {
        if (_refreshingDisplays) return;
        _refreshingDisplays = true;
        try
        {
            var selectedProfile = DisplayCombo.SelectedItem as DisplayProfile;
            var selected = selectedProfile?.Id ?? _settings.TargetDisplayId;
            var latest = DisplayProfiles.Discover();
            if (!latest.Any(d => d.Id == selected) && !string.IsNullOrEmpty(selectedProfile?.HardwareId))
            {
                var match = latest.Where(d => !string.IsNullOrEmpty(selectedProfile.EdidIdentity)
                    ? d.EdidIdentity == selectedProfile.EdidIdentity
                    : d.HardwareId == selectedProfile.HardwareId).ToArray();
                if (match.Length == 1) selected = match[0].Id;
            }
            bool changed = latest.Count != _displays.Count ||
                latest.Any(n => !_displays.Any(o => o.Id == n.Id && o.DeviceName == n.DeviceName && o.HardwareId == n.HardwareId
                    && o.EdidIdentity == n.EdidIdentity && o.Online == n.Online && o.PhysicalX == n.PhysicalX && o.PhysicalY == n.PhysicalY
                    && o.PhysicalWidth == n.PhysicalWidth && o.PhysicalHeight == n.PhysicalHeight
                    && o.DpiX == n.DpiX && o.DpiY == n.DpiY && o.OrientationDegrees == n.OrientationDegrees));
            if (!changed && !force) return;
            if (GameInputSuspended)
            {
                CancelWizard(restore:true);
                LidarStatus.Text = "A kijelző elrendezése megváltozott; indítsd újra a kalibrációt.";
            }
            _displays = latest;
            PersistDetectedDisplayProfiles();
            _settings.TargetDisplayId = selected;
            RefreshDisplayList();
            SaveHostSettings();
            UpdateFullDisplayProjectionFields();
            if (int.TryParse(ProjectionW.Text, out var currentWidth) && int.TryParse(ProjectionH.Text, out var currentHeight))
            {
                _settings.ProjectionWidth = currentWidth;
                _settings.ProjectionHeight = currentHeight;
                if (_settings.ProjectionUseFullDisplay) _settings.ProjectionOffsetX = _settings.ProjectionOffsetY = 0;
            }
            RefreshActiveCalibrationGeometry();
            var target = _displays.FirstOrDefault(d => d.Id == selected);
            if ((target is null || !target.Online) && (_webProjection is not null || _externalGame.IsRunning || _projectionCalibration is not null))
            {
                if (_projectionCalibration is not null)
                {
                    CancelWizard(restore:true);
                }
                if (_webProjection is not null) CloseWebProjection();
                if (_externalGame.IsRunning)
                {
                    _externalGame.Stop(); // Attached programs are detached, not terminated.
                    CloseExternalProjection();
                    ExternalPreviewPanel.Visibility = Visibility.Collapsed;
                    ExternalPreviewImage.Source = null;
                }
                _activeSource = null;
                UpdateApplicationControls();
                GameStatus.Text = "A kiválasztott kijelző levált. A vetítés leállt.";
            }
            else if (_webProjection is not null || _externalGame.IsRunning)
            {
                try { ApplyProjectionToRunningGame(); }
                catch (Exception ex) { GameStatus.Text = "Kijelzőváltozás: " + ex.Message; }
            }
        }
        catch (Exception ex) { GameStatus.Text = "Kijelzőfelderítés: " + ex.Message; }
        finally { _refreshingDisplays = false; }
    }

    private void RefreshDisplays_Click(object sender, RoutedEventArgs e)
    {
        RefreshDetectedDisplays(force: true);
        GameStatus.Text = "A Windows kijelzőlistája frissítve.";
    }

    private void ExternalMouseModeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready) return;
        var mode = (ExternalMouseMode)Math.Clamp(ExternalMouseModeCombo.SelectedIndex, 0, 2);
        _externalGame.MouseMode = mode == ExternalMouseMode.NamedPipe ? ExternalMouseMode.Background : mode;
        _settings.MouseMode = mode;
        ActiveInputModeText.Text = "Kiválasztott kommunikáció: " + InputModeLabel(mode);
        try
        {
            _settings.Save();
            GameStatus.Text = "Kommunikáció kiválasztva: " + InputModeLabel(mode);
        }
        catch (Exception ex) { GameStatus.Text = "Egérmód mentése: " + ex.Message; }
    }

    private void SaveSettings_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (!int.TryParse(GameW.Text, out var gw) || !int.TryParse(GameH.Text, out var gh)
                || !int.TryParse(ProjectionW.Text, out var pw) || !int.TryParse(ProjectionH.Text, out var ph)
                || Math.Min(Math.Min(gw, gh), Math.Min(pw, ph)) <= 0) throw new ArgumentException("Érvénytelen képméret.");
            if (!int.TryParse(ProjectionOffsetX.Text, out var ox) || !int.TryParse(ProjectionOffsetY.Text, out var oy))
                throw new ArgumentException("Érvénytelen vetítési X/Y eltolás.");
            if (DisplayCombo.SelectedItem is DisplayProfile d && d.Online)
                ProjectionGeometry.Placement(d, pw, ph, ox, oy);
            var geometryChanged = _settings.ProjectionWidth != pw || _settings.ProjectionHeight != ph
                || _settings.ProjectionOffsetX != ox || _settings.ProjectionOffsetY != oy;
            if (geometryChanged && GameInputSuspended)
                CancelCalibration_Click(sender, e);
            _settings.GameWidth = gw; _settings.GameHeight = gh;
            _settings.ProjectionWidth = pw; _settings.ProjectionHeight = ph;
            _settings.ProjectionUseFullDisplay = FullDisplayProjectionCheck.IsChecked == true;
            _settings.ProjectionOffsetX = ox; _settings.ProjectionOffsetY = oy;
            if (!_settings.ProjectionUseFullDisplay) RememberCustomProjection();
            // Same-aspect resolution changes preserve calibration after rescaling.
            _settings.MouseMode = (ExternalMouseMode)Math.Clamp(ExternalMouseModeCombo.SelectedIndex, 0, 2);
            _externalGame.MouseMode = _settings.MouseMode == ExternalMouseMode.NamedPipe ? ExternalMouseMode.Background : _settings.MouseMode;
            _settings.PreviewMode = (ImageFitMode)Math.Max(0, PreviewMode.SelectedIndex);
            _settings.ProjectionMode = (ImageFitMode)Math.Max(0, ProjectionMode.SelectedIndex);
            if ((_webProjection is not null || _externalGame.IsRunning)
                && DisplayCombo.SelectedItem is DisplayProfile activeDisplay)
                ProjectionGeometry.Placement(activeDisplay, pw, ph, ox, oy);
            _settings.Save();
            if (geometryChanged) RefreshActiveCalibrationGeometry();
            ApplyPreviewStretch();
            ApplyProjectionToRunningGame();
            GameStatus.Text = "Beállítások mentve, a vetítési geometria alkalmazva.";
        }
        catch (Exception ex) { GameStatus.Text = ex.Message; }
    }
    private void RememberCustomProjection()
    {
        if (int.TryParse(ProjectionW.Text, out int w) && w > 0 && int.TryParse(ProjectionH.Text, out int h) && h > 0
            && int.TryParse(ProjectionOffsetX.Text, out int x) && int.TryParse(ProjectionOffsetY.Text, out int y))
        {
            _settings.CustomProjectionWidth = w; _settings.CustomProjectionHeight = h;
            _settings.CustomProjectionOffsetX = x; _settings.CustomProjectionOffsetY = y;
        }
    }

    private void FullDisplayProjectionChanged(object sender, RoutedEventArgs e)
    {
        if (!_ready || _updatingProjection) return;
        _updatingProjection = true;
        try
        {
            if (FullDisplayProjectionCheck.IsChecked == true && !_settings.ProjectionUseFullDisplay)
                RememberCustomProjection();
            else if (OffsetProjectionRadio.IsChecked == true && _settings.ProjectionUseFullDisplay)
            {
                ProjectionW.Text = _settings.CustomProjectionWidth.ToString();
                ProjectionH.Text = _settings.CustomProjectionHeight.ToString();
                ProjectionOffsetX.Text = _settings.CustomProjectionOffsetX.ToString();
                ProjectionOffsetY.Text = _settings.CustomProjectionOffsetY.ToString();
            }
            UpdateFullDisplayProjectionFields();
            SaveSettings_Click(sender, e);
        }
        finally { _updatingProjection = false; }
    }
    private void ProjectionField_Commit(object sender, RoutedEventArgs e)
    {
        if (_ready && !_updatingProjection && FullDisplayProjectionCheck.IsChecked != true)
            SaveSettings_Click(sender, e);
    }
    private void ProjectionField_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Enter) { ProjectionField_Commit(sender, e); e.Handled = true; }
    }
    private void ProjectionMode_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_ready && !_updatingProjection) SaveSettings_Click(sender, e);
    }

    private void UpdateFullDisplayProjectionFields()
    {
        if (FullDisplayResolution is null || FullDisplayProjectionCheck is null) return;
        var d = DisplayCombo.SelectedItem as DisplayProfile;
        FullDisplayResolution.Text = d is { Online: true }
            ? $"Kijelző: {d.PhysicalWidth} × {d.PhysicalHeight} px"
            : "Kijelző: nem elérhető";
        bool full = FullDisplayProjectionCheck.IsChecked == true;
        ProjectionW.IsReadOnly = full;
        ProjectionH.IsReadOnly = full;
        ProjectionW.IsEnabled = !full;
        ProjectionH.IsEnabled = !full;
        ProjectionOffsetX.IsEnabled = !full;
        ProjectionOffsetY.IsEnabled = !full;
        if (full && d is { Online: true })
        {
            ProjectionW.Text = d.PhysicalWidth.ToString();
            ProjectionH.Text = d.PhysicalHeight.ToString();
            ProjectionOffsetX.Text = "0";
            ProjectionOffsetY.Text = "0";
        }
    }

    private void ApplyPreviewStretch()
    {
        var mode = _settings.PreviewMode;
        var stretch = mode switch
        {
            ImageFitMode.Fill => Stretch.UniformToFill,
            ImageFitMode.Stretch => Stretch.Fill,
            _ => Stretch.Uniform
        };
        ExternalPreviewImage.Stretch = stretch;
        WebProjectionPreviewImage.Stretch = stretch;
        ExternalPreviewPanel.ClipToBounds = true;
        WebProjectionPreviewPanel.ClipToBounds = true;
    }

    private void ApplyProjectionToRunningGame()
    {
        if (_webProjection is null && !_externalGame.IsRunning) return;
        if (DisplayCombo.SelectedItem is not DisplayProfile display || !display.Online)
            throw new InvalidOperationException("Válassz aktív kijelzőt.");
        if (_webProjection is not null)
            _webProjection.Reconfigure(display, _settings.ProjectionWidth, _settings.ProjectionHeight,
                _settings.ProjectionOffsetX, _settings.ProjectionOffsetY,
                _settings.GameWidth, _settings.GameHeight, _settings.ProjectionMode);
        if (_externalGame.IsRunning && !_externalGame.IsAttached && !_externalGame.Relocate(display, _settings.ProjectionWidth,
            _settings.ProjectionHeight, _settings.ProjectionOffsetX, _settings.ProjectionOffsetY))
            throw new InvalidOperationException("A külső játékablak áthelyezése sikertelen.");
        UpdateExternalProjection();
    }

    private void ApplyProjection_Click(object sender, RoutedEventArgs e)
    {
        SaveSettings_Click(sender, e);
    }

    private PixelRect CurrentProjectionRectangle()
    {
        if (DisplayCombo.SelectedItem is not DisplayProfile display || !display.Online)
            throw new InvalidOperationException("Válassz aktív célkijelzőt.");
        if (!int.TryParse(ProjectionW.Text, out var width) || !int.TryParse(ProjectionH.Text, out var height)
            || !int.TryParse(ProjectionOffsetX.Text, out var ox) || !int.TryParse(ProjectionOffsetY.Text, out var oy))
            throw new InvalidOperationException("Érvénytelen vetítési méretek vagy eltolás.");
        var visible = ProjectionGeometry.VisiblePart(display, ProjectionGeometry.Placement(display, width, height, ox, oy));
        if (visible.Width == 0 || visible.Height == 0) throw new InvalidOperationException("A vetítési terület nem látható a célkijelzőn.");
        return visible;
    }

    private void SaveProjectionScreenshot_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var file = ProjectionRecorder.SaveScreenshot(CurrentProjectionRectangle(),
                MiniGameResultLog.NewMediaPath("Screenshots", ".png"));
            MiniGameResultLog.AppendMedia(file, CurrentGameLabel(), false);
            GameStatus.Text = "PNG mentve: " + file;
        }
        catch (Exception ex) { GameStatus.Text = "Képernyőmentés: " + ex.Message; }
    }

    private void StartProjectionVideo_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            _recordedVideoPath = _projectionRecorder.Start(CurrentProjectionRectangle(), outputPath:
                MiniGameResultLog.NewMediaPath("Videos", ".mp4"));
            StartVideoButton.IsEnabled = false;
            StopVideoButton.IsEnabled = true; StartVideoButton.Visibility = Visibility.Collapsed; StopVideoButton.Visibility = Visibility.Visible;
            GameStatus.Text = "Videófelvétel folyamatban: " + _recordedVideoPath;
        }
        catch (Exception ex) { GameStatus.Text = "Videó indítása: " + ex.Message; }
    }

    private async void StopProjectionVideo_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await _projectionRecorder.StopAsync();
            if (_recordedVideoPath is not null && System.IO.File.Exists(_recordedVideoPath))
                MiniGameResultLog.AppendMedia(_recordedVideoPath, CurrentGameLabel(), true);
            GameStatus.Text = "Videó mentve: " + _recordedVideoPath;
        }
        catch (Exception ex) { GameStatus.Text = "Videó leállítása: " + ex.Message; }
        finally
        {
            StartVideoButton.IsEnabled = true;
            StopVideoButton.IsEnabled = false; StartVideoButton.Visibility = Visibility.Visible; StopVideoButton.Visibility = Visibility.Collapsed;
        }
    }

    private void OpenCaptureFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            System.IO.Directory.CreateDirectory(MiniGameResultLog.TeamDirectory);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                "explorer.exe", $"\"{MiniGameResultLog.TeamDirectory}\"") { UseShellExecute = true });
        }
        catch (Exception ex) { GameStatus.Text = "Mentések mappája: " + ex.Message; }
    }

    private void RunningGames_DropDownOpened(object? sender, EventArgs e) => FindRunningGames_Click(this, new RoutedEventArgs());
    private void FindRunningGames_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var selected = RunningGamesCombo.SelectedItem as RunningGameWindow;
            var windows = RunningGameWindows.Discover();
            RunningGamesCombo.ItemsSource = windows;
            RunningGamesCombo.SelectedItem = windows.FirstOrDefault(w => selected is not null && w.ProcessId == selected.ProcessId && w.Handle == selected.Handle);
            GameStatus.Text = $"{windows.Count} látható, saját ablakkal rendelkező alkalmazás.";
        }
        catch (Exception ex) { GameStatus.Text = "Ablakok keresése: " + ex.Message; }
    }

    private void ApplicationType_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready) return;
        _settings.SourceKind = SelectedSource;
        SaveHostSettings();
        UpdateApplicationControls();
    }
    private void ApplicationSelection_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready) return;
        if (MiniGamesCombo.SelectedItem is MiniGameEntry game)
        { _settings.LastMiniGameId = game.Id; SaveHostSettings(); }
        UpdateApplicationControls();
    }
    private void UpdateApplicationControls()
    {
        if (!_ready) return;
        var source = SelectedSource;
        UrlCombo.Visibility = source == GameSourceKind.Web ? Visibility.Visible : Visibility.Collapsed;
        MiniGamesCombo.Visibility = source == GameSourceKind.MiniGame ? Visibility.Visible : Visibility.Collapsed;
        RunningGamesCombo.Visibility = source == GameSourceKind.Application ? Visibility.Visible : Visibility.Collapsed;
        WallGamesPathText.Visibility = source == GameSourceKind.WallGames ? Visibility.Visible : Visibility.Collapsed;
        WallGamesPathText.ToolTip = EasyWallPaths.WallGamesExecutable;
        WallGamesQuickButton.IsEnabled = !_applicationBusy && !GameInputSuspended;
        ApplicationStartButton.Content = source == GameSourceKind.Application ? "Kapcsolódás" : "Indítás";
        ApplicationStopButton.Content = (_activeSource ?? source) == GameSourceKind.Application ? "Leválasztás" : "Leállítás";
        ApplicationStartButton.IsEnabled = !_applicationBusy && !GameInputSuspended;
        ApplicationStopButton.IsEnabled = !_applicationBusy && !GameInputSuspended && _activeSource.HasValue;
        ApplicationNameText.Text = _activeSource.HasValue ? _activeApplicationName :
            source switch
            {
                GameSourceKind.MiniGame => (MiniGamesCombo.SelectedItem as MiniGameEntry)?.Name ?? "–",
                GameSourceKind.Application => (RunningGamesCombo.SelectedItem as RunningGameWindow)?.Title ?? "–",
                GameSourceKind.WallGames => "WallGames",
                _ => "–"
            };
        UpdateIdlePreview();
    }

    /// <summary>A márkakép csak üres előnézetben látszik. A WebView2 külön HWND-ben rajzol,
    /// ezért ilyenkor valóban elrejtjük, nem csupán WPF-elemet teszünk fölé.
    /// Aktív játék esetén a meglévő böngésző / tükröző életciklus változatlan.</summary>
    private void UpdateIdlePreview()
    {
        bool noGame = !_activeSource.HasValue;
        IdlePreview.Visibility = noGame && !_applicationBusy && !GameInputSuspended
            ? Visibility.Visible : Visibility.Collapsed;
        if (noGame)
        {
            Browser.Visibility = Visibility.Collapsed;
            // Megszakadó indítás után sem maradhat régi játék-előnézet a logó alatt.
            if (!_applicationBusy)
            {
                ExternalPreviewPanel.Visibility = Visibility.Collapsed;
                WebProjectionPreviewPanel.Visibility = Visibility.Collapsed;
            }
        }
    }

    private async void UrlCombo_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Enter) { e.Handled = true; await StartSelectedApplicationAsync(); }
    }
    private async void StartApplication_Click(object sender, RoutedEventArgs e) => await StartSelectedApplicationAsync();
    private async Task StartSelectedApplicationAsync()
    {
        if (_applicationBusy || _closingHost || GameInputSuspended) return;
        var source = SelectedSource;
        if (source == GameSourceKind.WallGames && _activeSource == source && _externalGame.IsRunning)
        { GameStatus.Text = "A WallGames már fut és csatlakoztatva van."; return; }
        var mini = MiniGamesCombo.SelectedItem as MiniGameEntry;
        if (source == GameSourceKind.MiniGame && (mini is null || !File.Exists(mini.EntryPath)))
        { GameStatus.Text = "Válassz elérhető minijátékot."; return; }
        if (source == GameSourceKind.Application && RunningGamesCombo.SelectedItem is not RunningGameWindow)
        { GameStatus.Text = "Válassz futó alkalmazást."; return; }
        var url = source == GameSourceKind.MiniGame ? new Uri(mini!.EntryPath).AbsoluteUri : UrlCombo.Text.Trim();
        if (source == GameSourceKind.Web && (!Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https")))
        { GameStatus.Text = "Érvényes HTTP/HTTPS webcím szükséges."; return; }
        _applicationBusy = true;
        UpdateApplicationControls();
        try
        {
            StopActiveApplication();
            if (source == GameSourceKind.Application)
            {
                AttachRunningGame_Click(this, new RoutedEventArgs());
                if (_externalGame.IsRunning)
                { _activeSource = source; _activeApplicationName = (RunningGamesCombo.SelectedItem as RunningGameWindow)!.Title; }
            }
            else if (source == GameSourceKind.WallGames)
            {
                _activeSource = source;
                _activeApplicationName = "WallGames";
                if (DisplayCombo.SelectedItem is not DisplayProfile { Online: true })
                    throw new InvalidOperationException("Válassz aktív kijelzőt a WallGames számára.");
                // A native full-screen game uses the entire physical display, never a mirror with bars.
                FullDisplayProjectionCheck.IsChecked = true;
                await StartWallGamesAsync();
            }
            else
            {
                _activeSource = source;
                _activeMiniGameId = source == GameSourceKind.MiniGame ? mini!.Id : null;
                _activeApplicationName = source == GameSourceKind.MiniGame ? mini!.Name : url;
                _activeWebUrl = url;
                await StartWebAsync(url);
            }
            EnableLidarClicksIfCalibrated();
        }
        catch (Exception ex) { StopActiveApplication(); GameStatus.Text = "Indítás: " + ex.Message; }
        finally { _applicationBusy = false; UpdateApplicationControls(); }
    }
    private void StopApplication_Click(object sender, RoutedEventArgs e) { if (!GameInputSuspended) StopActiveApplication(); }
    private void StopActiveApplication()
    {
        Interlocked.Increment(ref _inputGeneration);
        if (_externalGame.IsAttached) DetachRunningGame_Click(this, new RoutedEventArgs());
        CloseOwnedWallGames();
        _lastWallGamesDisplayId = null;
        if ((_activeSource is GameSourceKind.Web or GameSourceKind.MiniGame) || _webProjection is not null)
            StopMiniGame_Click(this, new RoutedEventArgs());
        _activeSource = null; _activeMiniGameId = null; _activeWebUrl = null; _activeApplicationName = "";
        UpdateApplicationControls();
    }

    private void AttachRunningGame_Click(object sender, RoutedEventArgs e)
    {
        if (RunningGamesCombo.SelectedItem is not RunningGameWindow target)
        { GameStatus.Text = "Előbb nyomd meg a Futó programok keresése gombot, majd válassz egy programot."; return; }
        try
        {
            AttachExternalGame(target);
        }
        catch (Exception ex) { if (_externalGame.IsAttached) _externalGame.Detach(); CloseExternalProjection(); GameStatus.Text = "Csatlakozás sikertelen: " + ex.Message; }
    }

    private void AttachExternalGame(RunningGameWindow target)
    {
        if (_externalGame.IsRunning)
            throw new InvalidOperationException("Már fut vagy csatlakoztatva van egy játék. Előbb zárd be vagy válaszd le.");
        CloseWebProjection();
        _embeddedBuiltInGame = false;
        _gameInputTracker.Reset();
        _externalGame.Attach(target);
        if (Browser.CoreWebView2 is not null) Browser.CoreWebView2.Navigate("about:blank");
        Browser.Visibility = Visibility.Collapsed;
        WebProjectionPreviewPanel.Visibility = Visibility.Collapsed;
        ExternalPreviewPanel.Visibility = Visibility.Visible;
        _previewErrorReported = false;
        UpdateExternalProjection();
        GameStatus.Text = $"Csatlakozva: {target.ProcessName} (PID {target.ProcessId}). Az eredeti ablak változatlan helyen fut; a LiDAR és az előnézet kattintásai oda mennek.";
    }

    private async void WallGamesQuick_Click(object sender, RoutedEventArgs e)
    {
        if (_applicationBusy || GameInputSuspended) return;
        ApplicationTypeCombo.SelectedIndex = (int)GameSourceKind.WallGames;
        await StartSelectedApplicationAsync();
    }

    private async Task StartWallGamesAsync()
    {
        var path = EasyWallPaths.WallGamesExecutable;
        if (!File.Exists(path)) throw new FileNotFoundException("A WallGames nem található. Telepítsd az EasyWall csomagot, vagy készíts Unity Windows Release buildet.", path);
        Directory.CreateDirectory(EasyWallPaths.TeamsRoot);
        Process? process = null;
        foreach (var candidate in Process.GetProcessesByName(System.IO.Path.GetFileNameWithoutExtension(path)))
        {
            try
            {
                if (process is null && string.Equals(candidate.MainModule?.FileName, path, StringComparison.OrdinalIgnoreCase))
                { process = candidate; continue; }
            }
            catch { /* An inaccessible process is not our game. */ }
            candidate.Dispose();
        }
        if (process is null)
        {
            var start = new ProcessStartInfo(path) { WorkingDirectory = System.IO.Path.GetDirectoryName(path)!, UseShellExecute = false };
            start.ArgumentList.Add("-screen-fullscreen"); start.ArgumentList.Add("1");
            start.ArgumentList.Add("-window-mode"); start.ArgumentList.Add("borderless");
            if (DisplayCombo.SelectedItem is DisplayProfile { Online: true } target)
            {
                start.Environment["EASYWALL_DISPLAY_WORKAREA"] = FormattableString.Invariant(
                    $"{target.WorkX};{target.WorkY};{target.WorkWidth};{target.WorkHeight}");
                var index = Array.FindIndex(System.Windows.Forms.Screen.AllScreens, screen =>
                    string.Equals(screen.DeviceName, target.DeviceName, StringComparison.OrdinalIgnoreCase));
                if (index >= 0)
                    start.Environment["EASYWALL_DISPLAY_INDEX"] = index.ToString(CultureInfo.InvariantCulture);
            }
            start.Environment["EASYWALL_TEAMS_ROOT"] = EasyWallPaths.TeamsRoot;
            start.Environment["EASYWALL_ACTIVE_TEAM"] = _settings.ActiveTeam;
            process = Process.Start(start) ?? throw new InvalidOperationException("A WallGames indítása sikertelen.");
            _ownedWallGames = process;
        }
        try
        {
            _wallGamesDisplaySyncAfter = DateTimeOffset.UtcNow.AddSeconds(3);
            GameStatus.Text = "WallGames indítása, várakozás a játékablakra…";
            var deadline = DateTime.UtcNow.AddSeconds(40);
            while (DateTime.UtcNow < deadline)
            {
                if (process.HasExited) throw new InvalidOperationException("A WallGames indítás közben bezárult.");
                var window = RunningGameWindows.Discover().FirstOrDefault(w => w.ProcessId == process.Id);
                if (window is not null)
                {
                    ExternalMouseModeCombo.SelectedIndex = (int)ExternalMouseMode.NamedPipe;
                    AttachExternalGame(window);
                    GameStatus.Text = "WallGames csatlakoztatva – natív teljes képernyő, Named Pipe (Unity).";
                    return;
                }
                await Task.Delay(250);
            }
            throw new TimeoutException("A WallGames játékablaka nem jelent meg 40 másodpercen belül.");
        }
        finally { if (!ReferenceEquals(process, _ownedWallGames)) process.Dispose(); }
    }

    private void CloseOwnedWallGames()
    {
        var process = _ownedWallGames;
        _ownedWallGames = null;
        if (process is null) return;
        try { if (!process.HasExited) process.CloseMainWindow(); }
        catch (InvalidOperationException) { }
        finally { process.Dispose(); }
    }

    private void Help_Click(object sender, RoutedEventArgs e) => new EasyWallHelpWindow { Owner = this }.ShowDialog();

    private void DetachRunningGame_Click(object sender, RoutedEventArgs e)
    {
        if (!_externalGame.IsAttached)
        { GameStatus.Text = "Nincs csatlakoztatott külső játék."; return; }
        _externalGame.Detach();
        CloseExternalProjection();
        ExternalPreviewPanel.Visibility = Visibility.Collapsed;
        ExternalPreviewImage.Source = null;
        if (_webProjection is null) Browser.Visibility = Visibility.Visible;
        GameStatus.Text = "Leválasztva. A külső játék tovább fut, változatlan helyen.";
    }

    private static string InputModeLabel(ExternalMouseMode mode) => mode switch
    {
        ExternalMouseMode.NamedPipe => "Named Pipe (Unity)",
        ExternalMouseMode.WindowsMouse => "Windows-egér",
        _ => "Háttérkattintás"
    };
    private ExternalMouseMode SelectedInputMode => (ExternalMouseMode)Math.Clamp(ExternalMouseModeCombo.SelectedIndex, 0, 2);
    private void ReportInputMode(string description) => ActiveInputModeText.Text = "Aktív kommunikáció: " + description;
    private async void TestExternalClick_Click(object sender, RoutedEventArgs e)
    {
        if (GameInputSuspended) return;
        if (!_externalGame.IsRunning)
        {
            InputTestStatus.Text = "Előbb csatlakozz egy futó programhoz.";
            return;
        }
        try
        {
            bool pipe = SelectedInputMode == ExternalMouseMode.NamedPipe;
            long generation = Interlocked.Read(ref _inputGeneration);
            bool sent = pipe && await TrySendUnityHitAsync(.5, .5, () => !GameInputSuspended && Interlocked.Read(ref _inputGeneration)==generation);
            ReportInputMode(pipe ? (sent ? "Named Pipe – elküldve" : "Named Pipe – sikertelen") : InputModeLabel(SelectedInputMode));
            var result = pipe ? (sent ? "Named Pipe: teszttalálat elküldve (feldolgozás nem igazolt)." : "Named Pipe nem érhető el.")
                : _externalGame.TestClick(.5, .5);
            InputTestStatus.Text = result;
            GameStatus.Text = result;
        }
        catch (Exception ex) { InputTestStatus.Text = "Teszt hiba: " + ex.Message; }
    }

    private void RefreshTeamList()
    {
        _refreshingTeams = true;
        try
        {
            Directory.CreateDirectory(MiniGameResultLog.RootDirectory);
            TeamCombo.ItemsSource = Directory.EnumerateDirectories(MiniGameResultLog.RootDirectory)
                .Select(System.IO.Path.GetFileName).OrderBy(x => x).ToList();
            TeamCombo.SelectedItem = MiniGameResultLog.TeamName;
            TeamCombo.Text = MiniGameResultLog.TeamName;
        }
        finally { _refreshingTeams = false; }
    }
    private bool ActivateTeam(string? name, bool create)
    {
        if (string.IsNullOrWhiteSpace(name)) return false;
        name = name.Trim();
        if (string.Equals(name, MiniGameResultLog.TeamName, StringComparison.Ordinal)) return true;
        if (!create && !TeamCombo.Items.OfType<string>().Contains(name, StringComparer.CurrentCultureIgnoreCase)) return false;
        try
        {
            if (_projectionRecorder.IsRecording) throw new InvalidOperationException("Videófelvétel közben nem lehet csapatot váltani.");
            MiniGameResultLog.SetTeam(name);
            _settings.ActiveTeam = MiniGameResultLog.TeamName;
            SaveHostSettings();
            RefreshTeamList();
            ApplyActiveTeamConfiguration();
            GameStatus.Text = "Aktív csapat: " + MiniGameResultLog.TeamName;
            return true;
        }
        catch (Exception ex) { GameStatus.Text = "Csapat kiválasztása: " + ex.Message; RefreshTeamList(); return false; }
    }
    private void ApplyActiveTeamConfiguration()
    {
        if (_activeMiniGameId is not string gameId) return;
        var json = TeamGameProfiles.BuildConfigJson(gameId);
        if (_webProjection is not null) _webProjection.UpdateGameConfiguration(json);
        else if (_embeddedBuiltInGame && Browser.CoreWebView2 is not null) Browser.CoreWebView2.PostWebMessageAsJson(json);
    }
    private void Team_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_ready && !_refreshingTeams && TeamCombo.SelectedItem is string name) ActivateTeam(name, false);
    }
    private void Team_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Enter) ActivateTeam(TeamCombo.Text, false);
    }
    private void Team_FocusLost(object sender, System.Windows.Input.KeyboardFocusChangedEventArgs e)
    {
        if (_ready && !_refreshingTeams && !TeamCombo.IsKeyboardFocusWithin) ActivateTeam(TeamCombo.Text, false);
    }
    private void EditTeamRoster_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (!ActivateTeam(TeamCombo.Text, true)) return;
            new TeamRosterWindow { Owner = this }.ShowDialog();
            ApplyActiveTeamConfiguration();
        }
        catch (Exception ex) { GameStatus.Text = "Csapattagok: " + ex.Message; }
    }

    private static string GameVirtualUrl(Uri fileUri)
    {
        var gameId = System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(fileUri.LocalPath));
        return "https://easywall-games.local/" + Uri.EscapeDataString(gameId ?? string.Empty) + "/index.html";
    }
    private string? ActiveGameId() => _activeMiniGameId;
    private void ProcessGameMessage(string json)
    {
        if (_activeSource != GameSourceKind.MiniGame) return;
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("type", out var type) && type.GetString() == "game-settings")
            {
                var gameId = ActiveGameId();
                if (gameId is null) return;
                var settings = TeamGameProfiles.LoadGame(gameId);
                var root = doc.RootElement;
                if (root.TryGetProperty("balloonSize", out var size)) settings.BalloonSize = size.GetInt32();
                if (root.TryGetProperty("balloonShape", out var shape)) settings.BalloonShape = shape.GetInt32();
                if (root.TryGetProperty("burstSize", out var burst)) settings.BurstSize = burst.GetInt32();
                if (root.TryGetProperty("selectedPlayers", out var selected) && selected.ValueKind == System.Text.Json.JsonValueKind.Array)
                    settings.SelectedPlayers = selected.EnumerateArray().Select(p => p.GetString() ?? "").Where(p => p.Length > 0).ToList();
                TeamGameProfiles.SaveGame(gameId, settings);
                return;
            }
            HandleMiniGameResult(json);
        }
        catch (Exception ex) { GameStatus.Text = "Játékbeállítás mentési hiba: " + ex.Message; }
    }
    private string CurrentGameLabel() => _activeApplicationName.Length == 0 ? "EasyWall játék" : _activeApplicationName;

    private void StopMiniGame_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            CloseWebProjection();
            _embeddedBuiltInGame = false;
            _gameInputTracker.Reset();
            if (Browser.CoreWebView2 is not null) Browser.CoreWebView2.Navigate("about:blank");
            WebProjectionPreviewPanel.Visibility = Visibility.Collapsed;
            Browser.Visibility = Visibility.Visible;
            GameStatus.Text = "Játék leállítva.";
        }
        catch (Exception ex) { GameStatus.Text = "Leállítási hiba: " + ex.Message; }
    }
    private void OpenMiniGameLog_Click(object sender, RoutedEventArgs e)
    {
        new MiniGameLogWindow { Owner = this }.Show();
    }
    private void BrowserMiniGameMessageReceived(object? sender, Microsoft.Web.WebView2.Core.CoreWebView2WebMessageReceivedEventArgs e)
        => ProcessGameMessage(e.WebMessageAsJson);
    private void HandleMiniGameResult(string json)
    {
        try
        {
            MiniGameResultLog.Append(json);
            GameStatus.Text = "Játékeredmény naplózva: " + MiniGameResultLog.FilePath;
        }
        catch (Exception ex) { GameStatus.Text = "Eredménynapló hiba: " + ex.Message; }
    }

    private async Task StartWebAsync(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || (uri.Scheme != "https" && uri.Scheme != "http"
                && !(uri.IsFile && MiniGameCatalog.Discover().Any(game => string.Equals(
                    System.IO.Path.GetFullPath(uri.LocalPath), System.IO.Path.GetFullPath(game.EntryPath),
                    StringComparison.OrdinalIgnoreCase)))))
        throw new ArgumentException("HTTP/HTTPS URL vagy beépített minijáték szükséges.");
        try
        {
            if (_externalGame.IsRunning)
                throw new InvalidOperationException("Előbb válaszd le a külső játékot.");
            ExternalPreviewPanel.Visibility = Visibility.Collapsed;
            _embeddedBuiltInGame = uri.IsFile && MirrorCheck.IsChecked != true;
            _gameInputTracker.Reset();
            if (MirrorCheck.IsChecked == true)
            {
                if (DisplayCombo.SelectedItem is not DisplayProfile display || !display.Online)
                    throw new InvalidOperationException("Válassz csatlakoztatott célkijelzőt.");
                if (!int.TryParse(ProjectionW.Text, out var pw) || !int.TryParse(ProjectionH.Text, out var ph)
                    || pw <= 0 || ph <= 0) throw new ArgumentException("Érvénytelen vetítési méret.");
                CloseWebProjection();
                MirrorCheck.IsChecked = true; // Reload keeps the user's projection request.
                // Stop any previously embedded web game: only the projected instance runs.
                if (Browser.CoreWebView2 is not null) Browser.CoreWebView2.Navigate("about:blank");
                if (!int.TryParse(ProjectionOffsetX.Text, out var ox) || !int.TryParse(ProjectionOffsetY.Text, out var oy)
                    || !int.TryParse(GameW.Text, out var gw) || !int.TryParse(GameH.Text, out var gh)
                    || gw <= 0 || gh <= 0) throw new ArgumentException("Érvénytelen vetítési beállítás.");
                _settings.ProjectionWidth = pw; _settings.ProjectionHeight = ph;
                _settings.ProjectionOffsetX = ox; _settings.ProjectionOffsetY = oy;
                _settings.GameWidth = gw; _settings.GameHeight = gh;
                _settings.ProjectionMode = (ImageFitMode)Math.Max(0, ProjectionMode.SelectedIndex);
                _webProjection = new WebProjectionWindow(display, pw, ph, ox, oy, gw, gh, _settings.ProjectionMode);
                var opened = _webProjection;
                _webProjection.Closed += (_, _) =>
                {
                    if (!ReferenceEquals(_webProjection, opened)) return;
                    _webProjection = null;
                    _activeSource = null; _activeMiniGameId = null;
                    UpdateApplicationControls();
                    WebProjectionPreviewPanel.Visibility = Visibility.Collapsed;
                    WebProjectionPreviewImage.Source = null;
                    if (GameInputSuspended) _browserBeforeCalibration=Visibility.Collapsed;
                    UpdateIdlePreview();
                };
                _webProjection.MiniGameResultReceived += ProcessGameMessage;
                _webProjection.DocumentTitleChanged += title => SetWebTitle(title);
                _webProjection.Show();
                if (uri.IsFile && ActiveGameId() is string projectedId)
                    _webProjection.SetGameConfiguration(TeamGameProfiles.BuildConfigJson(projectedId));
                await _webProjection.NavigateAsync(uri.IsFile ? GameVirtualUrl(uri) : uri.AbsoluteUri);
                Browser.Visibility = Visibility.Collapsed;
                WebProjectionPreviewPanel.Visibility = Visibility.Visible;
            }
            else
            {
                CloseWebProjection();
                WebProjectionPreviewPanel.Visibility = Visibility.Collapsed;
                Browser.Visibility = Visibility.Visible;
                await Browser.EnsureCoreWebView2Async();
                Browser.CoreWebView2.DocumentTitleChanged -= EmbeddedDocumentTitleChanged;
                Browser.CoreWebView2.DocumentTitleChanged += EmbeddedDocumentTitleChanged;
                Browser.CoreWebView2.WebMessageReceived -= BrowserMiniGameMessageReceived;
                Browser.CoreWebView2.WebMessageReceived += BrowserMiniGameMessageReceived;
                if (uri.IsFile)
                {
                    Browser.CoreWebView2.SetVirtualHostNameToFolderMapping(
                        "easywall-games.local", System.IO.Path.GetDirectoryName(System.IO.Path.GetDirectoryName(uri.LocalPath))!,
                        Microsoft.Web.WebView2.Core.CoreWebView2HostResourceAccessKind.Allow);
                }
                await WebProjectionWindow.NavigateAndWaitAsync(Browser.CoreWebView2, uri.IsFile ? GameVirtualUrl(uri) : uri.AbsoluteUri);
                if (uri.IsFile && ActiveGameId() is string embeddedId)
                    Browser.CoreWebView2.PostWebMessageAsJson(TeamGameProfiles.BuildConfigJson(embeddedId));
                SetWebTitle(Browser.CoreWebView2.DocumentTitle);
            }
            if (!uri.IsFile)
            {
                _settings.Url = url;
                _settings.UrlHistory.RemoveAll(x => x == url);
                _settings.UrlHistory.Insert(0, url);
                if (_settings.UrlHistory.Count > 30) _settings.UrlHistory.RemoveRange(30, _settings.UrlHistory.Count - 30);
                UrlCombo.Items.Refresh(); UrlCombo.Text = url;
            }
            SaveHostSettings();
            GameStatus.Text = "Játék betöltve.";
        }
        catch { throw; }
    }
    private void EmbeddedDocumentTitleChanged(object? sender, object e)
    {
        if (_webProjection is null && Browser.CoreWebView2 is { } core && core.Source != "about:blank") SetWebTitle(core.DocumentTitle);
    }
    private void SetWebTitle(string title)
    {
        if (_activeSource != GameSourceKind.Web || string.IsNullOrWhiteSpace(title)) return;
        _activeApplicationName = title;
        UpdateApplicationControls();
    }
    private bool _externalPreviewDragging;
    private bool TryPreviewPoint(System.Windows.FrameworkElement panel, System.Windows.Media.Imaging.BitmapSource? bitmap,
        System.Windows.Point point, out double x, out double y)
    {
        x = y = 0;
        if (bitmap is null || panel.ActualWidth <= 0 || panel.ActualHeight <= 0) return false;
        return ProjectionGeometry.TryTargetToSource(
            point.X / panel.ActualWidth, point.Y / panel.ActualHeight,
            bitmap.PixelWidth, bitmap.PixelHeight,
            Math.Max(1, (int)Math.Round(panel.ActualWidth)),
            Math.Max(1, (int)Math.Round(panel.ActualHeight)),
            _settings.PreviewMode, out x, out y);
    }
    private async void ExternalPreview_MouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (GameInputSuspended) return;
        if (!_externalGame.IsRunning || !TryPreviewPoint(ExternalPreviewPanel,
            ExternalPreviewImage.Source as System.Windows.Media.Imaging.BitmapSource,
            e.GetPosition(ExternalPreviewPanel), out var x, out var y)) return;
        // A Unity preview click is a discrete hit, exactly like a calibrated LiDAR impact.
        // Do not also synthesize a Windows mouse click, or the balloon could be hit twice.
        if (SelectedInputMode == ExternalMouseMode.NamedPipe)
        {
            long generation = Interlocked.Read(ref _inputGeneration);
            bool sent = await TrySendUnityHitAsync(x, y, () => !GameInputSuspended && Interlocked.Read(ref _inputGeneration)==generation);
            ReportInputMode(sent ? "Named Pipe – elküldve" : "Named Pipe – sikertelen");
            InputTestStatus.Text = sent ? "Előnézeti találat elküldve a Unitynek." : "Named Pipe nem érhető el; nem küldtem másik típusú kattintást.";
            e.Handled = true;
            return;
        }
        ReportInputMode(InputModeLabel(SelectedInputMode));
        _externalPreviewDragging = _externalGame.PointerClient(x, y, "down");
        if (_externalPreviewDragging) ExternalPreviewPanel.CaptureMouse();
        e.Handled = _externalPreviewDragging;
    }
    private void ExternalPreview_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (GameInputSuspended) return;
        if (!_externalPreviewDragging) return;
        if (TryPreviewPoint(ExternalPreviewPanel,
            ExternalPreviewImage.Source as System.Windows.Media.Imaging.BitmapSource,
            e.GetPosition(ExternalPreviewPanel), out var x, out var y))
            _externalGame.PointerClient(x, y, "move");
    }
    private void ExternalPreview_MouseUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (!_externalPreviewDragging) return;
        _externalPreviewDragging = false;
        if (TryPreviewPoint(ExternalPreviewPanel,
            ExternalPreviewImage.Source as System.Windows.Media.Imaging.BitmapSource,
            e.GetPosition(ExternalPreviewPanel), out var x, out var y))
            _externalGame.PointerClient(x, y, "up");
        _externalGame.ReleasePointer();
        ExternalPreviewPanel.ReleaseMouseCapture();
        e.Handled = true;
    }
    private void ExternalPreview_LostCapture(object sender, System.Windows.Input.MouseEventArgs e)
    {
        _externalPreviewDragging = false;
        _externalGame.ReleasePointer();
    }
    private async void MirrorChanged(object sender, RoutedEventArgs e)
    {
        if (!_ready || _applicationBusy || GameInputSuspended) return;
        try
        {
            if (_webProjection is not null)
            {
                if (MirrorCheck.IsChecked == true) { _webProjection.Show(); ApplyProjectionToRunningGame(); }
                else _webProjection.Hide();
            }
            else if (MirrorCheck.IsChecked == true && (_activeSource is GameSourceKind.Web or GameSourceKind.MiniGame) && _activeWebUrl is string url)
            {
                _applicationBusy = true; UpdateApplicationControls();
                await StartWebAsync(url);
            }
            // Attached programs retain their original windows; the projection mirror is managed separately.
            UpdateExternalProjection();
        }
        catch (Exception ex) { GameStatus.Text = "Megjelenítés: " + ex.Message; }
        finally { _applicationBusy = false; UpdateApplicationControls(); }
    }

    private void CloseWebProjection()
    {
        if (_webProjection is null) return;
        var window = _webProjection;
        _webProjection = null;
        window.Close();
    }
    private ExternalProjectionWindow? _externalProjection;
    private void CloseExternalProjection()
    {
        if (_externalProjection is null) return;
        var window = _externalProjection; _externalProjection = null;
        window.Close();
    }
    private void UpdateExternalProjection(bool reconfigure = true)
    {
        // WallGames renders directly on the native monitor; a second topmost replica would obscure it.
        if (_activeSource == GameSourceKind.WallGames)
        { CloseExternalProjection(); return; }
        if (MirrorCheck.IsChecked != true || !_externalGame.IsAttached)
        { CloseExternalProjection(); return; }
        if (DisplayCombo.SelectedItem is not DisplayProfile display || !display.Online)
        { CloseExternalProjection(); return; }
        var full = ProjectionGeometry.Placement(display, _settings.ProjectionWidth, _settings.ProjectionHeight,
            _settings.ProjectionOffsetX, _settings.ProjectionOffsetY);
        // A natív, a kívánt helyen lévő játékablak már maga a vetítés: nincs szükség másolásra.
        if (_externalGame.ClientRectangle() is PixelRect client && client == full)
        { CloseExternalProjection(); return; }
        if (_externalProjection is null)
        {
            _externalProjection = new ExternalProjectionWindow(display, full, _settings.ProjectionMode);
            _externalProjection.Show();
        }
        else if (reconfigure) _externalProjection.Reconfigure(display, full, _settings.ProjectionMode);
    }
    // Reflect a monitor change made in the Unity menu back into EasyWall's display/calibration selection.
    // Only switch on a real, full-monitor client change, not transient rectangles during the move.
    private void SyncWallGamesDisplay()
    {
        if (_activeSource != GameSourceKind.WallGames || GameInputSuspended || _applicationBusy ||
            DateTimeOffset.UtcNow < _wallGamesDisplaySyncAfter ||
            _externalGame.ClientRectangle() is not PixelRect client) return;
        var actual = _displays.FirstOrDefault(d => d.Online &&
            client == new PixelRect(d.PhysicalX, d.PhysicalY, d.PhysicalWidth, d.PhysicalHeight));
        if (actual is null || actual.Id == _lastWallGamesDisplayId) return;
        _lastWallGamesDisplayId = actual.Id;
        if (DisplayCombo.SelectedItem is DisplayProfile selected && selected.Id == actual.Id) return;
        InvalidatePendingHits();
        DisplayCombo.SelectedItem = actual;
        GameStatus.Text = $"WallGames kijelzője: {actual.Name} – {actual.PhysicalWidth}×{actual.PhysicalHeight} px; ellenőrizd a LiDAR kalibrációt.";
    }

    private bool ExternalProjectionOverlapsClient()
    {
        if (_externalProjection is null || _externalGame.ClientRectangle() is not PixelRect client
            || DisplayCombo.SelectedItem is not DisplayProfile display || !display.Online) return false;
        var full = ProjectionGeometry.Placement(display, _settings.ProjectionWidth, _settings.ProjectionHeight,
            _settings.ProjectionOffsetX, _settings.ProjectionOffsetY);
        var overlap = ProjectionGeometry.Intersection(client, ProjectionGeometry.VisiblePart(display, full));
        return overlap.Width > 0 && overlap.Height > 0;
    }
    private bool HasBuiltInGame => _webProjection?.IsBuiltInGame == true ||
        (_webProjection is null && _embeddedBuiltInGame && Browser.CoreWebView2 is not null);

    private void SendBuiltInInput(GameInputEvent input)
    {
        if (_webProjection is { IsBuiltInGame: true } projected)
            _ = projected.SendAsync(input);
        else if (_webProjection is null && _embeddedBuiltInGame && Browser.CoreWebView2 is { } embedded)
            embedded.PostWebMessageAsJson(System.Text.Json.JsonSerializer.Serialize(input.ToWebMessage()));
    }

    private readonly System.Threading.SemaphoreSlim _webInputGate = new(1, 1);
    private bool _webPreviewDragging;
    private double _lastWebX, _lastWebY;
    private async Task SendWebPointerAsync(double x, double y, string action)
    {
        var window = _webProjection;
        if (window is null || (GameInputSuspended && action != "up")) return;
        var generation = Interlocked.Read(ref _inputGeneration);
        await _webInputGate.WaitAsync();
        try { if (_webProjection == window && (action == "up" || (!GameInputSuspended && generation == Interlocked.Read(ref _inputGeneration)))) await window.PointerAsync(x,y,action); }
        catch (Exception ex) { GameStatus.Text = "Webes egér: " + ex.Message; }
        finally { _webInputGate.Release(); }
    }
    private async void WebProjectionPreview_MouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (GameInputSuspended) return;
        if (_webProjection is null || !TryPreviewPoint(WebProjectionPreviewPanel,
            WebProjectionPreviewImage.Source as System.Windows.Media.Imaging.BitmapSource,
            e.GetPosition(WebProjectionPreviewPanel), out var x, out var y)) return;
        _webPreviewDragging = true;
        _lastWebX = x; _lastWebY = y;
        WebProjectionPreviewPanel.CaptureMouse();
        await SendWebPointerAsync(x, y, "down");
        e.Handled = true;
    }
    private async void WebProjectionPreview_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (GameInputSuspended) return;
        if (!_webPreviewDragging) return;
        if (TryPreviewPoint(WebProjectionPreviewPanel,
            WebProjectionPreviewImage.Source as System.Windows.Media.Imaging.BitmapSource,
            e.GetPosition(WebProjectionPreviewPanel), out var x, out var y))
        {
            _lastWebX = x; _lastWebY = y;
            await SendWebPointerAsync(x, y, "move");
        }
    }
    private async void WebProjectionPreview_MouseUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (!_webPreviewDragging) return;
        _webPreviewDragging = false;
        if (TryPreviewPoint(WebProjectionPreviewPanel,
            WebProjectionPreviewImage.Source as System.Windows.Media.Imaging.BitmapSource,
            e.GetPosition(WebProjectionPreviewPanel), out var x, out var y))
        { _lastWebX = x; _lastWebY = y; }
        await SendWebPointerAsync(_lastWebX, _lastWebY, "up");
        WebProjectionPreviewPanel.ReleaseMouseCapture();
        e.Handled = true;
    }
    private async void WebProjectionPreview_LostCapture(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_webPreviewDragging) return;
        _webPreviewDragging = false;
        await SendWebPointerAsync(_lastWebX, _lastWebY, "up");
    }
    private async void CaptureWebPreview()
    {
        if (_webCaptureBusy || _webProjection is null) return;
        _webCaptureBusy = true;
        try
        {
            var frame = await _webProjection.CaptureAsync();
            if (frame is not null) WebProjectionPreviewImage.Source = frame;
        }
        catch (Exception ex) { GameStatus.Text = $"Webes előnézet: {ex.Message}"; }
        finally { _webCaptureBusy = false; }
    }
    /// <summary>A főablak közös vezérlőjének diagnosztikai ablaka, második COM-kapcsolat nélkül.</summary>
    private void OpenLidarController_Click(object sender, RoutedEventArgs e)
    {
        if (_closingHost) return;
        // A varázsló nem gyűjt pontokat, miközben a kezelőben módosítunk.
        if (_calibration.Active) PauseWizard();
        if (_lidarControllerWindow is { IsLoaded: true } existing)
        {
            if (existing.WindowState == WindowState.Minimized) existing.WindowState = WindowState.Normal;
            existing.Activate();
            return;
        }
        var window = new Lidar.LidarWindow(_sharedLidar) { Owner = this };
        _lidarControllerWindow = window;
        RefreshHostFilterEditor();
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_lidarControllerWindow, window)) _lidarControllerWindow = null;
        };
        window.Show();
    }

    private bool CanEditHostFilters => _lidar is not null && !_lidarTransition && !_calibrationStarting && !_closingHost;
    private bool BeginHostFilterChange()
    {
        if (!CanEditHostFilters || _hostFilterChange) return false;
        _hostFilterChange=true;
        InvalidatePendingHits();
        if (_calibration.Active) PauseWizard();
        return true;
    }
    private void EndHostFilterChange(bool changed,bool placementReset)
    {
        InvalidatePendingHits();
        _hostFilterChange=false;
        if (placementReset && _lidar is not null)
        {
            // Old saved profiles remain selectable explicitly, but never auto-load after a physical move.
            _activeProfile=null; _activeProfilePath=null;
            _calibrationLoadFailed=true;
            _settings.LastCalibrations[CalibrationKey(_lidar.SerialNumber)]="";
            SaveHostSettings();
            if (_calibration.Active) CancelWizard(restore:false);
            ClearLidarHitTest_Click(this,new RoutedEventArgs());
            _lidarHitTestWindow?.Close();
            RefreshSavedCalibrations();
            LidarStatus.Text="Új LiDAR-elhelyezés: új háttértanítás és öt pontos kalibráció szükséges. A játékbemenet tiltva.";
        }
        else if (changed)
        {
            _lidar?.BindUnassignedCalibration(_settings.TargetDisplayId,_settings.ProjectionOffsetX,_settings.ProjectionOffsetY,
                (DisplayCombo.SelectedItem as DisplayProfile)?.OrientationDegrees);
            _calibrationLoadFailed=false;
            if (_calibration.Active)
            {
                _wizardFiltersChanged=true;
                var edited=_sharedLidar.PointFilters.CurrentSnapshot;
                // Keep edited active filter instances for the remaining guided steps.
                _wizardPreparedFilters=_wizardPreparedFilters.Select(f=>edited.FirstOrDefault(e=>e.GetType()==f.GetType())??f).ToArray();
            }
            ClearLidarHitTest_Click(this,new RoutedEventArgs());
            LidarStatus.Text = _calibration.Paused
                ? "Szűrők alkalmazva. A kalibráció a Folytatás gombbal indul újra."
                : "Szűrők alkalmazva – a kezelőben menthetők a kalibrációs fájlba.";
        }
        RefreshHostFilterEditor();
        EnableLidarClicksIfCalibrated();
    }

    private void RefreshHostFilterEditor()
    {
        if (_lidarControllerWindow is not { } window) return;
        bool editable=CanEditHostFilters;
        bool hasFile=_activeProfilePath is not null && _activeProfile is not null && _lidar is not null && _activeProfile.DisplayId==_settings.TargetDisplayId;
        string? name=hasFile ? (_activeProfile!.Name ?? _activeProfile.SavedAt.LocalDateTime.ToString("yyyy.MM.dd HH:mm:ss")) : null;
        window.SetHostContext(_lidar is not null || _lidarTransition, editable,
            editable ? BeginHostFilterChange : null, editable ? EndHostFilterChange : null,
            name, editable && (hasFile || HasValidCalibration) && !_calibration.Active ? SaveHostFilterConfig : null,
            editable && hasFile ? ReloadHostFilterConfig : null);
    }

    /// <summary>A tényleges lánc és a szerkesztett ötpontos geometria mentése.</summary>
    private string SaveHostFilterConfig()
    {
        if (!CanEditHostFilters || _calibration.Active || _hostFilterChange || _lidar is null)
            throw new InvalidOperationException("A varázslót előbb fejezd be.");
        if (_lidar.IsLearning) throw new InvalidOperationException("A szűrő tanulása még folyik.");
        var profile=_activeProfile;
        if (profile is null && !HasValidCalibration)
            throw new InvalidOperationException("Új fájlhoz érvényes öt pontos kalibráció szükséges.");
        var filter=CurrentCalibration;
        // A régi, felső szintű pontmezőket kompatibilitásból szinkronizáljuk.
        if (filter is not null && HasValidCalibration)
        {
            var points=filter.Points.Select(p=>p with
            {
                ScreenX=p.ScreenX*_settings.ProjectionWidth/filter.ReferenceWidth,
                ScreenY=p.ScreenY*_settings.ProjectionHeight/filter.ReferenceHeight
            }).ToArray();
            profile ??= new CalibrationProfile(_lidar.SerialNumber,_settings.TargetDisplayId,DateTimeOffset.UtcNow,points,
                Name:CalibrationNameText.Text.Trim());
            profile=profile with { Points=points, ProjectionWidth=_settings.ProjectionWidth, ProjectionHeight=_settings.ProjectionHeight,
                ProjectionOffsetX=_settings.ProjectionOffsetX, ProjectionOffsetY=_settings.ProjectionOffsetY };
        }
        var limits=_lidar.GetBoxLimits();
        var updated=profile! with
        {
            SavedAt=DateTimeOffset.UtcNow, LidarConfigJson=_lidar.CaptureConfig(), LearnedDistances=_lidar.GetLearnedDistances(),
            LeftLimit=limits.Left, RightLimit=limits.Right, TopLimit=limits.Top, BottomLimit=limits.Bottom,
            MinimumDistanceMm=_lidar.MinimumDistanceMm, DeviationThresholdMm=_lidar.DeviationThresholdMm,
            CalibrationFilterManaged=true
        };
        if (_activeProfilePath is string path) CalibrationSession.UpdateSaved(path,updated);
        else _activeProfilePath=CalibrationSession.SaveNewProfile(updated).Path;
        _activeProfile=updated;
        _settings.LastCalibrations[CalibrationKey(_lidar.SerialNumber)]=_activeProfilePath!;
        SaveHostSettings();
        RefreshSavedCalibrations();
        RefreshHostFilterEditor();
        LidarStatus.Text="Az aktív kalibráció szűrői a fájlba mentve.";
        return "Kalibráció mentve: "+_activeProfilePath;
    }

    private string ReloadHostFilterConfig()
    {
        if (!CanEditHostFilters || _lidar is null || _activeProfilePath is null)
            throw new InvalidOperationException("Nincs aktív kalibrációs fájl.");
        var profile=CalibrationSession.ReadSaved(_activeProfilePath,_lidar.SerialNumber,_settings.TargetDisplayId);
        ApplySavedFilterConfig(profile);
        _activeProfile=profile;
        _calibrationLoadFailed=false;
        return "Mentett szűrők visszatöltve: "+_activeProfilePath;
    }

    private void ApplySavedFilterConfig(CalibrationProfile profile)
    {
        if (_lidar is null) return;
        if (!string.IsNullOrWhiteSpace(profile.LidarConfigJson)) _lidar.RestoreConfig(profile.LidarConfigJson);
        else
        {
            _lidar.ResetLegacyFilters();
            if (profile.LearnedDistances is { Length:360 }) _lidar.LoadLearnedDistances(profile.LearnedDistances);
            ApplyLegacyCalibrationOptions(profile);
        }
        int ox=profile.ProjectionOffsetX ?? _settings.ProjectionOffsetX, oy=profile.ProjectionOffsetY ?? _settings.ProjectionOffsetY;
        // Régebben a geometria a láncon kívül volt. Egyszeri kompatibilitási migráció;
        // a mai, szándékosan törölt szűrőt sosem hozzuk vissza automatikusan.
        int? displayOrientation=(DisplayCombo.SelectedItem as DisplayProfile)?.OrientationDegrees;
        if (!profile.CalibrationFilterManaged && !_lidar.HasCalibrationFilter)
            _lidar.InstallCalibration(profile.Points,profile.ProjectionWidth>0 ? profile.ProjectionWidth : _settings.ProjectionWidth,
                profile.ProjectionHeight>0 ? profile.ProjectionHeight : _settings.ProjectionHeight,profile.DisplayId,ox,oy,displayOrientation);
        _lidar.BindUnassignedCalibration(profile.DisplayId,ox,oy,displayOrientation);
    }

    private async void FindLidar_Click(object sender, RoutedEventArgs e)
    {
        if (_lidarTransition || _closingHost || GameInputSuspended || _lidarControllerWindow?.IsBusy == true) return;
        _lidarTransition = true;
        RefreshHostFilterEditor();
        try
        {
            var selected = (LidarCombo.SelectedItem as LidarInfo)?.SerialNumber ?? _settings.LastLidarSerial;
            var devices = await DiscoverLidarsAsync();
            PopulateLidarList(devices, selected);
            LidarStatus.Text = devices.Count == 0 ? "Nem található LiDAR." : $"{devices.Count} eszköz található.";
        }
        catch (Exception ex) { _lidarFault = true; LidarStatus.Text = ex.Message; }
        finally { _lidarTransition = false; RefreshHostFilterEditor(); }
    }

    private async Task<IReadOnlyList<LidarInfo>> DiscoverLidarsAsync()
    {
        var result = await _sharedLidar.Command(LidarCommand.ListPorts);
        if (!result.Success) throw new InvalidOperationException(result.Message);
        return result.Ports ?? Array.Empty<LidarInfo>();
    }

    private void PopulateLidarList(IReadOnlyList<LidarInfo> devices, string? serial)
    {
        _updatingLidarSelectors = true;
        try
        {
            var found = devices.FirstOrDefault(d => string.Equals(d.SerialNumber, serial, StringComparison.OrdinalIgnoreCase));
            if (found is null && !string.IsNullOrEmpty(serial) && serial == _settings.LastLidarSerial)
            {
                var unavailable = new LidarInfo(_settings.LastLidarName + " – nem elérhető", serial,
                    _settings.LastLidarPort, 0, "", 0);
                LidarCombo.ItemsSource = devices.Append(unavailable).ToArray();
                LidarCombo.SelectedItem = unavailable;
            }
            else
            {
                LidarCombo.ItemsSource = devices;
                LidarCombo.SelectedItem = found ?? (string.IsNullOrWhiteSpace(serial) && devices.Count == 1 ? devices[0] : null);
            }
        }
        finally { _updatingLidarSelectors = false; }
    }
    private async void Lidar_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_ready && !_updatingLidarSelectors && !_lidarTransition && LidarCombo.SelectedItem is LidarInfo selected)
            await RestartLidarAsync(selected, discover: true);
    }
    private async void RestartLidar_Click(object sender, RoutedEventArgs e) => await RestartLidarAsync(discover: true);
    private void SetScanModeRadio(LidarScanMode mode)
    {
        _updatingScanMode=true;
        try { ScanNormalRadio.IsChecked=mode==LidarScanMode.Normal; ScanForceRadio.IsChecked=mode==LidarScanMode.Force; }
        finally { _updatingScanMode=false; }
    }

    private async void ScanMode_Changed(object sender,RoutedEventArgs e)
    {
        if (!_ready || _updatingScanMode || _lidarTransition || GameInputSuspended || _hostFilterChange || _closingHost) return;
        var mode=SelectedScanMode;
        _settings.LidarForceScan=mode==LidarScanMode.Force;
        SaveHostSettings();
        if (_lidar?.State!=LidarConnectionState.Scanning || _sharedLidar.State.ScanMode==mode) return;
        _lidarTransition=true; RefreshHostFilterEditor(); InvalidatePendingHits();
        try
        {
            await _lidar.StopScanAsync();
            await _lidar.StartScanAsync(mode);
            LidarStatus.Text="Scan mód: "+mode; _lidarFault=false;
        }
        catch (Exception ex) { _lidarFault=true; LidarStatus.Text="Scan mód váltása: "+ex.Message; }
        finally { _lidarTransition=false; RefreshHostFilterEditor(); EnableLidarClicksIfCalibrated(); UpdateLidarStatusIndicator(); }
    }

    private async void ToggleLidar_Click(object sender,RoutedEventArgs e)
    {
        if (_lidarTransition || _closingHost || GameInputSuspended || _lidarControllerWindow?.IsBusy==true) return;
        if (_lidar is null || _lidar.State is LidarConnectionState.Disconnected or LidarConnectionState.Faulted)
        { await RestartLidarAsync(LidarCombo.SelectedItem as LidarInfo,discover:true); return; }
        _lidarTransition=true; InvalidatePendingHits(); RefreshHostFilterEditor();
        try
        {
            if (_lidar.IsMotorRunning || _lidar.State==LidarConnectionState.Scanning)
            {
                if (_lidar.State==LidarConnectionState.Scanning) await _lidar.StopScanAsync();
                if (_lidar.IsMotorRunning) await _lidar.StopMotorAsync();
                LidarStatus.Text="LiDAR motor és scan KI – COM-kapcsolat megmaradt.";
            }
            else
            {
                await _lidar.StartMotorAsync(); await _lidar.StartScanAsync(SelectedScanMode);
                LidarStatus.Text="LiDAR motor és scan BE.";
            }
            _lidarFault=false;
        }
        catch (Exception ex) { _lidarFault=true; LidarStatus.Text=ex.Message; }
        finally { _lidarTransition=false; RefreshHostFilterEditor(); EnableLidarClicksIfCalibrated(); UpdateLidarStatusIndicator(); }
    }

    private async Task RestartLidarAsync(LidarInfo? requested = null, bool discover = true)
    {
        if (_lidarTransition || _closingHost || _calibrationStarting || _lidarControllerWindow?.IsBusy == true) return;
        _lidarTransition = true; _lidarFault = false;
        LidarCombo.IsEnabled = SavedCalibrationCombo.IsEnabled = false;
        RefreshHostFilterEditor();
        try
        {
            LidarStatus.Text = "LiDAR újraindítása...";
            InvalidatePendingHits();
            if (_calibration.Active) CancelWizard(restore:true);
            _lidarHitTestWindow?.Close();
            _calibrationLoadFailed = true; _activeProfile = null; _activeProfilePath = null;
            await ReleaseHostLidarAsync();
            if (_sharedLidar.State.IsConnected)
            {
                var disconnected = await _sharedLidar.Command(LidarCommand.Disconnect);
                if (!disconnected.Success) throw new InvalidOperationException(disconnected.Message);
            }
            var serial = requested?.SerialNumber ?? _settings.LastLidarSerial;
            if (discover)
            {
                var devices = await DiscoverLidarsAsync();
                PopulateLidarList(devices, serial);
                var selected = LidarCombo.SelectedItem as LidarInfo;
                requested = devices.FirstOrDefault(d => d.SerialNumber == selected?.SerialNumber);
                if (requested is null)
                {
                    _lidarFault = !string.IsNullOrWhiteSpace(serial);
                    LidarStatus.Text = _lidarFault ? "A korábbi LiDAR nem található: " + _settings.LastLidarName
                        : devices.Count == 0 ? "Nincs csatlakoztatott LiDAR." : "Válassz LiDAR-t a listából.";
                    RefreshSavedCalibrations(); return;
                }
            }
            if (requested is null) return;
            _lidar = new GameHostLidarSource(_sharedLidar, requested);
            _calibrationLoadFailed=false;
            _lidar.DeviationDetected += OnDeviation;
            await _lidar.ConnectAsync();
            if (_lidar.Health?.Status == LidarHealthStatus.Error) throw new InvalidOperationException("LiDAR health hiba.");
            RefreshSavedCalibrations();
            if (SavedCalibrationCombo.SelectedItem is SavedCalibrationChoice saved && DisplayCombo.SelectedItem is DisplayProfile { Online: true })
            {
                RestoreCalibration(CalibrationSession.ReadSaved(saved.Path,_lidar.SerialNumber,_settings.TargetDisplayId),saved.Path);
                _settings.LastCalibrations[CalibrationKey(_lidar.SerialNumber)] = saved.Path;
            }
            if (_settings.LidarForceScan.HasValue)
                SetScanModeRadio(_settings.LidarForceScan.Value ? LidarScanMode.Force : LidarScanMode.Normal);
            if (!_lidar.IsMotorRunning) await _lidar.StartMotorAsync();
            await _lidar.StartScanAsync(SelectedScanMode);
            _settings.LastLidarSerial = requested.SerialNumber; _settings.LastLidarName = requested.Name; _settings.LastLidarPort = requested.PortName;
            SaveHostSettings();
            _lidarControllerWindow?.RefreshHostFilters();
            LidarStatus.Text = !HasValidCalibration ? "Scan BE – játék-kattintáshoz érvényes kalibráció szükséges."
                : $"Scan BE | {_lidar.SerialNumber} | Kalibráció aktív";
        }
        catch (Exception ex)
        {
            _lidarFault = true;
            await ReleaseHostLidarAsync();
            LidarStatus.Text = ex.Message;
        }
        finally
        {
            _lidarTransition = false; LidarCombo.IsEnabled = SavedCalibrationCombo.IsEnabled = true;
            RefreshHostFilterEditor();
            EnableLidarClicksIfCalibrated(); UpdateLidarStatusIndicator();
        }
    }
    private void UpdateLidarStatusIndicator()
    {
        var state = _lidar?.State ?? _sharedLidar.State.ConnectionState;
        LidarStatusIndicator.Fill = _lidarFault || state == LidarConnectionState.Faulted ? (System.Windows.Media.Brush)FindResource("EasyWall.Error") :
            state == LidarConnectionState.Scanning ? (System.Windows.Media.Brush)FindResource("EasyWall.Success") : Brushes.Transparent;
        LidarMotorButton.Content = _lidar?.IsMotorRunning == true ? "LiDAR KI" : "LiDAR BE";
        if (!GameInputSuspended) { LidarScanControls.IsEnabled = !_lidarTransition; DisplayCombo.IsEnabled = !_lidarTransition; }
    }

    private void GameClicks_Changed(object sender,RoutedEventArgs e)
    {
        if (!_ready) return;
        _settings.LidarGameClicksEnabled=LidarGameClicksCheck.IsChecked==true;
        SaveHostSettings();
        if (!_settings.LidarGameClicksEnabled) InvalidatePendingHits();
        else EnableLidarClicksIfCalibrated();
    }

    private void InvalidatePendingHits()
    {
        _touchEnabled = false;
        _recordForeground = false;
        Interlocked.Increment(ref _inputGeneration);
        lock (_lidarDiagnosticsGate) _pendingHits.Clear();
        _lastBallImpactPosition = null;
        // Előző érintések felengedése, majd a sorban álló új kattintások érvénytelenítése.
        if (HasBuiltInGame) foreach (var input in _gameInputTracker.Release(DateTimeOffset.UtcNow)) SendBuiltInInput(input);
        else _gameInputTracker.Reset();
        _externalGame.ReleasePointer();
        if (_externalPreviewDragging) { _externalPreviewDragging=false; ExternalPreviewPanel.ReleaseMouseCapture(); }
        if (_webPreviewDragging) { _webPreviewDragging=false; WebProjectionPreviewPanel.ReleaseMouseCapture(); _ = SendWebPointerAsync(_lastWebX,_lastWebY,"up"); }
    }
    private async Task ReleaseHostLidarAsync()
    {
        var lidar = _lidar;
        _lidar = null;
        if (lidar is null) return;
        lidar.DeviationDetected -= OnDeviation;
        try { await lidar.DisposeAsync(); }
        catch (Exception ex) { LidarStatus.Text = "LiDAR leállítás: " + ex.Message; }
    }

    private bool _calibrationLoadFailed;
    private LidarCalibrationFilter? CurrentCalibration => _lidar?.ActiveCalibration;
    private bool HasValidCalibration => TryCalibrationScale(out _,out _,out _);

    private bool TryCalibrationScale(out LidarCalibrationFilter? filter,out double sx,out double sy)
    {
        filter=CurrentCalibration; sx=sy=0;
        return !_calibrationLoadFailed && filter is not null
            && DisplayCombo.SelectedItem is DisplayProfile { Online:true } display
            && filter.DisplayId==_settings.TargetDisplayId
            && (filter.DisplayOrientationDegrees is null || filter.DisplayOrientationDegrees==display.OrientationDegrees)
            && filter.ProjectionOffsetX==_settings.ProjectionOffsetX && filter.ProjectionOffsetY==_settings.ProjectionOffsetY
            && filter.TryGetScale(_settings.ProjectionWidth,_settings.ProjectionHeight,out sx,out sy);
    }

    // A homográfia már a szűrőláncban lefutott. Csak az azonos képarányú
    // felbontásváltás skáláját alkalmazzuk, új geometriai számítás nélkül.
    private (double X,double Y)? MapScreenPoint(LidarPoint point)
        => TryCalibrationScale(out _,out double sx,out double sy) && point.GetScreenXY() is { } p
            ? (p.X*sx,p.Y*sy) : null;

    private double _lastLidarWebX = .5, _lastLidarWebY = .5;
    private readonly ExternalGameHost _externalGame = new();
    private readonly ProjectionRecorder _projectionRecorder = new();
    private string? _recordedVideoPath;
    private void RefreshCalibrations_Click(object sender, RoutedEventArgs e) => RefreshSavedCalibrations();

    private void RefreshSavedCalibrations()
    {
        _updatingLidarSelectors = true;
        try
        {
            SavedCalibrationCombo.ItemsSource = null;
            if (_lidar is null || string.IsNullOrWhiteSpace(_settings.TargetDisplayId)) return;
            var choices = CalibrationSession.ListSaved(_lidar.SerialNumber, _settings.TargetDisplayId)
                .Select(saved => new SavedCalibrationChoice(saved.Path, saved.Profile)).ToArray();
            SavedCalibrationCombo.ItemsSource = choices;
            bool remembered=_settings.LastCalibrations.TryGetValue(CalibrationKey(_lidar.SerialNumber),out var path);
            SavedCalibrationCombo.SelectedItem = remembered && string.IsNullOrEmpty(path) ? null
                : choices.FirstOrDefault(c=>c.Path==path) ?? choices.FirstOrDefault();
        }
        finally { _updatingLidarSelectors = false; }
    }
    private void Calibration_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_ready && !_updatingLidarSelectors && !_lidarTransition && _lidar is not null
            && SavedCalibrationCombo.SelectedItem is SavedCalibrationChoice)
            LoadCalibration_Click(sender, e);
    }

    private void EnableLidarClicksIfCalibrated()
    {
        if (!_lidarTransition && DisplayCombo.SelectedItem is DisplayProfile { Online: true } && _lidar?.State == LidarConnectionState.Scanning && _lidar.CanPublishHits && !_hostFilterChange
            && HasValidCalibration && !GameInputSuspended)
        {
            _recordForeground = true;
            _touchEnabled = LidarGameClicksCheck.IsChecked == true;
        }
        else { _recordForeground=false; _touchEnabled=false; }
    }
    private void RefreshActiveCalibrationGeometry()
    {
        if (CurrentCalibration is null) return;
        InvalidatePendingHits();
        ClearLidarHitTest_Click(this, new RoutedEventArgs());
        _lidarHitTestWindow?.Close();
        if (!HasValidCalibration)
        {
                _touchEnabled = false;
            _externalGame.ReleasePointer();
            LidarStatus.Text = "A kijelző, képarány, forgatás vagy vetítési hely eltér. Új kalibráció szükséges.";
        }
        else EnableLidarClicksIfCalibrated();
    }
    private void ApplyLegacyCalibrationOptions(CalibrationProfile profile)
    {
        if (_lidar is null) return;
        _lidar.SetBoxLimits(profile.LeftLimit,profile.RightLimit,profile.TopLimit,profile.BottomLimit);
        _lidar.SetOrientation(profile.RotationDegrees,profile.MirrorX,profile.MirrorY);
        _lidar.MinimumDistanceMm=profile.MinimumDistanceMm;
        _lidar.DeviationThresholdMm=profile.DeviationThresholdMm;
    }

    private void RestoreCalibration(CalibrationProfile profile, string path)
    {
        if (_lidar is null || !string.Equals(profile.LidarSerial, _lidar.SerialNumber, StringComparison.OrdinalIgnoreCase)
            || profile.DisplayId != _settings.TargetDisplayId)
            throw new InvalidOperationException("A kalibráció másik LiDAR-hoz vagy kijelzőhöz tartozik.");
        InvalidatePendingHits();
        _calibrationLoadFailed = true; _activeProfile = null; _activeProfilePath = null;
        if (_calibration.Active) CancelWizard(restore:true);
        ClearLidarHitTest_Click(this, new RoutedEventArgs());
        _lidarHitTestWindow?.Close();
        if (DisplayCombo.SelectedItem is not DisplayProfile display || !display.Online)
            throw new InvalidOperationException("A mentett vetítési helyhez online kijelző szükséges.");
        // A teljes mentett geometriát állítjuk vissza; nem csak a szűrők és az eltolás kerülnek betöltésre.
        var pw = profile.ProjectionWidth > 0 ? profile.ProjectionWidth : _settings.ProjectionWidth;
        var ph = profile.ProjectionHeight > 0 ? profile.ProjectionHeight : _settings.ProjectionHeight;
        var ox = profile.ProjectionOffsetX ?? _settings.ProjectionOffsetX;
        var oy = profile.ProjectionOffsetY ?? _settings.ProjectionOffsetY;
        ProjectionGeometry.Placement(display, pw, ph, ox, oy);
        _updatingProjection = true;
        try
        {
            bool full = pw == display.PhysicalWidth && ph == display.PhysicalHeight && ox == 0 && oy == 0;
            FullDisplayProjectionCheck.IsChecked = full; OffsetProjectionRadio.IsChecked = !full;
            _settings.ProjectionUseFullDisplay = full;
            _settings.ProjectionWidth = pw; _settings.ProjectionHeight = ph;
            _settings.ProjectionOffsetX = ox; _settings.ProjectionOffsetY = oy;
            ProjectionW.Text = pw.ToString(); ProjectionH.Text = ph.ToString();
            ProjectionOffsetX.Text = ox.ToString(); ProjectionOffsetY.Text = oy.ToString();
            UpdateFullDisplayProjectionFields();
            if (!full) RememberCustomProjection();
        }
        finally { _updatingProjection = false; }
        if (_webProjection is not null || _externalGame.IsRunning) ApplyProjectionToRunningGame();
        ApplySavedFilterConfig(profile);
        if (!string.IsNullOrWhiteSpace(profile.LidarConfigJson))
            SetScanModeRadio(LidarConfig.FromJson(profile.LidarConfigJson).ScanMode);
        UseDisplayScalingCheck.IsChecked=profile.UseDisplayScaling;
        _calibrationLoadFailed=false;
        _activeProfile = profile;
        _activeProfilePath = path;
        _lidarControllerWindow?.RefreshHostFilters();
        EnableLidarClicksIfCalibrated();
    }

    private async void LoadCalibration_Click(object sender, RoutedEventArgs e)
    {
        if (_lidarTransition || _closingHost || GameInputSuspended || _lidarControllerWindow?.IsBusy==true) return;
        try
        {
            if (_lidarTransition || _lidar is null || string.IsNullOrWhiteSpace(_lidar.SerialNumber))
                throw new InvalidOperationException("Előbb csatlakozz a LiDAR-hoz.");
            if (SavedCalibrationCombo.Items.Count == 0) RefreshSavedCalibrations();
            var choice = SavedCalibrationCombo.SelectedItem as SavedCalibrationChoice
                ?? throw new InvalidOperationException("Válassz ki egy mentett kalibrációt a legördülő listából.");
            var profile = CalibrationSession.ReadSaved(choice.Path,_lidar.SerialNumber,_settings.TargetDisplayId);
            _lidarTransition = true; RefreshHostFilterEditor();
            RestoreCalibration(profile,choice.Path);
            _settings.LastCalibrations[CalibrationKey(_lidar.SerialNumber)] = choice.Path;
            SaveHostSettings();
            var mode = SelectedScanMode;
            _settings.LidarForceScan=mode==LidarScanMode.Force; SaveHostSettings();
            if (_lidar.State == LidarConnectionState.Scanning && _sharedLidar.State.ScanMode != mode)
            {
                await _lidar.StopScanAsync();
                await _lidar.StartScanAsync(mode);
            }
            LidarStatus.Text = !HasValidCalibration
                ? "Kalibráció betöltve, de a pontokból nem számítható leképezés; játék-érintés nem engedélyezett."
                : $"Kalibráció betöltve: {CurrentCalibration!.Mode}, tükrözés: {(CurrentCalibration!.Mirrored ? "igen" : "nem")}. Játék-kattintás: a jelölőnégyzet beállítása szerint.";
        }
        catch (Exception ex) { InvalidatePendingHits(); _calibrationLoadFailed=true; LidarStatus.Text = ex.Message; }
        finally { _lidarTransition = false; RefreshHostFilterEditor(); EnableLidarClicksIfCalibrated(); }
    }
    private void OnDeviation(object? sender, LidarForegroundEventArgs e)
    {
        // A mérőszál kizárólag állapotgépet és rövid sorpuffert érint, WPF vezérlőt nem.
        if (_calibrationStarting || _hostFilterChange || !ReferenceEquals(e.FilterSnapshot,_sharedLidar.PointFilters.CurrentSnapshot)) return;
        if (_calibration.Active) { _calibration.Observe(e.AngleDegrees,e.DistanceMillimeters); return; }
        if (!_recordForeground && !_touchEnabled) return;
        var generation=Interlocked.Read(ref _inputGeneration);
        lock (_lidarDiagnosticsGate)
        {
            if (!_recordForeground && !_touchEnabled) return;
            if (_pendingHits.Count>=256) _pendingHits.Dequeue();
            _pendingHits.Enqueue((e,_touchEnabled,generation));
            if (_hitDrainScheduled) return;
            _hitDrainScheduled=true;
        }
        Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(DrainForegroundHits));
    }

    private void DrainForegroundHits()
    {
        // Egyszerre legfeljebb 64 mérés, hogy a WPF többi üzenete is sorra kerüljön.
        for (int i = 0; i < 64; i++)
        {
            (LidarForegroundEventArgs Hit, bool Forward, long Generation) item;
            lock (_lidarDiagnosticsGate)
            {
                if (_pendingHits.Count == 0) { _hitDrainScheduled = false; return; }
                item = _pendingHits.Dequeue();
            }
            if (_closingHost || GameInputSuspended || _hostFilterChange || _lidar?.CanPublishHits!=true || !ReferenceEquals(item.Hit.FilterSnapshot,_sharedLidar.PointFilters.CurrentSnapshot) || item.Generation != Interlocked.Read(ref _inputGeneration) || DateTimeOffset.UtcNow - item.Hit.Point.Timestamp > TimeSpan.FromMilliseconds(250)) continue;
            RecordActualLidarHit(item.Hit);
            if (item.Forward) ForwardBallImpact(item.Hit);
        }
        Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(DrainForegroundHits));
    }

    private void OpenLidarHitTest_Click(object sender, RoutedEventArgs e)
    {
        if (GameInputSuspended) return;
        if (_lidarHitTestWindow is { IsVisible: true })
        {
            _lidarHitTestWindow.Close();
            _lidarHitTestWindow = null;
            return;
        }
        if (DisplayCombo.SelectedItem is not DisplayProfile display || !display.Online)
        {
            LidarStatus.Text = "Válassz működő kivetítőt a LiDAR tesztképernyőhöz.";
            return;
        }
        if (_settings.ProjectionWidth <= 0 || _settings.ProjectionHeight <= 0) return;
        _lidarHitTestWindow = new LidarHitTestWindow(display, _settings.ProjectionWidth,
            _settings.ProjectionHeight, _settings.ProjectionOffsetX, _settings.ProjectionOffsetY);
        _lidarHitTestWindow.Owner = this;
        _lidarHitTestWindow.Closed += (_, _) => _lidarHitTestWindow = null;
        _lidarHitTestWindow.Show();
        foreach (var hit in _projectedTestHits) _lidarHitTestWindow.AddHit(hit.Number, hit.X, hit.Y);
        _lidarHitTestWindow.RenderPending();
    }
    private void ClearLidarHitTest_Click(object sender,RoutedEventArgs e)
    {
        _lidarTestHitNumber=0;
        _projectedTestHits.Clear();
        _lidarHitTestWindow?.ClearHits();
    }
    private void RecordActualLidarHit(LidarForegroundEventArgs e)
    {
        if (!HasValidCalibration
            || _lidarTransition || _lidar?.State!=LidarConnectionState.Scanning || !_lidar.CanPublishHits || _hostFilterChange
            || GameInputSuspended) return;
        if (MapScreenPoint(e.Point) is not { } p
            || !IsVisibleProjectionPoint(p.X,p.Y)) return;
        var number=++_lidarTestHitNumber;
        _projectedTestHits.Add((number,p.X,p.Y));
        if (_projectedTestHits.Count>HitHistoryCapacity) _projectedTestHits.RemoveAt(0);
        _lidarHitTestWindow?.AddHit(number,p.X,p.Y);
        _testHitsDirty=true;
    }

    private bool IsVisibleProjectionPoint(double x, double y)
    {
        if (DisplayCombo.SelectedItem is not DisplayProfile d || !d.Online) return false;
        try
        {
            var r = ProjectionGeometry.Placement(d, _settings.ProjectionWidth, _settings.ProjectionHeight,
                _settings.ProjectionOffsetX, _settings.ProjectionOffsetY);
            return ProjectionGeometry.TryLocalToDesktop(d,r,x,y,out _,out _);
        }
        catch (Exception ex) when (ex is ArgumentException or OverflowException or InvalidOperationException) { return false; }
    }
    private async void ForwardBallImpact(LidarForegroundEventArgs e)
    {
        if (_applicationBusy || !_activeSource.HasValue || _lidarTransition || !_touchEnabled || _hostFilterChange || _lidar?.CanPublishHits!=true || GameInputSuspended || CalibrationOverlay.Visibility == Visibility.Visible
            || LidarGameClicksCheck.IsChecked != true || _lidar?.State != LidarConnectionState.Scanning
            || !HasValidCalibration) return;
        var point = MapScreenPoint(e.Point);
        if (point is not { } p)
        {
            LidarStatus.Text = "Labdatalálat: nem számítható kalibrált koordináta.";
            return;
        }
        var width = _settings.ProjectionWidth;
        var height = _settings.ProjectionHeight;
        if (width <= 0 || height <= 0 || !IsVisibleProjectionPoint(p.X, p.Y))
        {
            LidarStatus.Text = $"Labdatalálat a vetítési területen kívül: {p.X:0}, {p.Y:0} / {width}×{height}.";
            return;
        }
        var now = DateTimeOffset.UtcNow;
        if (HasBuiltInGame)
        {
            if (ProjectionGeometry.TryTargetToSource(p.X / width, p.Y / height,
                _settings.GameWidth, _settings.GameHeight, width, height,
                _settings.ProjectionMode, out var gameX, out var gameY))
            {
                foreach (var input in _gameInputTracker.Observe(gameX, gameY,
                    _settings.GameWidth, _settings.GameHeight, now))
                    SendBuiltInInput(input);
                LidarStatus.Text = $"LiDAR → beépített játék: {p.X:0}, {p.Y:0} px";
            }
            else LidarStatus.Text = "Találat a beépített játék képtartalmán kívül.";
            return;
        }
        if (_lastBallImpactPosition is { } previous
            && now - _lastBallImpactAt < TimeSpan.FromMilliseconds(BallImpactCooldownMs)
            && Math.Pow(p.X - previous.X, 2) + Math.Pow(p.Y - previous.Y, 2) < 140 * 140)
            return; // Several consecutive scan returns from the same bouncing ball.
        _lastBallImpactAt = now;
        _lastBallImpactPosition = (p.X, p.Y);
        if (_webProjection is not null)
        {
            if (ProjectionGeometry.TryTargetToSource(p.X / width, p.Y / height,
                _settings.GameWidth, _settings.GameHeight, width, height,
                _settings.ProjectionMode, out var sx, out var sy))
            {
                LidarStatus.Text = $"Labdatalálat → webes játék: {p.X:0}, {p.Y:0} px";
                _ = SendWebBallClickAsync(sx, sy);
            }
            else LidarStatus.Text = $"Labdatalálat a játék képtartalmán kívül: {p.X:0}, {p.Y:0} px.";
        }
        else if (_activeSource == GameSourceKind.Web && Browser.CoreWebView2 is { } embedded)
        {
            var px=p.X/width*Browser.ActualWidth; var py=p.Y/height*Browser.ActualHeight;
            var generation=Interlocked.Read(ref _inputGeneration);
            await _webInputGate.WaitAsync();
            try
            {
                if (GameInputSuspended || !_touchEnabled || generation!=Interlocked.Read(ref _inputGeneration)) return;
                await embedded.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", System.Text.Json.JsonSerializer.Serialize(new
                    { type="mousePressed",x=px,y=py,button="left",buttons=1,clickCount=1 }));
                await embedded.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", System.Text.Json.JsonSerializer.Serialize(new
                    { type="mouseReleased",x=px,y=py,button="left",buttons=0,clickCount=1 }));
            }
            catch (Exception ex) { GameStatus.Text="Webes LiDAR bemenet: "+ex.Message; }
            finally { _webInputGate.Release(); }
        }
        else if (_externalGame.IsRunning)
        {
            var nx = p.X / width;
            var ny = p.Y / height;
            if (_activeSource == GameSourceKind.WallGames)
            {
                if (DisplayCombo.SelectedItem is not DisplayProfile { Online: true } display ||
                    _externalGame.ClientRectangle() is not PixelRect nativeClient ||
                    nativeClient != new PixelRect(display.PhysicalX, display.PhysicalY, display.PhysicalWidth, display.PhysicalHeight) ||
                    !ProjectionGeometry.TryProjectionToClient(ProjectionGeometry.Placement(display, width, height,
                        _settings.ProjectionOffsetX, _settings.ProjectionOffsetY), p.X, p.Y, nativeClient, out nx, out ny))
                {
                    LidarStatus.Text = "WallGames: a játékablak és a kalibrált kijelző nem egyezik; válaszd ki a megfelelő kijelzőt, teljes képernyőn.";
                    return;
                }
            }
            else if (_externalProjection is not null && _externalGame.ClientRectangle() is PixelRect client && client.Width > 0 && client.Height > 0)
            {
                if (!ProjectionGeometry.TryTargetToSource(nx, ny, client.Width, client.Height, width, height,
                    _settings.ProjectionMode, out nx, out ny)) return;
            }
            // Unity's Input System does not reliably accept background WM_LBUTTONDOWN messages.
            // Prefer a calibrated, normalized hit over a local named pipe for Unity games.
            bool usePipe = SelectedInputMode == ExternalMouseMode.NamedPipe;
            long generation = Interlocked.Read(ref _inputGeneration);
            bool delivered = usePipe && await TrySendUnityHitAsync(nx, ny,
                () => _touchEnabled && Interlocked.Read(ref _inputGeneration) == generation);
            ReportInputMode(usePipe ? (delivered ? "Named Pipe – elküldve" : "Named Pipe – sikertelen") : InputModeLabel(SelectedInputMode));
            if (delivered)
            {
                LidarStatus.Text = $"LiDAR → Unity: {p.X:0}, {p.Y:0} px";
            }
            else if (!usePipe)
            {
                var down = _externalGame.PointerClient(nx, ny, "down");
                _externalGame.ReleasePointer();
                LidarStatus.Text = down ? $"Labdatalálat → Windows-játék: {p.X:0}, {p.Y:0} px"
                    : "A labdatalálat továbbítása a Windows-játéknak sikertelen.";
            }
            else LidarStatus.Text = "Named Pipe kapcsolat sikertelen – nincs automatikus egér-fallback.";
        }
        else LidarStatus.Text = "Labdatalálat, de nincs aktív céljáték.";
    }
    private bool IsUnityExternalGame()
    {
        var pid = _externalGame.ProcessId;
        if (pid is null) return false;
        try
        {
            using var process = Process.GetProcessById(pid.Value);
            var name = process.ProcessName;
            return name.Equals("Unity", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("WallGames", StringComparison.OrdinalIgnoreCase);
        }
        catch (ArgumentException) { return false; }
        catch (System.ComponentModel.Win32Exception) { return false; }
    }

    private static async Task<bool> TrySendUnityHitAsync(double x, double y, Func<bool>? stillValid = null)
    {
        // Egy küldő egyszerre; terhelés esetén ne halmozódjanak másodpercekig a régi kattintások.
        if (Interlocked.Increment(ref _pipePending) > 16)
        { Interlocked.Decrement(ref _pipePending); return false; }
        bool entered = false;
        try
        {
            entered = await PipeSendGate.WaitAsync(100).ConfigureAwait(false);
            if (!entered || stillValid?.Invoke() == false) return false;
            using var timeout = new CancellationTokenSource(175);
            using var pipe = new NamedPipeClientStream(".", "EasyWall.Unity.Hits.v1", PipeDirection.Out, PipeOptions.Asynchronous);
            await pipe.ConnectAsync(75, timeout.Token).ConfigureAwait(false);
            if (stillValid?.Invoke() == false) return false;
            using var writer = new StreamWriter(pipe);
            var line = x.ToString("R", CultureInfo.InvariantCulture) + ";" + y.ToString("R", CultureInfo.InvariantCulture);
            await writer.WriteLineAsync(line.AsMemory(), timeout.Token).ConfigureAwait(false);
            await writer.FlushAsync(timeout.Token).ConfigureAwait(false);
            return true;
        }
        catch (TimeoutException) { return false; }
        catch (OperationCanceledException) { return false; }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
        finally
        {
            if (entered) PipeSendGate.Release();
            Interlocked.Decrement(ref _pipePending);
        }
    }

    private async Task SendWebBallClickAsync(double x, double y)
    {
        var generation=Interlocked.Read(ref _inputGeneration);
        await _webInputGate.WaitAsync();
        try
        {
            var window = _webProjection;
            if (window is null || GameInputSuspended || !_touchEnabled || generation!=Interlocked.Read(ref _inputGeneration)) return;
            await window.PointerAsync(x, y, "down");
            await window.PointerAsync(x, y, "up");
        }
        catch (Exception ex) { LidarStatus.Text = "Labdatalálat továbbítása: " + ex.Message; }
        finally { _webInputGate.Release(); }
    }
    private async void Calibrate_Click(object sender,RoutedEventArgs e)
    {
        if (_lidarTransition || _applicationBusy || GameInputSuspended || _lidarControllerWindow?.IsBusy==true
            || _lidar?.State!=LidarConnectionState.Scanning)
        { LidarStatus.Text="A kalibrációhoz indítsd el a LiDAR szkennelést, és zárd be a szűrőszerkesztőt."; return; }
        if (DisplayCombo.SelectedItem is not DisplayProfile display || !display.Online)
        { LidarStatus.Text="Válassz működő célkijelzőt."; return; }
        if (!int.TryParse(CalibrationSamplesText.Text,out int count) || count is <1 or >1000
            || !int.TryParse(SampleWidthText.Text,out int sw) || sw is <1 or >12000
            || !int.TryParse(SampleHeightText.Text,out int sh) || sh is <1 or >12000)
        { LidarStatus.Text="Mintaszám: 1–1000; mintaterület: 1–12000 mm oldalanként."; return; }
        bool useBoundary=BoundaryTraceCheck.IsChecked==true;
        var orientations=_sharedLidar.PointFilters.CurrentSnapshot.OfType<LidarOrientationFilter>().ToArray();
        var startGeneration=++_wizardStartGeneration;
        try
        {
            var full=ProjectionGeometry.Placement(display,_settings.ProjectionWidth,_settings.ProjectionHeight,
                _settings.ProjectionOffsetX,_settings.ProjectionOffsetY);
            var visible=ProjectionGeometry.VisiblePart(display,full);
            if (visible.Width<80 || visible.Height<80) throw new InvalidOperationException("Legalább 80×80 látható pixel szükséges.");
            _browserBeforeCalibration=Browser.Visibility;
            _wizardBackupConfig=_lidar.CaptureConfig();
            _wizardFiltersChanged=false;
            _wizardBoundaryEnabled=useBoundary; _wizardBoundarySummary=null;
            _calibrationStarting=true;
            InvalidatePendingHits();
            _lidar.SetCalibrationSampling(true);
            _lidarHitTestWindow?.Close();
            LidarDetailsToggle.IsChecked=true;
            SetWizardControls(true);
            CalibrationMarginPanel.Visibility=Visibility.Collapsed;
            CalibrationStatus.Text="A játékbemenet lezárása...";
            CalibrationResultsText.Text="";
            PauseCalibrationButton.IsEnabled=false;
            RetryCalibrationButton.Visibility=BackCalibrationButton.Visibility=ConfirmCalibrationPointButton.Visibility=AcceptCalibrationButton.Visibility=Visibility.Collapsed;
            // A már elindult webes bemenet és pipe írás lezárul, mielőtt a
            // háttértanulás elindul. Az érvénytelenített várakozó találatok kimaradnak.
            if (!await _webInputGate.WaitAsync(TimeSpan.FromSeconds(2))) throw new InvalidOperationException("A webes bemenet még nem zárult le.");
            _webInputGate.Release();
            if (!_calibrationStarting || _wizardStartGeneration!=startGeneration) return;
            if (!await PipeSendGate.WaitAsync(TimeSpan.FromSeconds(2))) throw new InvalidOperationException("A Named Pipe bemenet még nem zárult le.");
            PipeSendGate.Release();
            if (!_calibrationStarting || _wizardStartGeneration!=startGeneration) return;
            if (_lidar?.State!=LidarConnectionState.Scanning) throw new InvalidOperationException("A LiDAR szkennelés megszakadt.");
            _settings.CalibrationRequiredSamples=count; _settings.CalibrationSampleWidthMm=sw; _settings.CalibrationSampleHeightMm=sh;
            SaveHostSettings();
            if (!useBoundary)
            {
                var placement=new LidarPlacementWindow(full.Width,full.Height,orientations.FirstOrDefault(),
                    _sharedLidar.PointFilters.CurrentSnapshot.Any(f=>f is LidarQualityFilter),
                    _sharedLidar.PointFilters.CurrentSnapshot.Any(f=>f is LidarWindowFilter)) { Owner=this };
                if (placement.ShowDialog()!=true) { CancelWizard(restore:true); return; }
                if (_lidar?.State!=LidarConnectionState.Scanning) throw new InvalidOperationException("A LiDAR szkennelés megszakadt.");
                var chosenPlacement=placement.Placement;
                _wizardPreparedFilters=_lidar.PrepareManualCalibration(chosenPlacement,placement.UseQuality,placement.UseWindow);
                _wizardBoundarySummary=$"Kézi tájolás: 0° → {chosenPlacement.AngleOffset:0}° · {(chosenPlacement.ReverseAngle?"fordított":"normál")} forgásirány";
            }
            else
            {
                // A kerületbejárás felülbírálja a régi kézi tájolást, de csak a
                // tranzakcióban; megszakításkor az eredeti profil áll vissza.
                var chain=_sharedLidar.PointFilters.CurrentSnapshot;
                var orientation=(LidarOrientationFilter?)orientations.FirstOrDefault()?.Snapshot() ?? new LidarOrientationFilter();
                orientation.AutoFromCalibration=true; orientation.PlacementX=orientation.PlacementY=null;
                orientation.OffsetX=orientation.OffsetY=0;
                _wizardPreparedFilters=_lidar.PrepareManualCalibration(orientation,chain.Any(f=>f is LidarQualityFilter),true);
            }
            _calibration.Begin(full.Width,full.Height,new PixelRect(visible.X-full.X,visible.Y-full.Y,visible.Width,visible.Height),count,sw,sh,traceBoundary:useBoundary,verifyQuiet:true,stepwise:true,
                useQuality:_wizardPreparedFilters.Any(f=>f is LidarQualityFilter),useWindow:_wizardPreparedFilters.Any(f=>f is LidarWindowFilter));
            _wizardPreviewInstalled=false; _wizardLastStage=CalibrationStage.Inactive;
            _calibrationStarting=false;
            SetWizardControls(true);
            _projectionCalibration=new CalibrationProjectionWindow(display,full.Width,full.Height,_settings.ProjectionOffsetX,_settings.ProjectionOffsetY,UseDisplayScalingCheck.IsChecked==true);
            var window=_projectionCalibration;
            window.Closed+=(_,_)=> { if (ReferenceEquals(_projectionCalibration,window)) { _projectionCalibration=null; CancelWizard(restore:true); } };
            window.KeyDown+=(_,key)=>
            {
                if (key.Key==System.Windows.Input.Key.Escape) CancelCalibration_Click(this,new RoutedEventArgs());
                else if (key.Key==System.Windows.Input.Key.Back) BackCalibration_Click(this,new RoutedEventArgs());
                else if (key.Key==System.Windows.Input.Key.R) RetryCalibration_Click(this,new RoutedEventArgs());
                else if (key.Key==System.Windows.Input.Key.P) PauseCalibration_Click(this,new RoutedEventArgs());
                else if (key.Key is System.Windows.Input.Key.Add or System.Windows.Input.Key.OemPlus)
                    AdjustCalibrationMargin(10);
                else if (key.Key is System.Windows.Input.Key.Subtract or System.Windows.Input.Key.OemMinus)
                    AdjustCalibrationMargin(-10);
                else if (key.Key==System.Windows.Input.Key.Enter)
                {
                    if (_calibration.Stage==CalibrationStage.Review) AcceptCalibration_Click(this,new RoutedEventArgs());
                    else ConfirmCalibrationPoint_Click(this,new RoutedEventArgs());
                }
                else return;
                key.Handled=true;
            };
            window.ContinueRequested+=()=>ConfirmCalibrationPoint_Click(this,new RoutedEventArgs());
            window.MarginChanged+=AdjustCalibrationMargin;
            window.Show();
            ApplyGuidedStage();
            RenderWizard();
            LidarStatus.Text="Kalibrálás – játékbemenet szünetel.";
        }
        catch (Exception ex)
        {
            if (_wizardStartGeneration!=startGeneration) return;
            CancelWizard(restore:true);
            LidarStatus.Text="Kalibrálás indítása: "+ex.Message;
        }
    }

    private void SetWizardControls(bool active)
    {
        CalibrationWizardPanel.Visibility=active ? Visibility.Visible : Visibility.Collapsed;
        CalibrationOverlay.Visibility=active ? Visibility.Visible : Visibility.Collapsed;
        NewCalibrationButton.IsEnabled=!active;
        CancelCalibrationButton.IsEnabled=active;
        CalibrationOptionsPanel.IsEnabled=!active;
        BoundaryTraceCheck.IsEnabled=!active;
        ProjectionSettingsPanel.IsEnabled=!active;
        LidarScanControls.IsEnabled=!active && !_lidarTransition;
        LidarCombo.IsEnabled=SavedCalibrationCombo.IsEnabled=DisplayCombo.IsEnabled=!active && !_lidarTransition;
        Browser.Visibility=active ? Visibility.Collapsed : _browserBeforeCalibration;
        GamePreviewGrid.IsHitTestVisible=!active;
        RefreshHostFilterEditor();
        UpdateApplicationControls();
    }

    private void ApplyGuidedStage()
    {
        if(_lidar is null) return;
        var stage=_calibration.Stage;
        bool raw=stage==CalibrationStage.RawReview, quality=stage==CalibrationStage.QualityReview;
        bool oriented=stage==CalibrationStage.OrientationReview;
        bool threshold=stage is CalibrationStage.Background or CalibrationStage.BackgroundFailed or CalibrationStage.ThresholdReview;
        if(raw||quality||oriented||threshold||stage==CalibrationStage.WindowReview)
        {
            IEnumerable<ILidarPointFilter> next=_wizardPreparedFilters;
            if(raw) next=[];
            else if(quality) next=next.Where(f=>f is LidarQualityFilter);
            else if(oriented) next=next.Where(f=>f is LidarQualityFilter or LidarOrientationFilter);
            else if(threshold) next=next.Where(f=>f is LidarQualityFilter or LidarOrientationFilter or LidarGeometricThresholdFilter);
            else next=next.Where(f=>f is not LidarCalibrationFilter);
            var proposed=next.ToArray();
            if(!_sharedLidar.PointFilters.CurrentSnapshot.SequenceEqual(proposed)) _sharedLidar.PointFilters.SetFilters(proposed);
            _wizardPreviewInstalled=false;
            _lidarControllerWindow?.RefreshHostFilters();
        }
        if(stage==CalibrationStage.RefinedThresholdReview)
        {
            _sharedLidar.PointFilters.SetFilters(_wizardPreparedFilters.Where(f=>f is LidarQualityFilter or LidarOrientationFilter or LidarGeometricThresholdFilter));
            _lidarControllerWindow?.RefreshHostFilters();
        }
        _wizardLastStage=stage;
    }

    private void StartWizardBackground()
    {
        if (_lidar is null) { CancelWizard(restore:true); return; }
        try
        {
            _wizardFiltersChanged=false;
            ApplyGuidedStage();
            _lidar.StartLearning(useObservedCoverage:true);
        }
        catch (Exception ex) { _calibration.FinishBackground(false,ex.Message); }
        RenderWizard();
    }

    private void CalibrationMarginDecrease_Click(object sender,RoutedEventArgs e)=>AdjustCalibrationMargin(-10);
    private void CalibrationMarginIncrease_Click(object sender,RoutedEventArgs e)=>AdjustCalibrationMargin(10);
    private void AdjustCalibrationMargin(int delta)
    {
        if(_lidar is null || _calibration.Paused || _calibration.Stage is not (CalibrationStage.ThresholdReview or CalibrationStage.RefinedThresholdReview)) return;
        _lidar.DeviationThresholdMm=Math.Clamp(_lidar.DeviationThresholdMm+delta,0,12000);
        RenderWizard();
    }

    private void StartRefinementLearning()
    {
        try
        {
            if(_lidar is null || !_lidar.HasThreshold) throw new InvalidOperationException("Az új tájolás utáni háttértanuláshoz Threshold szükséges.");
            var refined=_sharedLidar.PointFilters.CurrentSnapshot;
            if(refined.Any(f=>f is LidarWindowFilter)) _wizardPreparedFilters=refined;
            _sharedLidar.PointFilters.SetFilters(_wizardPreparedFilters.Where(f=>f is LidarQualityFilter or LidarOrientationFilter or LidarGeometricThresholdFilter));
            _wizardLastStage=CalibrationStage.RefineBackground;
            _lidar.StartLearning(useObservedCoverage:true);
        }
        catch(Exception ex) { _calibration.FinishBackground(false,ex.Message); }
        RenderWizard();
    }

    private void PauseWizard()
    {
        if (!_calibration.Pause()) return;
        // A varázsló automatikus háttértanulása sem folytatódhat a szünet alatt.
        if (_calibration.Stage is CalibrationStage.Background or CalibrationStage.RefineBackground)
        {
            try { _lidar?.PauseBackgroundLearning(); }
            catch (Exception ex) { LidarStatus.Text="Háttértanulás szüneteltetése: "+ex.Message; }
        }
        RenderWizard();
    }

    private void PauseCalibration_Click(object sender,RoutedEventArgs e)
    {
        if (!_calibration.Active || _hostFilterChange || _lidar is null) return;
        if (!_calibration.Paused) { PauseWizard(); return; }
        if (!_lidar.HasThreshold && _calibration.Stage is not (CalibrationStage.RawReview or CalibrationStage.QualityReview or CalibrationStage.OrientationReview))
        { LidarStatus.Text="A kalibráció Threshold szűrőt igényel."; return; }
        if (_lidar.IsLearning)
        {
            LidarStatus.Text="Fejezd be a szűrő tanulását (pl. Threshold Active/Stable), majd folytasd a kalibrációt.";
            return;
        }
        bool useExisting=_wizardFiltersChanged && _lidar.HasActiveBackground;
        _calibration.Resume(useExisting);
        if (_calibration.Stage==CalibrationStage.Background) StartWizardBackground();
        else if(_calibration.Stage==CalibrationStage.RefineBackground) StartRefinementLearning();
        else if(_calibration.Stage!=_wizardLastStage) ApplyGuidedStage();
        _projectionCalibration?.Show();
        RenderWizard();
    }

    private void RetryCalibration_Click(object sender,RoutedEventArgs e)
    {
        if (!_calibration.Active || _calibration.Paused) return;
        _calibration.Retry();
        if (_calibration.Stage==CalibrationStage.Background) StartWizardBackground();
        else if(_calibration.Stage==CalibrationStage.RefineBackground) StartRefinementLearning();
        else { if(_calibration.Stage!=_wizardLastStage) ApplyGuidedStage(); RenderWizard(); }
    }
    private void BackCalibration_Click(object sender,RoutedEventArgs e)
    {
        if (!_calibration.Active || _calibration.Paused) return;
        if(_wizardPreviewInstalled)
        {
            _sharedLidar.PointFilters.SetFilters(_wizardPreparedFilters.Where(f=>f is not LidarCalibrationFilter));
            _wizardPreviewInstalled=false;
        }
        _calibration.Back();
        if(!_calibration.Active) {CancelWizard(restore:true);return;}
        if(_calibration.Stage==CalibrationStage.Background) StartWizardBackground();
        else if(_calibration.Stage==CalibrationStage.RefineBackground) StartRefinementLearning();
        else { ApplyGuidedStage(); RenderWizard(); }
    }
    private void ConfirmCalibrationPoint_Click(object sender,RoutedEventArgs e)
    {
        if (_calibration.Paused || _lidar is null) return;
        if(_calibration.Stage is CalibrationStage.RawReview or CalibrationStage.QualityReview or CalibrationStage.OrientationReview
            or CalibrationStage.ThresholdReview or CalibrationStage.RefinedThresholdReview or CalibrationStage.WindowReview)
        {
            if(!_lidar.HasRecentRawData) { LidarStatus.Text="Nincs friss LiDAR mérés.";return; }
            if((_calibration.Stage is CalibrationStage.ThresholdReview or CalibrationStage.RefinedThresholdReview or CalibrationStage.WindowReview)
                && (!_lidar.HasActiveBackground || !_sharedLidar.PointFilters.CurrentSnapshot.Any(f=>f is LidarGeometricThresholdFilter {Status:LidarThresholdStatus.Active})))
            {LidarStatus.Text="A jóváhagyáshoz aktív geometriai háttérszűrő szükséges.";return;}
        }
        if(!_calibration.ConfirmPoint()) return;
        if(_calibration.Stage==CalibrationStage.Background) StartWizardBackground();
        else { ApplyGuidedStage(); RenderWizard(); }
    }
    private void TickCalibrationWizard()
    {
        if (!_calibration.Active) return;
        if (_lidar?.State!=LidarConnectionState.Scanning)
        { CancelWizard(restore:true); LidarStatus.Text="A LiDAR szkennelés megszakadt. Az előző kalibráció visszaállítva."; return; }
        if (_calibration.Paused) {RenderWizard();return;}
        if (_calibration.BackgroundElapsed())
        {
            try
            {
                _lidar.StopLearning();
                if (!_lidar.HasActiveBackground || _lidar.CoveredAngleCount<30)
                    _calibration.FinishBackground(false,$"Kevés megfigyelt szög ({_lidar.CoveredAngleCount}/360, ebből {_lidar.MeasuredAngleCount} mért háttér). Újra vagy Vissza.");
                else
                {
                    _calibration.FinishBackground(true);
                    ApplyGuidedStage();
                }
            }
            catch (Exception ex) { _calibration.FinishBackground(false,ex.Message); }
        }
        _calibration.Advance(backgroundInputAvailable:_lidar.HasActiveBackground && _lidar.HasRecentRawData && !_lidar.IsLearning);
        if(_calibration.Stage==CalibrationStage.BoundaryReview && _calibration.Boundary is { } boundary)
        {
            try
            {
                var computed=_lidar.ApplyBoundaryGeometry(boundary);
                _wizardBoundarySummary=$"Tájolás: {computed.Angle:0.0}° · tükrözés: {(computed.Mirrored?"igen":"nem")} · Window: X {computed.Left}…{computed.Right}, Y {computed.Top}…{computed.Bottom} mm";
                _lidarControllerWindow?.RefreshHostFilters();
                _calibration.CompleteBoundary(true);
                StartRefinementLearning();
            }
            catch(Exception ex) { _calibration.CompleteBoundary(false,ex.Message); }
        }
        RenderWizard();
    }
    private void RenderWizard()
    {
        if (!_calibration.Active) return;
        var snap=_calibration.Snapshot();
        bool paused=_calibration.Paused;
        PauseCalibrationButton.IsEnabled=true;
        PauseCalibrationButton.Content=paused ? "▶ Folytatás" : "⏸ Szünet";
        RetryCalibrationButton.IsEnabled=BackCalibrationButton.IsEnabled=!paused;
        CalibrationStatus.Text=snap.Description;
        var lines=snap.Recorded.Select((p,i)=>$"{p.Number}. pont: {p.ScreenX:0},{p.ScreenY:0} px ← {p.Angle:0.0}° / {p.Distance:0} mm · {p.Samples} jó minta"
            +(snap.ErrorsPixels is { } errors ? $" · eltérés: {errors[i]:0.0} px" : ""));
        CalibrationResultsText.Text=string.Join(Environment.NewLine,(_wizardBoundarySummary is null?lines:lines.Prepend(_wizardBoundarySummary)));
        RetryCalibrationButton.Visibility=snap.Stage==CalibrationStage.Review ? Visibility.Collapsed : Visibility.Visible;
        BackCalibrationButton.Visibility=Visibility.Visible;
        ConfirmCalibrationPointButton.Visibility=snap.IsFilterReview || snap.Stage is CalibrationStage.Collecting or CalibrationStage.PointReady
            or CalibrationStage.BoundaryCollecting or CalibrationStage.BoundaryReady ? Visibility.Visible : Visibility.Collapsed;
        ConfirmCalibrationPointButton.Content=snap.IsFilterReview?"Tovább":"Pont rögzítése";
        bool marginReview=snap.Stage is CalibrationStage.ThresholdReview or CalibrationStage.RefinedThresholdReview;
        CalibrationMarginPanel.Visibility=marginReview?Visibility.Visible:Visibility.Collapsed;
        CalibrationMarginPanel.IsEnabled=!paused;
        CalibrationMarginText.Text=$"Belső margin: {_lidar?.DeviationThresholdMm:0} mm";
        ConfirmCalibrationPointButton.IsEnabled=!paused && snap.CanConfirm;
        AcceptCalibrationButton.Visibility=snap.Completed ? Visibility.Visible : Visibility.Collapsed;
        bool aligned=!snap.Completed || _lidar?.IsOrientationAligned(snap.Recorded)==true;
        if (!aligned && snap.CanAccept)
        {
            snap=snap with { CanAccept=false, Description="A mért kép iránya eltér a megadott tájolástól. Szakítsd meg, és állítsd helyesen a 0° és 90° irányát." };
            CalibrationStatus.Text=snap.Description;
        }
        AcceptCalibrationButton.IsEnabled=!paused && snap.CanAccept;
        // Preview the final mapping while input is still suspended. Nothing is persisted until Accept.
        if(snap.Stage==CalibrationStage.Review && snap.CanAccept && !_wizardPreviewInstalled && !paused && _lidar is not null)
        {
            var beforePreview=_sharedLidar.PointFilters.CurrentSnapshot;
            try
            {
                _lidar.InstallCalibration(snap.Recorded.ToArray(),_settings.ProjectionWidth,_settings.ProjectionHeight,
                    _settings.TargetDisplayId,_settings.ProjectionOffsetX,_settings.ProjectionOffsetY,
                    (DisplayCombo.SelectedItem as DisplayProfile)?.OrientationDegrees);
                _lidar.FitWindowsToCalibration();
                _wizardPreviewInstalled=true;
                _lidarControllerWindow?.RefreshHostFilters();
            }
            catch(Exception ex)
            {
                _sharedLidar.PointFilters.SetFilters(beforePreview);
                snap=snap with {CanAccept=false,Description="Leképezés előnézet: "+ex.Message};
                CalibrationStatus.Text=snap.Description;
                AcceptCalibrationButton.IsEnabled=false;
            }
        }
        if(_projectionCalibration is { } projection && _lidar is { } source)
        {
            var sonar=source.CaptureCalibrationSonar();
            projection.Update(snap,sonar.Previous,sonar.Current,sonar.Layers,source.DeviationThresholdMm);
        }
    }

    private void Tick()
    {
        UpdateLidarStatusIndicator();
        if (_testHitsDirty)
        {
            _testHitsDirty = false;
            _lidarHitTestWindow?.RenderPending();
        }
        _recordForeground = !_lidarTransition && _lidar?.State == LidarConnectionState.Scanning && _lidar.CanPublishHits && !_hostFilterChange
            && HasValidCalibration
            && !GameInputSuspended;
        if (_activeSource == GameSourceKind.WallGames && _externalGame.HasExited && _externalGame.IsProcessAlive)
        {
            if (_externalGame.TryRefreshAttachedWindow()) _wallGamesWindowMissingSince = null;
            else _wallGamesWindowMissingSince ??= DateTimeOffset.UtcNow;
        }
        else _wallGamesWindowMissingSince = null;
        if (_externalGame.HasExited && (_wallGamesWindowMissingSince is null ||
            DateTimeOffset.UtcNow - _wallGamesWindowMissingSince.Value > TimeSpan.FromSeconds(8)))
        {
            Interlocked.Increment(ref _inputGeneration);
            _lastWallGamesDisplayId = null;
            _externalGame.ReleaseExitedProcess();
            CloseOwnedWallGames();
            ExternalPreviewImage.Source = null;
            ExternalPreviewPanel.Visibility = Visibility.Collapsed;
            if (_webProjection is null)
            {
                if (GameInputSuspended) _browserBeforeCalibration=Visibility.Collapsed;
                else Browser.Visibility = Visibility.Collapsed;
            }
            _activeSource = null; UpdateApplicationControls(); CloseExternalProjection();
            GameStatus.Text = "A külső játék befejeződött.";
        }
        if (DateTimeOffset.UtcNow - _lastDisplayRefresh >= TimeSpan.FromSeconds(3))
        {
            _lastDisplayRefresh = DateTimeOffset.UtcNow;
            RefreshDetectedDisplays();
        }
        if (_webProjection is not null && DateTimeOffset.UtcNow - _lastWebCapture > TimeSpan.FromMilliseconds(1200))
        {
            _lastWebCapture = DateTimeOffset.UtcNow;
            CaptureWebPreview();
        }
        var enabledNow = !_lidarTransition && HasValidCalibration && !GameInputSuspended
            && CalibrationOverlay.Visibility != Visibility.Visible
            && LidarGameClicksCheck.IsChecked == true && _lidar?.State == LidarConnectionState.Scanning && _lidar.CanPublishHits && !_hostFilterChange;
        if (_touchEnabled && !enabledNow)
        {
            Interlocked.Increment(ref _inputGeneration);
            if (HasBuiltInGame) foreach (var input in _gameInputTracker.Release(DateTimeOffset.UtcNow)) SendBuiltInInput(input);
            else _gameInputTracker.Reset();
            _externalGame.ReleasePointer();
            if (_webProjection is not null) _ = SendWebPointerAsync(.5, .5, "up");
        }
        _touchEnabled = enabledNow;
        if (enabledNow && HasBuiltInGame)
            foreach (var input in _gameInputTracker.PollExpired(DateTimeOffset.UtcNow))
                SendBuiltInInput(input);
        if (_externalGame.IsRunning && DateTimeOffset.UtcNow - _lastPreviewCapture >= TimeSpan.FromMilliseconds(200))
        {
            _lastPreviewCapture = DateTimeOffset.UtcNow;
            try
            {
                SyncWallGamesDisplay();
                UpdateExternalProjection(reconfigure: false);
                // Ha a tükrözés fedi a forrásablakot, a képernyőmásolás visszacsatolást okozna.
                var frame = _externalGame.CaptureVisibleClient(allowDesktopFallback: !ExternalProjectionOverlapsClient(),
                    nativeDesktopOnly: _activeSource == GameSourceKind.WallGames);
                if (frame is not null)
                {
                    ExternalPreviewImage.Source = frame;
                    _externalProjection?.SetFrame(frame);
                    _previewErrorReported = false;
                }
                else if (_externalProjection is not null && !_previewErrorReported)
                {
                    GameStatus.Text = "A program képe nem rögzíthető. Helyezd a forrásablakot a vetítési területen kívülre.";
                    _previewErrorReported = true;
                }
            }
            catch (Exception ex)
            {
                if (!_previewErrorReported) GameStatus.Text = $"Előnézeti képrögzítés: {ex.Message}";
                _previewErrorReported = true;
            }
        }
        TickCalibrationWizard();
    }

    private void GamePreview_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (GameMouseLidarPosition is null || GamePreviewGrid is null) return;
        if (GameInputSuspended)
        {
            GameMouseLidarPosition.Visibility = Visibility.Collapsed;
            return;
        }
        GameMouseLidarPosition.Visibility = Visibility.Visible;
        if (!TryCalibrationScale(out var previewCalibration,out var previewScaleX,out var previewScaleY) || GamePreviewGrid.ActualWidth <= 0 || GamePreviewGrid.ActualHeight <= 0)
        {
            GameMouseLidarPosition.Text = "LiDAR: kalibráció szükséges";
            return;
        }
        var p = e.GetPosition(GamePreviewGrid);
        var sx = p.X / GamePreviewGrid.ActualWidth * _settings.ProjectionWidth;
        var sy = p.Y / GamePreviewGrid.ActualHeight * _settings.ProjectionHeight;
        var lidar = previewCalibration!.Inverse(sx/previewScaleX, sy/previewScaleY);
        if (lidar is null)
        {
            GameMouseLidarPosition.Text = "LiDAR: ezen a ponton nincs leképezés";
            return;
        }
        var radians = lidar.Value.Angle * Math.PI / 180d;
        var x = lidar.Value.Distance * Math.Cos(radians);
        var y = lidar.Value.Distance * Math.Sin(radians);
        if (_lidar is not null) (x,y)=_lidar.Orient(x,y);
        GameMouseLidarPosition.Text = $"LiDAR: X {x:+0;-0;0} mm | Y {y:+0;-0;0} mm";
    }
    private void GamePreview_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (GameMouseLidarPosition is not null) GameMouseLidarPosition.Visibility = Visibility.Collapsed;
    }
    private void AcceptCalibration_Click(object sender,RoutedEventArgs e)
    {
        var snap=_calibration.Snapshot();
        if (_lidar is null || _calibration.Paused || _lidar.IsLearning || !_wizardPreviewInstalled || !snap.CanAccept || ProjectionCalibration.TryCreate(snap.Recorded) is null) return;
        var previous=_sharedLidar.PointFilters.CurrentSnapshot;
        bool savedToDisk=false;
        try
        {
            // The guided perimeter has already established the frame and Window.
            // Fine calibration is raw-polar and must not reset the just-computed physical limits.
            bool oriented=_calibration.Boundary is not null;
            // A kézi irányt nem írhatja felül az ötpontos leképezés.
            if (!_lidar.HasActiveBackground || !_lidar.HasRecentRawData)
                throw new InvalidOperationException("Nincs friss, aktívan szűrt háttérmérés.");
            if (!_lidar.IsOrientationAligned(snap.Recorded))
                throw new InvalidOperationException("A mért kép iránya eltér a beállított tájolástól. Indíts új kalibrációt helyes 0° és 90° iránnyal.");
            _lidar.InstallCalibration(snap.Recorded.ToArray(),_settings.ProjectionWidth,_settings.ProjectionHeight,
                _settings.TargetDisplayId,_settings.ProjectionOffsetX,_settings.ProjectionOffsetY,
                (DisplayCombo.SelectedItem as DisplayProfile)?.OrientationDegrees,refreshAll:_calibration.Boundary is not null);
            _lidar.FitWindowsToCalibration();
            var limits=_lidar.GetBoxLimits();
            var saved=_calibration.Save(_lidar.SerialNumber,_settings.TargetDisplayId,_lidar.GetLearnedDistances(),
                leftLimit:limits.Left,rightLimit:limits.Right,topLimit:limits.Top,bottomLimit:limits.Bottom,
                useDisplayScaling:UseDisplayScalingCheck.IsChecked==true,minimumDistanceMm:_lidar.MinimumDistanceMm,
                deviationThresholdMm:_lidar.DeviationThresholdMm,lidarConfigJson:_lidar.CaptureConfig(),
                projectionOffsetX:_settings.ProjectionOffsetX,projectionOffsetY:_settings.ProjectionOffsetY,name:CalibrationNameText.Text.Trim(),calibrationFilterManaged:true);
            savedToDisk=true;
            _activeProfile=saved.Profile;
            _activeProfilePath=saved.Path;
            _calibrationLoadFailed=false;
            _settings.LastCalibrations[CalibrationKey(_lidar.SerialNumber)]=saved.Path;
            SaveHostSettings();
            CancelWizard(restore:false);
            RefreshSavedCalibrations();
            ClearLidarHitTest_Click(this,new RoutedEventArgs());
            EnableLidarClicksIfCalibrated();
            LidarStatus.Text="Kalibráció mentve és aktív: "+CurrentCalibration!.Mode+"."+(oriented ? " Automatikus tájolás beállítva." : "");
        }
        catch (Exception ex) { if (!savedToDisk) _sharedLidar.PointFilters.SetFilters(previous); LidarStatus.Text="Kalibráció mentése: "+ex.Message; }
    }
    private void CancelCalibration_Click(object sender,RoutedEventArgs e) => CancelWizard(restore:true);

    /// <summary>A varázsló egy tranzakció: az előző aktív leképezés érintetlen,
    /// az eredeti fizikai szűrőket megszakításkor azonnal visszatöltjük.</summary>
    private void CancelWizard(bool restore)
    {
        if (!GameInputSuspended && _wizardBackupConfig is null) return;
        ++_wizardStartGeneration;
        _calibrationStarting=false;
        InvalidatePendingHits();
        try
        {
            if (restore && _lidar is not null && _wizardBackupConfig is string config)
                _lidar.RestoreConfig(config);
            if (restore) LidarStatus.Text="Kalibrálás megszakítva – az előző beállítások visszaálltak.";
        }
        catch (Exception ex)
        {
            _calibrationLoadFailed=true;
            LidarStatus.Text="Korábbi kalibráció visszaállítása sikertelen: "+ex.Message;
        }
        finally
        {
            _lidar?.SetCalibrationSampling(false);
            _wizardBackupConfig=null;
            _wizardFiltersChanged=false; _wizardBoundaryEnabled=false; _wizardBoundarySummary=null; _wizardPreparedFilters=[]; _wizardPreviewInstalled=false; _wizardLastStage=CalibrationStage.Inactive;
            _calibration.Cancel();
            CloseProjectionCalibration();
            SetWizardControls(false);
            EnableLidarClicksIfCalibrated();
        }
    }

    private void CloseProjectionCalibration()
    {
        if (_projectionCalibration is null) return;
        var window=_projectionCalibration;
        _projectionCalibration=null;
        window.Close();
    }
    private async void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (_closeApproved) return;
        e.Cancel = true;
        if (_closingHost || _lidarTransition || _applicationBusy || _hostFilterChange) return;
        _closingHost = true;
        _timer.Stop();
        if (GameInputSuspended) CancelWizard(restore:true);
        InvalidatePendingHits();
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= DisplaySettingsChanged;
        try
        {
            if (_lidarControllerWindow is { } window)
            {
                await window.ShutdownAsync();
                window.Close();
            }
            await ReleaseHostLidarAsync();
            await _sharedLidar.DisposeAsync();
        }
        catch (Exception ex) { LidarStatus.Text = "LiDAR bezárás: " + ex.Message; }
        finally
        {
            _projectionRecorder.Dispose();
            CloseExternalProjection();
            _externalGame.Dispose();
            CloseOwnedWallGames();
            CloseWebProjection();
            CloseProjectionCalibration();
            _lidarHitTestWindow?.Close();
            _lidarHitTestWindow = null;
            _closeApproved = true;
            Dispatcher.BeginInvoke(new Action(Close));
        }
    }
}

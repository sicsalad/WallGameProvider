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
    private readonly Queue<(LidarForegroundEventArgs Hit, bool Forward)> _pendingHits = new();
    private bool _hitDrainScheduled, _testHitsDirty;
    private static readonly SemaphoreSlim PipeSendGate = new(1, 1);
    private static int _pipePending;
    private long _inputGeneration;
    private volatile bool _recordForeground;
    private Lidar.LidarWindow? _newLidarControllerWindow;
    private readonly CalibrationSession _calibration = new();
    private bool _orientationStage;
    private System.Windows.Point? _calibrationMouse;
    private readonly LidarTouchDetector _touch = new();
    private readonly BuiltInGameInputTracker _gameInputTracker = new();
    private bool _embeddedBuiltInGame;
    private readonly object _lidarDiagnosticsGate = new();
    private LidarForegroundEventArgs? _lastLidarDeviation;
    private DateTimeOffset _lastLidarDeviationAt;
    private long _lidarDeviationCount;
    private readonly Queue<(DateTimeOffset At, float Angle, float Distance)> _recentLidarHits = new();
    private double _sonarDisplayRange = 6000;
    private LidarHitTestWindow? _lidarHitTestWindow;
    private int _lidarTestHitNumber;
    private readonly List<string> _actualHitLines = new();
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
    private DateTimeOffset _learningUntil;
    private CalibrationProjectionWindow? _projectionCalibration;
    private bool _ready;
    private DateTimeOffset _lastPreviewCapture;
    private bool _previewErrorReported;
    public GameHostWindow()
    {
        InitializeComponent();
        _displays = DisplayProfiles.Discover();
        RefreshDisplayList();
        MiniGameResultLog.SetTeam(_settings.ActiveTeam);
        RefreshTeamList();
        MiniGamesCombo.ItemsSource = MiniGameCatalog.Discover();
        MiniGamesCombo.SelectedIndex = MiniGamesCombo.Items.Count > 0 ? 0 : -1;
        UrlCombo.ItemsSource = _settings.UrlHistory;
        UrlCombo.Text = _settings.Url;
        GameW.Text = _settings.GameWidth.ToString();
        GameH.Text = _settings.GameHeight.ToString();
        ProjectionW.Text = _settings.ProjectionWidth.ToString();
        ProjectionH.Text = _settings.ProjectionHeight.ToString();
        ProjectionOffsetX.Text = _settings.ProjectionOffsetX.ToString();
        ProjectionOffsetY.Text = _settings.ProjectionOffsetY.ToString();
        FullDisplayProjectionCheck.IsChecked = _settings.ProjectionUseFullDisplay;
        UpdateFullDisplayProjectionFields();
        _externalGame.MouseMode = _settings.MouseMode == ExternalMouseMode.NamedPipe ? ExternalMouseMode.Background : _settings.MouseMode;
        ExternalMouseModeCombo.SelectedIndex = (int)_settings.MouseMode;
        ActiveInputModeText.Text = "Kiválasztott kommunikáció: " + InputModeLabel(_settings.MouseMode);
        ApplyPreviewStretch();
        PreviewMode.SelectedIndex = (int)_settings.PreviewMode;
        ProjectionMode.SelectedIndex = (int)_settings.ProjectionMode;
        _ready = true;
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += DisplaySettingsChanged;
    }
    private void RefreshDisplayList()
    {
        var selected = _settings.TargetDisplayId;
        DisplayCombo.ItemsSource = null;
        DisplayCombo.ItemsSource = _displays;
        DisplayCombo.SelectedItem = _displays.FirstOrDefault(x => x.Id == selected) ?? _displays.FirstOrDefault();
    }
    private void DisplayCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DisplayCombo.SelectedItem is not DisplayProfile d)
        {
            DisplayDetectedInfo.Text = "Nincs kiválasztott kijelző.";
            return;
        }
        DisplayDetectedInfo.Text = d.Online
            ? $"Tényleges: {d.PhysicalX},{d.PhysicalY} · {d.PhysicalWidth}×{d.PhysicalHeight} px · DPI {d.DpiX}/{d.DpiY} · forgatás {d.OrientationDegrees}° · EDID: {d.EdidManufacturer} {d.EdidModel} {d.EdidSerial} · {(d.Primary ? "elsődleges" : "másodlagos")}"
            : "Offline profil – nincs ellenőrizhető fizikai kijelző.";
        _settings.TargetDisplayId = d.Id;
        if (_ready && _activeProfile is not null && _activeProfile.DisplayId != d.Id)
        {
            InvalidatePendingHits(); _activeCalibration = null; _activeProfile = null;
            ClearLidarHitTest_Click(this, new RoutedEventArgs());
            RefreshSavedCalibrations();
        }
        UpdateFullDisplayProjectionFields();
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
                latest.Any(n => !_displays.Any(o => o.Id == n.Id && o.HardwareId == n.HardwareId
                    && o.EdidIdentity == n.EdidIdentity && o.Online == n.Online && o.PhysicalX == n.PhysicalX && o.PhysicalY == n.PhysicalY
                    && o.PhysicalWidth == n.PhysicalWidth && o.PhysicalHeight == n.PhysicalHeight
                    && o.DpiX == n.DpiX && o.DpiY == n.DpiY && o.OrientationDegrees == n.OrientationDegrees));
            if (!changed && !force) return;
            if (_projectionCalibration is not null)
            {
                if (_lidar?.IsLearning == true) _lidar.StopLearning();
                _calibration.Cancel();
                CloseProjectionCalibration();
                CalibrationOverlay.Visibility = Visibility.Collapsed;
                LidarStatus.Text = "A kijelző elrendezése megváltozott; indítsd újra a kalibrációt.";
            }
            _displays = latest;
            _settings.TargetDisplayId = selected;
            RefreshDisplayList();
            UpdateFullDisplayProjectionFields();
            if (int.TryParse(ProjectionW.Text, out var currentWidth) && int.TryParse(ProjectionH.Text, out var currentHeight))
            {
                _settings.ProjectionWidth = currentWidth;
                _settings.ProjectionHeight = currentHeight;
            }
            RefreshActiveCalibrationGeometry();
            var target = _displays.FirstOrDefault(d => d.Id == selected);
            if ((target is null || !target.Online) && (_webProjection is not null || _externalGame.IsRunning || _projectionCalibration is not null))
            {
                if (_projectionCalibration is not null)
                {
                    _calibration.Cancel();
                    CloseProjectionCalibration();
                    CalibrationOverlay.Visibility = Visibility.Collapsed;
                }
                if (_webProjection is not null) CloseWebProjection();
                if (_externalGame.IsRunning)
                {
                    _externalGame.Stop(); // Request graceful exit; do not kill the process.
                    ExternalPreviewPanel.Visibility = Visibility.Collapsed;
                    ExternalPreviewImage.Source = null;
                }
                MirrorCheck.IsChecked = false;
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
            _settings.GameWidth = gw; _settings.GameHeight = gh;
            _settings.ProjectionWidth = pw; _settings.ProjectionHeight = ph;
            _settings.ProjectionUseFullDisplay = FullDisplayProjectionCheck.IsChecked == true;
            if (!int.TryParse(ProjectionOffsetX.Text, out var ox) || !int.TryParse(ProjectionOffsetY.Text, out var oy))
                throw new ArgumentException("Érvénytelen vetítési X/Y eltolás.");
            _settings.ProjectionOffsetX = ox; _settings.ProjectionOffsetY = oy;
            // Same-aspect resolution changes preserve calibration after rescaling.
            _settings.MouseMode = (ExternalMouseMode)Math.Clamp(ExternalMouseModeCombo.SelectedIndex, 0, 2);
            _externalGame.MouseMode = _settings.MouseMode == ExternalMouseMode.NamedPipe ? ExternalMouseMode.Background : _settings.MouseMode;
            _settings.PreviewMode = (ImageFitMode)Math.Max(0, PreviewMode.SelectedIndex);
            _settings.ProjectionMode = (ImageFitMode)Math.Max(0, ProjectionMode.SelectedIndex);
            _settings.Url = UrlCombo.Text;
            if ((_webProjection is not null || _externalGame.IsRunning)
                && DisplayCombo.SelectedItem is DisplayProfile activeDisplay)
                ProjectionGeometry.Placement(activeDisplay, pw, ph, ox, oy);
            _settings.Save();
            RefreshActiveCalibrationGeometry();
            ApplyPreviewStretch();
            ApplyProjectionToRunningGame();
            GameStatus.Text = "Beállítások mentve, a vetítési geometria alkalmazva.";
        }
        catch (Exception ex) { GameStatus.Text = ex.Message; }
    }
    private void FullDisplayProjectionChanged(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        UpdateFullDisplayProjectionFields();
        if (FullDisplayProjectionCheck.IsChecked == true)
            GameStatus.Text = "A vetítési terület a kiválasztott kijelző teljes fizikai felbontása. A futó vetítéshez nyomd meg a Vetítés alkalmazása gombot.";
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
        return ProjectionGeometry.Placement(display, width, height, ox, oy);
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
            StopVideoButton.IsEnabled = true;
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
            StopVideoButton.IsEnabled = false;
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

    private void FindRunningGames_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var windows = RunningGameWindows.Discover();
            RunningGamesCombo.ItemsSource = windows;
            RunningGamesCombo.SelectedIndex = windows.Count > 0 ? 0 : -1;
            GameStatus.Text = $"{windows.Count} látható, saját ablakkal rendelkező alkalmazás található. Válassz egyet a listából.";
        }
        catch (Exception ex) { GameStatus.Text = "Ablakok keresése: " + ex.Message; }
    }

    private void AttachRunningGame_Click(object sender, RoutedEventArgs e)
    {
        if (RunningGamesCombo.SelectedItem is not RunningGameWindow target)
        { GameStatus.Text = "Előbb nyomd meg a Futó programok keresése gombot, majd válassz egy programot."; return; }
        try
        {
            if (_externalGame.IsRunning)
                throw new InvalidOperationException("Már fut vagy csatlakoztatva van egy játék. Előbb zárd be vagy válaszd le.");
            CloseWebProjection();
            _embeddedBuiltInGame = false;
            _gameInputTracker.Reset();
            _externalGame.Attach(target);
            Browser.Visibility = Visibility.Collapsed;
            WebProjectionPreviewPanel.Visibility = Visibility.Collapsed;
            ExternalPreviewPanel.Visibility = Visibility.Visible;
            _previewErrorReported = false;
            GameStatus.Text = $"Csatlakozva: {target.ProcessName} (PID {target.ProcessId}). A játék eredeti ablakát nem helyezzük át; a LiDAR és az előnézet kattintásai oda mennek.";
        }
        catch (Exception ex) { GameStatus.Text = "Csatlakozás sikertelen: " + ex.Message; }
    }

    private void DetachRunningGame_Click(object sender, RoutedEventArgs e)
    {
        if (!_externalGame.IsAttached)
        { GameStatus.Text = "Nincs csatlakoztatott külső játék."; return; }
        _externalGame.Detach();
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
        if (!_externalGame.IsRunning)
        {
            InputTestStatus.Text = "Előbb csatlakozz egy futó programhoz.";
            return;
        }
        try
        {
            bool pipe = SelectedInputMode == ExternalMouseMode.NamedPipe;
            bool sent = pipe && await TrySendUnityHitAsync(.5, .5);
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
        System.IO.Directory.CreateDirectory(MiniGameResultLog.RootDirectory);
        TeamCombo.ItemsSource = System.IO.Directory.EnumerateDirectories(MiniGameResultLog.RootDirectory)
            .Select(System.IO.Path.GetFileName).OrderBy(x => x).ToList();
        TeamCombo.Text = MiniGameResultLog.TeamName;
        ActiveTeamText.Text = "Aktív: " + MiniGameResultLog.TeamName;
    }
    private void SelectMiniGameTeam_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (_projectionRecorder.IsRecording)
                throw new InvalidOperationException("Videófelvétel közben nem lehet csapatot váltani.");
            MiniGameResultLog.SetTeam(TeamCombo.Text);
            _settings.ActiveTeam = MiniGameResultLog.TeamName;
            _settings.Save();
            RefreshTeamList();
            GameStatus.Text = "Aktív csapat: " + MiniGameResultLog.TeamName;
        }
        catch (Exception ex) { GameStatus.Text = "Csapat kiválasztása: " + ex.Message; }
    }
    private void EditTeamRoster_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (!string.Equals(TeamCombo.Text.Trim(), MiniGameResultLog.TeamName, StringComparison.Ordinal))
                SelectMiniGameTeam_Click(sender, e);
            new TeamRosterWindow { Owner = this }.ShowDialog();
        }
        catch (Exception ex) { GameStatus.Text = "Csapattagok: " + ex.Message; }
    }
    private static string GameVirtualUrl(Uri fileUri)
    {
        var gameId = System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(fileUri.LocalPath));
        return "https://easywall-games.local/" + Uri.EscapeDataString(gameId ?? string.Empty) + "/index.html";
    }
    private string? ActiveGameId()
    {
        if (MiniGamesCombo.SelectedItem is not MiniGameEntry game) return null;
        return System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(game.EntryPath));
    }
    private void ProcessGameMessage(string json)
    {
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
    private string CurrentGameLabel() =>
        MiniGamesCombo.SelectedItem is MiniGameEntry game ? game.Name : "EasyWall játék";

    private void StartMiniGame_Click(object sender, RoutedEventArgs e)
    {
        if (MiniGamesCombo.SelectedItem is not MiniGameEntry game) { GameStatus.Text = "Válassz minijátékot."; return; }
        if (!System.IO.File.Exists(game.EntryPath)) { GameStatus.Text = "A játékfájl hiányzik."; return; }
        UrlCombo.Text = new Uri(game.EntryPath).AbsoluteUri;
        LoadUrl_Click(sender, e);
    }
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
            GameStatus.Text = "Minijáték leállítva.";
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

    private async void LoadUrl_Click(object sender, RoutedEventArgs e)
    {
        var url = UrlCombo.Text.Trim();
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || (uri.Scheme != "https" && uri.Scheme != "http"
                && !(uri.IsFile && MiniGameCatalog.Discover().Any(game => string.Equals(
                    System.IO.Path.GetFullPath(uri.LocalPath), System.IO.Path.GetFullPath(game.EntryPath),
                    StringComparison.OrdinalIgnoreCase)))))
        { GameStatus.Text = "HTTP/HTTPS URL vagy beépített minijáték szükséges."; return; }
        try
        {
            if (_externalGame.IsRunning)
                throw new InvalidOperationException("Előbb zárd be a külső játékot.");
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
                _webProjection.Closed += (_, _) =>
                {
                    _webProjection = null;
                    WebProjectionPreviewPanel.Visibility = Visibility.Collapsed;
                    WebProjectionPreviewImage.Source = null;
                    Browser.Visibility = Visibility.Visible;
                    MirrorCheck.IsChecked = false;
                };
                _webProjection.MiniGameResultReceived += ProcessGameMessage;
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
                Browser.CoreWebView2.WebMessageReceived -= BrowserMiniGameMessageReceived;
                Browser.CoreWebView2.WebMessageReceived += BrowserMiniGameMessageReceived;
                if (uri.IsFile && ActiveGameId() is string embeddedId)
                {
                    var configuration = TeamGameProfiles.BuildConfigJson(embeddedId);
                    void OnLoaded(object? source, Microsoft.Web.WebView2.Core.CoreWebView2NavigationCompletedEventArgs args)
                    {
                        Browser.CoreWebView2.NavigationCompleted -= OnLoaded;
                        if (args.IsSuccess) Browser.CoreWebView2.PostWebMessageAsJson(configuration);
                    }
                    Browser.CoreWebView2.NavigationCompleted += OnLoaded;
                }
                if (uri.IsFile)
                {
                    Browser.CoreWebView2.SetVirtualHostNameToFolderMapping(
                        "easywall-games.local", System.IO.Path.GetDirectoryName(System.IO.Path.GetDirectoryName(uri.LocalPath))!,
                        Microsoft.Web.WebView2.Core.CoreWebView2HostResourceAccessKind.Allow);
                }
                Browser.CoreWebView2.Navigate(uri.IsFile ? GameVirtualUrl(uri) : uri.AbsoluteUri);
            }
            _settings.Url = url;
            _settings.UrlHistory.RemoveAll(x => x == url);
            _settings.UrlHistory.Insert(0, url);
            if (_settings.UrlHistory.Count > 30) _settings.UrlHistory.RemoveRange(30, _settings.UrlHistory.Count - 30);
            _settings.Save();
            GameStatus.Text = "Webes játék betöltése...";
        }
        catch (Exception ex) { GameStatus.Text = ex.Message; }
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
        if (!_externalGame.IsRunning || !TryPreviewPoint(ExternalPreviewPanel,
            ExternalPreviewImage.Source as System.Windows.Media.Imaging.BitmapSource,
            e.GetPosition(ExternalPreviewPanel), out var x, out var y)) return;
        // A Unity preview click is a discrete hit, exactly like a calibrated LiDAR impact.
        // Do not also synthesize a Windows mouse click, or the balloon could be hit twice.
        if (SelectedInputMode == ExternalMouseMode.NamedPipe)
        {
            bool sent = await TrySendUnityHitAsync(x, y);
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
    private void MirrorChanged(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        if (MirrorCheck.IsChecked == false && _webProjection is not null)
        {
            CloseWebProjection();
            Browser.Visibility = Visibility.Visible;
            WebProjectionPreviewPanel.Visibility = Visibility.Collapsed;
            GameStatus.Text = "Vetített webes játék bezárva. A játék újratölthető az előnézetben.";
        }
        else if (MirrorCheck.IsChecked == true)
            GameStatus.Text = "A következő Web URL betöltésekor egyetlen játék indul a célkijelzőn, az előnézetben annak képe látszik.";
    }
    private void CloseWebProjection()
    {
        if (_webProjection is null) return;
        var window = _webProjection;
        _webProjection = null;
        window.Close();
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
        if (window is null) return;
        await _webInputGate.WaitAsync();
        try { if (_webProjection == window) await window.PointerAsync(x, y, action); }
        catch (Exception ex) { GameStatus.Text = "Webes egér: " + ex.Message; }
        finally { _webInputGate.Release(); }
    }
    private async void WebProjectionPreview_MouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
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
    private async Task SendWebTouchAsync(double x, double y)
    {
        try { if (_webProjection is not null) await _webProjection.ClickAsync(x, y); }
        catch (Exception ex) { LidarStatus.Text = $"LiDAR webes kattintás: {ex.Message}"; }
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
    private void OpenNewLidarController_Click(object sender, RoutedEventArgs e)
    {
        if (_newLidarControllerWindow is { IsLoaded: true } existing)
        {
            if (existing.WindowState == WindowState.Minimized) existing.WindowState = WindowState.Normal;
            existing.Activate();
            return;
        }
        var window = new Lidar.LidarWindow(_sharedLidar) { Owner = this };
        window.SetHostOwned(_lidar is not null || _lidarTransition);
        _newLidarControllerWindow = window;
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_newLidarControllerWindow, window)) _newLidarControllerWindow = null;
        };
        window.Show();
    }

    private void OpenLidarController_Click(object sender, RoutedEventArgs e)
        => OpenNewLidarController_Click(sender, e);

    private async void FindLidar_Click(object sender, RoutedEventArgs e)
    {
        if (_lidarTransition || _closingHost || _newLidarControllerWindow?.IsBusy == true) return;
        _lidarTransition = true;
        _newLidarControllerWindow?.SetHostOwned(true);
        try
        {
            LidarStatus.Text = "LiDAR keresése...";
            var result = await _sharedLidar.Command(LidarCommand.ListPorts);
            if (!result.Success) throw new InvalidOperationException(result.Message);
            var devices = result.Ports ?? Array.Empty<LidarInfo>();
            LidarCombo.ItemsSource = devices;
            LidarCombo.SelectedItem = devices.FirstOrDefault(d => d.SerialNumber == _sharedLidar.Info?.SerialNumber) ?? devices.FirstOrDefault();
            LidarStatus.Text = devices.Count == 0 ? "Nem található LiDAR." : $"{devices.Count} eszköz található.";
        }
        catch (Exception ex) { LidarStatus.Text = ex.Message; }
        finally { _lidarTransition = false; _newLidarControllerWindow?.SetHostOwned(_lidar is not null); }
    }

    private async void LidarOn_Click(object sender, RoutedEventArgs e)
    {
        if (_lidarTransition || _closingHost || _newLidarControllerWindow?.IsBusy == true) return;
        _lidarTransition = true;
        _newLidarControllerWindow?.SetHostOwned(true);
        try
        {
            if (_lidar is null)
            {
                var d = LidarCombo.SelectedItem as LidarInfo ?? (_sharedLidar.State.IsConnected ? _sharedLidar.Info as LidarInfo : null)
                    ?? throw new InvalidOperationException("Válassz LiDAR-t vagy csatlakozz a közös kezelőben.");
                if (_sharedLidar.State.IsConnected && !string.Equals(d.SerialNumber, _sharedLidar.Info?.SerialNumber, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Másik LiDAR csatlakozik a közös kezelőben. Előbb bontsd a kapcsolatot.");
                if (_sharedLidar.State.IsConnected && _sharedLidar.Info is LidarInfo connected) d = connected;
                if (_activeProfile is not null && (_activeProfile.LidarSerial != d.SerialNumber || _activeProfile.DisplayId != _settings.TargetDisplayId))
                { _activeProfile = null; _activeCalibration = null; }
                _lidar = new GameHostLidarSource(_sharedLidar, d);
                _lidar.DeviationDetected += OnDeviation;
                await _lidar.ConnectAsync();
                if (_activeProfile is { } saved) RestoreCalibration(saved);
                else _lidar.ClearLearnedDistances();
            }
            else if (_lidar.State is LidarConnectionState.Disconnected or LidarConnectionState.Faulted) await _lidar.ConnectAsync();
            _lidar.MinimumDistanceMm = (float)LidarMinimumDistance.Value;
            _lidar.DeviationThresholdMm = (float)LidarThresholdSlider.Value;
            _lidar.SetBoxLimits((float)LidarLeftLimit.Value, (float)LidarRightLimit.Value,
                (float)LidarTopLimit.Value, (float)LidarBottomLimit.Value);
            _lidar.SetOrientation(LidarRotationCombo.SelectedIndex * 90, LidarMirrorX.IsChecked == true, LidarMirrorY.IsChecked == true);
            if (_activeCalibration is null) _sonarDisplayRange = 6000;
            if (_lidar.Health?.Status == LidarHealthStatus.Error) throw new InvalidOperationException("LiDAR health hiba.");
            if (!_lidar.IsMotorRunning) await _lidar.StartMotorAsync();
            var mode = ScanModeCombo.SelectedIndex == 1 ? LidarScanMode.Force : LidarScanMode.Normal;
            if (_lidar.State == LidarConnectionState.Scanning && _sharedLidar.State.ScanMode != mode) await _lidar.StopScanAsync();
            if (_lidar.State != LidarConnectionState.Scanning) await _lidar.StartScanAsync(mode);
            RefreshSavedCalibrations();
            _newLidarControllerWindow?.RefreshHostFilters();
            // The serial commands have completed; a valid profile can now activate the game input.
            _lidarTransition = false;
            EnableLidarClicksIfCalibrated();
            LidarStatus.Text = $"Scan BE | {_lidar.SerialNumber} | Health: {_lidar.Health?.Status}"
                + (LidarGameClicksCheck.IsChecked == true ? " | Játék-kattintás BE" : " | Játék-kattintáshoz tölts be kalibrációt");
        }
        catch (Exception ex)
        {
            await ReleaseHostLidarAsync();
            LidarStatus.Text = ex.Message;
        }
        finally { _lidarTransition = false; _newLidarControllerWindow?.SetHostOwned(_lidar is not null); EnableLidarClicksIfCalibrated(); }
    }
    private void InvalidatePendingHits()
    {
        _touchEnabled = false;
        _recordForeground = false;
        Interlocked.Increment(ref _inputGeneration);
        lock (_lidarDiagnosticsGate) { _pendingHits.Clear(); _recentLidarHits.Clear(); _lastLidarDeviation = null; }
        _lastBallImpactPosition = null;
        _gameInputTracker.Reset();
        _externalGame.ReleasePointer();
        LidarGameClicksCheck.IsChecked = false;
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
    private async void LidarOff_Click(object sender, RoutedEventArgs e)
    {
        if (_lidarTransition || _closingHost || _lidar is null) return;
        _lidarTransition = true;
        try
        {
            InvalidatePendingHits();
            _calibration.Cancel();
            _orientationStage = false;
            _touch.Reset();
            CloseProjectionCalibration();
            CalibrationOverlay.Visibility = Visibility.Collapsed;
            await ReleaseHostLidarAsync();
            LidarStatus.Text = "LiDAR leállítva, COM-port felszabadítva.";
        }
        catch (Exception ex) { LidarStatus.Text = ex.Message; }
        finally { _lidarTransition = false; _newLidarControllerWindow?.SetHostOwned(false); }
    }
    private ProjectionCalibration? _activeCalibration;
    private double _lastLidarWebX = .5, _lastLidarWebY = .5;
    private readonly ExternalGameHost _externalGame = new();
    private readonly ProjectionRecorder _projectionRecorder = new();
    private string? _recordedVideoPath;
    private void RefreshCalibrations_Click(object sender, RoutedEventArgs e) => RefreshSavedCalibrations();

    private void RefreshSavedCalibrations()
    {
        SavedCalibrationCombo.Items.Clear();
        if (_lidar is null || string.IsNullOrWhiteSpace(_settings.TargetDisplayId)) return;
        foreach (var saved in CalibrationSession.ListSaved(_lidar.SerialNumber, _settings.TargetDisplayId))
        {
            SavedCalibrationCombo.Items.Add(new System.Windows.Controls.ComboBoxItem
            {
                Content = $"{saved.Profile.SavedAt.LocalDateTime:yyyy.MM.dd HH:mm:ss} | {saved.Profile.Points.Length} pont | háttér: {saved.Profile.LearnedDistances?.Count(d => d.HasValue) ?? 0}/360",
                Tag = saved.Profile
            });
        }
        if (SavedCalibrationCombo.Items.Count > 0) SavedCalibrationCombo.SelectedIndex = 0;
    }

    private void EnableLidarClicksIfCalibrated()
    {
        if (!_lidarTransition && _lidar?.State == LidarConnectionState.Scanning && _lidar.HasActiveBackground
            && _activeCalibration is not null && _activeProfile is not null
            && !_calibration.Active && CalibrationOverlay.Visibility != Visibility.Visible)
        {
            _touch.Reset();
            _recordForeground = true;
            _touchEnabled = true;
            LidarGameClicksCheck.IsChecked = true;
        }
    }
    // Keep saved LiDAR polar measurements intact; only rescale their screen coordinates.
    // Reuse is safe for the same physical projection with an unchanged aspect ratio.
    private ProjectionCalibration? CreateCalibrationForCurrentProjection(CalibrationProfile profile)
    {
        if (profile.Points is not { Length: 5 } || profile.DisplayId != _settings.TargetDisplayId
            || profile.Points.Any(p => !float.IsFinite(p.Angle) || !float.IsFinite(p.Distance) || p.Distance <= 0
                || !double.IsFinite(p.ScreenX) || !double.IsFinite(p.ScreenY))) return null;
        if ((profile.ProjectionOffsetX.HasValue && profile.ProjectionOffsetX != _settings.ProjectionOffsetX)
            || (profile.ProjectionOffsetY.HasValue && profile.ProjectionOffsetY != _settings.ProjectionOffsetY)) return null;
        if (profile.ProjectionWidth <= 0 || profile.ProjectionHeight <= 0)
            return ProjectionCalibration.TryCreate(profile.Points); // Legacy profile.
        if (!int.TryParse(ProjectionW.Text, out var width) || !int.TryParse(ProjectionH.Text, out var height)
            || width <= 0 || height <= 0) return null;
        var sourceAspect = (double)profile.ProjectionWidth / profile.ProjectionHeight;
        var targetAspect = (double)width / height;
        if (Math.Abs(sourceAspect / targetAspect - 1) > 0.005) return null;
        var scaleX = (double)width / profile.ProjectionWidth;
        var scaleY = (double)height / profile.ProjectionHeight;
        return ProjectionCalibration.TryCreate(profile.Points.Select(p => p with
        {
            ScreenX = p.ScreenX * scaleX,
            ScreenY = p.ScreenY * scaleY
        }).ToArray());
    }
    private void RefreshActiveCalibrationGeometry()
    {
        if (_activeProfile is null) return;
        InvalidatePendingHits();
        ClearLidarHitTest_Click(this, new RoutedEventArgs());
        _lidarHitTestWindow?.Close();
        _activeCalibration = CreateCalibrationForCurrentProjection(_activeProfile);
        if (_activeCalibration is null)
        {
            LidarGameClicksCheck.IsChecked = false;
            _touchEnabled = false;
            _touch.Reset();
            _externalGame.ReleasePointer();
            LidarStatus.Text = "A mentett kalibráció képaránya eltér vagy nem számítható. Új kalibráció szükséges.";
        }
        else EnableLidarClicksIfCalibrated();
    }
    private void ApplySavedCalibrationOptions(CalibrationProfile profile)
    {
        LidarLeftLimit.Value = Math.Clamp(profile.LeftLimit, -10000f, 10000f);
        LidarRightLimit.Value = Math.Clamp(profile.RightLimit, -10000f, 10000f);
        LidarTopLimit.Value = Math.Clamp(profile.TopLimit, -10000f, 10000f);
        LidarBottomLimit.Value = Math.Clamp(profile.BottomLimit, -10000f, 10000f);
        LidarRotationCombo.SelectedIndex = Math.Clamp(profile.RotationDegrees / 90, 0, 3);
        LidarMirrorX.IsChecked = profile.MirrorX;
        LidarMirrorY.IsChecked = profile.MirrorY;
        LidarMinimumDistance.Value = Math.Clamp(profile.MinimumDistanceMm, 0f, 1000f);
        LidarThresholdSlider.Value = Math.Clamp(profile.DeviationThresholdMm, 0f, 1000f);
        _lidar?.SetOrientation(profile.RotationDegrees, profile.MirrorX, profile.MirrorY);
        UseDisplayScalingCheck.IsChecked = profile.UseDisplayScaling;
        LidarNumericSlider_ValueChanged(this, new RoutedPropertyChangedEventArgs<double>(0, 0));
    }
    private void RestoreCalibration(CalibrationProfile profile)
    {
        if (_lidar is null || !string.Equals(profile.LidarSerial, _lidar.SerialNumber, StringComparison.OrdinalIgnoreCase)
            || profile.DisplayId != _settings.TargetDisplayId)
            throw new InvalidOperationException("A kalibráció másik LiDAR-hoz vagy kijelzőhöz tartozik.");
        InvalidatePendingHits();
        _activeCalibration = null; _activeProfile = null;
        _calibration.Cancel(); _orientationStage = false;
        CloseProjectionCalibration(); CalibrationOverlay.Visibility = Visibility.Collapsed;
        ClearLidarHitTest_Click(this, new RoutedEventArgs());
        _lidarHitTestWindow?.Close();
        if (profile.ProjectionOffsetX is int ox && profile.ProjectionOffsetY is int oy)
        {
            if (DisplayCombo.SelectedItem is not DisplayProfile display || !display.Online)
                throw new InvalidOperationException("A mentett vetítési helyhez online kijelző szükséges.");
            ProjectionGeometry.Placement(display, _settings.ProjectionWidth, _settings.ProjectionHeight, ox, oy);
            _settings.ProjectionOffsetX = ox; _settings.ProjectionOffsetY = oy;
            ProjectionOffsetX.Text = ox.ToString(); ProjectionOffsetY.Text = oy.ToString();
            if (_webProjection is not null || _externalGame.IsRunning) ApplyProjectionToRunningGame();
        }
        if (!string.IsNullOrWhiteSpace(profile.LidarConfigJson))
        {
            var mode = _lidar.RestoreConfig(profile.LidarConfigJson);
            ScanModeCombo.SelectedIndex = mode == LidarScanMode.Force ? 1 : 0;
        }
        else if (profile.LearnedDistances is { Length: 360 }) _lidar.LoadLearnedDistances(profile.LearnedDistances);
        else _lidar.ClearLearnedDistances();
        ApplySavedCalibrationOptions(profile);
        _activeCalibration = _lidar.HasActiveBackground ? CreateCalibrationForCurrentProjection(profile) : null;
        _activeProfile = profile;
        _sonarDisplayRange = Math.Max(1000d, _lidar.GetLearnedDistances().Where(x => x is > 0).Select(x => (double)x!.Value).DefaultIfEmpty(6000d).Max() * 1.08);
        _newLidarControllerWindow?.RefreshHostFilters();
        _touch.Reset();
        EnableLidarClicksIfCalibrated();
        DrawLidarHitPreview();
    }

    private async void LoadCalibration_Click(object sender, RoutedEventArgs e)
    {
        if (_lidarTransition || _closingHost) return;
        try
        {
            if (_lidarTransition || _lidar is null || string.IsNullOrWhiteSpace(_lidar.SerialNumber))
                throw new InvalidOperationException("Előbb csatlakozz a LiDAR-hoz.");
            if (SavedCalibrationCombo.Items.Count == 0) RefreshSavedCalibrations();
            var profile = (SavedCalibrationCombo.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Tag as CalibrationProfile
                ?? throw new InvalidOperationException("Válassz ki egy mentett kalibrációt a legördülő listából.");
            _lidarTransition = true;
            RestoreCalibration(profile);
            var mode = ScanModeCombo.SelectedIndex == 1 ? LidarScanMode.Force : LidarScanMode.Normal;
            if (_lidar.State == LidarConnectionState.Scanning && _sharedLidar.State.ScanMode != mode)
            {
                await _lidar.StopScanAsync();
                await _lidar.StartScanAsync(mode);
            }
            LidarStatus.Text = _activeCalibration is null
                ? "Kalibráció betöltve, de a pontokból nem számítható leképezés; játék-érintés nem engedélyezett."
                : $"Kalibráció betöltve: {_activeCalibration.Mode}, tükrözés: {(_activeCalibration.Mirrored ? "igen" : "nem")}. A LiDAR játék-kattintás automatikusan bekapcsolva.";
        }
        catch (Exception ex) { InvalidatePendingHits(); _activeCalibration = null; LidarStatus.Text = ex.Message; }
        finally { _lidarTransition = false; EnableLidarClicksIfCalibrated(); }
    }
    private void OnDeviation(object? sender, LidarForegroundEventArgs e)
    {
        // Scan callbacks run on a worker thread: never read WPF controls here.
        lock (_lidarDiagnosticsGate)
        {
            _lastLidarDeviation = e;
            _lastLidarDeviationAt = DateTimeOffset.UtcNow;
            _lidarDeviationCount++;
            _recentLidarHits.Enqueue((DateTimeOffset.UtcNow, e.AngleDegrees, e.DistanceMillimeters));
            while (_recentLidarHits.Count > 80) _recentLidarHits.Dequeue();
        }
        if (_calibration.Active)
        {
            _calibration.Observe(e.AngleDegrees, e.DistanceMillimeters);
            return;
        }
        if (!_recordForeground && !_touchEnabled) return;
        lock (_lidarDiagnosticsGate)
        {
            if (_pendingHits.Count >= 256) _pendingHits.Dequeue();
            _pendingHits.Enqueue((e, _touchEnabled));
            if (_hitDrainScheduled) return;
            _hitDrainScheduled = true;
        }
        Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(DrainForegroundHits));
    }

    private void DrainForegroundHits()
    {
        // Egyszerre legfeljebb 64 mérés, hogy a WPF többi üzenete is sorra kerüljön.
        for (int i = 0; i < 64; i++)
        {
            (LidarForegroundEventArgs Hit, bool Forward) item;
            lock (_lidarDiagnosticsGate)
            {
                if (_pendingHits.Count == 0) { _hitDrainScheduled = false; return; }
                item = _pendingHits.Dequeue();
            }
            if (_closingHost || DateTimeOffset.UtcNow - item.Hit.Point.Timestamp > TimeSpan.FromMilliseconds(250)) continue;
            RecordActualLidarHit(item.Hit);
            if (item.Forward) ForwardBallImpact(item.Hit);
        }
        Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(DrainForegroundHits));
    }
    private void LidarHitPreview_SizeChanged(object sender, SizeChangedEventArgs e)
        => DrawLidarHitPreview();

    private void DrawLidarHitPreview()
    {
        if (LidarHitPreviewCanvas is null) return;
        var canvas = LidarHitPreviewCanvas;
        canvas.Children.Clear();
        var availableWidth = canvas.ActualWidth;
        var availableHeight = canvas.ActualHeight;
        var projectionWidth = _settings.ProjectionWidth;
        var projectionHeight = _settings.ProjectionHeight;
        if (availableWidth <= 0 || availableHeight <= 0 || projectionWidth <= 0 || projectionHeight <= 0) return;
        var scale = Math.Min(availableWidth / projectionWidth, availableHeight / projectionHeight);
        var width = projectionWidth * scale;
        var height = projectionHeight * scale;
        var offsetX = (availableWidth - width) / 2;
        var offsetY = (availableHeight - height) / 2;
        var boundary = new System.Windows.Shapes.Rectangle
        {
            Width = width, Height = height, Stroke = Brushes.LightGray,
            StrokeThickness = 1, Fill = Brushes.Black, IsHitTestVisible = false
        };
        Canvas.SetLeft(boundary, offsetX); Canvas.SetTop(boundary, offsetY);
        canvas.Children.Add(boundary);
        var hint = new TextBlock
        {
            Text = $"Vászon: {projectionWidth} × {projectionHeight} px | {_projectedTestHits.Count} koordinátázott találat",
            Foreground = Brushes.White, Background = Brushes.Black, FontSize = 11,
            IsHitTestVisible = false
        };
        Canvas.SetLeft(hint, offsetX + 5);
        Canvas.SetTop(hint, offsetY + 5);
        canvas.Children.Add(hint);
        foreach (var hit in _projectedTestHits)
        {
            var px = offsetX + hit.X * scale;
            var py = offsetY + hit.Y * scale;
            var outside = hit.X < 0 || hit.Y < 0 || hit.X >= projectionWidth || hit.Y >= projectionHeight;
            if (outside) continue;
            var marker = new System.Windows.Shapes.Ellipse
            {
                Width = 8, Height = 8, Fill = outside ? Brushes.Orange : Brushes.Red,
                Stroke = Brushes.Yellow, StrokeThickness = 1, IsHitTestVisible = false
            };
            Canvas.SetLeft(marker, px - 4); Canvas.SetTop(marker, py - 4);
            canvas.Children.Add(marker);
            var label = new TextBlock
            {
                Text = $"#{hit.Number} ({hit.X:0},{hit.Y:0})" + (outside ? " KÍVÜL" : ""),
                Foreground = Brushes.Yellow, Background = Brushes.Black,
                FontSize = 10, IsHitTestVisible = false
            };
            Canvas.SetLeft(label, Math.Min(px + 5, offsetX + Math.Max(0, width - 95)));
            Canvas.SetTop(label, Math.Min(py + 4, offsetY + Math.Max(0, height - 14)));
            canvas.Children.Add(label);
        }
    }
    private void OpenLidarHitTest_Click(object sender, RoutedEventArgs e)
    {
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
    private void ClearLidarHitTest_Click(object sender, RoutedEventArgs e)
    {
        _lidarTestHitNumber = 0;
        _actualHitLines.Clear();
        _projectedTestHits.Clear();
        LidarActualHitHistory.ItemsSource = Array.Empty<string>();
        _lidarHitTestWindow?.ClearHits();
        DrawLidarHitPreview();
    }
    private void RecordActualLidarHit(LidarForegroundEventArgs e)
    {
        // Record only real foreground deviations with an active, valid calibration.
        if (LidarActualHitHistory is null || _activeProfile is null || _activeProfile.DisplayId != _settings.TargetDisplayId || _activeCalibration is null
            || _lidarTransition || _lidar?.State != LidarConnectionState.Scanning || !_lidar.HasActiveBackground || _lidar.IsLearning
            || _calibration.Active || _orientationStage) return;
        var (x, y) = e.Point.GetConvertedXY();
        // Limits are signed millimetres in the oriented LiDAR coordinate system.
        var left = Math.Min(LidarLeftLimit.Value, LidarRightLimit.Value);
        var right = Math.Max(LidarLeftLimit.Value, LidarRightLimit.Value);
        var bottom = Math.Min(LidarBottomLimit.Value, LidarTopLimit.Value);
        var top = Math.Max(LidarBottomLimit.Value, LidarTopLimit.Value);
        if (x < left || x > right || y < bottom || y > top) return;
        var projection = _activeCalibration.Transform(e.AngleDegrees, e.DistanceMillimeters);
        if (projection is null || !double.IsFinite(projection.Value.X) || !double.IsFinite(projection.Value.Y)
            || projection.Value.X < 0 || projection.Value.Y < 0
            || projection.Value.X >= _settings.ProjectionWidth || projection.Value.Y >= _settings.ProjectionHeight) return;
        var number = ++_lidarTestHitNumber;
        var time = DateTime.Now;
        var line = $"#{number} {time:HH:mm:ss.fff} | {e.AngleDegrees:0.0}° | {e.DistanceMillimeters:0} mm | X={x:0} Y={y:0} mm"
            + (projection is { } p ? $" | px={p.X:0},{p.Y:0}" : " | nincs képernyő-kalibráció");
        _actualHitLines.Add(line);
        if (_actualHitLines.Count > HitHistoryCapacity) _actualHitLines.RemoveAt(0);

        if (projection is { } point)
        {
            _projectedTestHits.Add((number, point.X, point.Y));
            if (_projectedTestHits.Count > HitHistoryCapacity) _projectedTestHits.RemoveAt(0);
            _testHitsDirty = true;
            _lidarHitTestWindow?.AddHit(number, point.X, point.Y);
        }
    }
    private async void ForwardBallImpact(LidarForegroundEventArgs e)
    {
        if (_lidarTransition || !_touchEnabled || _calibration.Active || CalibrationOverlay.Visibility == Visibility.Visible
            || LidarGameClicksCheck.IsChecked != true || _lidar?.State != LidarConnectionState.Scanning
            || _activeCalibration is null || _activeProfile is null || _activeProfile.DisplayId != _settings.TargetDisplayId) return;
        var point = _activeCalibration.Transform(e.AngleDegrees, e.DistanceMillimeters);
        if (point is not { } p)
        {
            LidarStatus.Text = "Labdatalálat: nem számítható kalibrált koordináta.";
            return;
        }
        var width = _settings.ProjectionWidth;
        var height = _settings.ProjectionHeight;
        if (width <= 0 || height <= 0 || p.X < 0 || p.X >= width || p.Y < 0 || p.Y >= height)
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
        else if (_externalGame.IsRunning)
        {
            var nx = p.X / width;
            var ny = p.Y / height;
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
        await _webInputGate.WaitAsync();
        try
        {
            var window = _webProjection;
            if (window is null) return;
            await window.PointerAsync(x, y, "down");
            await window.PointerAsync(x, y, "up");
        }
        catch (Exception ex) { LidarStatus.Text = "Labdatalálat továbbítása: " + ex.Message; }
        finally { _webInputGate.Release(); }
    }
    private void CalibrationSamplesSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (CalibrationSamplesLabel is not null) CalibrationSamplesLabel.Text = $"{e.NewValue:0}";
        if (_calibration is not null) _calibration.RequiredSamples = (int)Math.Round(e.NewValue);
    }
    private void CalibrationZoomSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (CalibrationZoomLabel is not null) CalibrationZoomLabel.Text = $"{e.NewValue:0.0}×";
        if (CalibrationCanvas is not null) DrawCalibration();
    }
    private void ConfirmCalibrationPoint_Click(object sender, RoutedEventArgs e)
    {
        if (_calibration.ConfirmPoint())
        {
            ConfirmCalibrationPointButton.IsEnabled = false;
            CalibrationStatus.Text = "Pont rögzítve. A következő méréshez nyomd meg a Pont mérésének indítása gombot.";
        }
        else CalibrationStatus.Text = $"A pont még nem fogadható el: legalább {_calibration.RequiredSamples} egymáshoz közeli minta és az ujj elengedése szükséges.";
    }
    private static readonly System.Globalization.CultureInfo LidarNumberCulture = System.Globalization.CultureInfo.CurrentCulture;
    private bool _syncingLidarNumbers;
    private System.Windows.Controls.Slider? LidarSliderForText(object sender)
    {
        if (ReferenceEquals(sender, LidarMinimumDistanceText)) return LidarMinimumDistance;
        if (ReferenceEquals(sender, LidarThresholdSliderText)) return LidarThresholdSlider;
        if (ReferenceEquals(sender, LidarLeftLimitText)) return LidarLeftLimit;
        if (ReferenceEquals(sender, LidarRightLimitText)) return LidarRightLimit;
        if (ReferenceEquals(sender, LidarTopLimitText)) return LidarTopLimit;
        if (ReferenceEquals(sender, LidarBottomLimitText)) return LidarBottomLimit;
        return null;
    }
    private void LidarNumericText_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Enter) return;
        LidarNumericText_Commit(sender, e);
        System.Windows.Input.Keyboard.ClearFocus();
        e.Handled = true;
    }
    private void LidarNumericText_Commit(object sender, RoutedEventArgs e)
    {
        if (_syncingLidarNumbers || sender is not System.Windows.Controls.TextBox box) return;
        var slider = LidarSliderForText(sender);
        if (slider is null) return;
        if (double.TryParse(box.Text, System.Globalization.NumberStyles.Float, LidarNumberCulture, out var value)
            && double.IsFinite(value) && value >= slider.Minimum && value <= slider.Maximum)
            slider.Value = Math.Round(value);
        box.Text = slider.Value.ToString("0", LidarNumberCulture);
    }
    private void LidarNumericSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_syncingLidarNumbers || LidarMinimumDistanceText is null || LidarThresholdSliderText is null
            || LidarLeftLimitText is null || LidarRightLimitText is null
            || LidarTopLimitText is null || LidarBottomLimitText is null) return;
        _syncingLidarNumbers = true;
        try
        {
            LidarMinimumDistanceText.Text = LidarMinimumDistance.Value.ToString("0", LidarNumberCulture);
            LidarThresholdSliderText.Text = LidarThresholdSlider.Value.ToString("0", LidarNumberCulture);
            LidarLeftLimitText.Text = LidarLeftLimit.Value.ToString("0", LidarNumberCulture);
            LidarRightLimitText.Text = LidarRightLimit.Value.ToString("0", LidarNumberCulture);
            LidarTopLimitText.Text = LidarTopLimit.Value.ToString("0", LidarNumberCulture);
            LidarBottomLimitText.Text = LidarBottomLimit.Value.ToString("0", LidarNumberCulture);
        }
        finally { _syncingLidarNumbers = false; }
        if (_lidar is null) return;
        _lidar.MinimumDistanceMm = (float)LidarMinimumDistance.Value;
        _lidar.DeviationThresholdMm = (float)LidarThresholdSlider.Value;
        _lidar.SetBoxLimits((float)LidarLeftLimit.Value, (float)LidarRightLimit.Value,
            (float)LidarTopLimit.Value, (float)LidarBottomLimit.Value);
    }
    private void ArmCalibrationPoint_Click(object sender, RoutedEventArgs e)
    {
        if (_calibration.ArmNextPoint())
            CalibrationStatus.Text = "Mérés élesítve. Most érintsd meg a vetített piros pontot, tartsd stabilan, majd engedd el.";
    }
    private void RetryCalibrationPoint_Click(object sender, RoutedEventArgs e)
    {
        if (_calibration.RetryLastPoint())
        {
            AcceptCalibrationButton.IsEnabled = false;
            DrawCalibration();
            CalibrationStatus.Text = "Előző pont törölve. Mérd újra a piros célpontot.";
        }
    }
    private void Calibrate_Click(object sender, RoutedEventArgs e)
    {
        if (_lidarTransition || _lidar?.State != LidarConnectionState.Scanning)
        { LidarStatus.Text = "Előbb indítsd a LiDAR szkennelést."; return; }
        if (DisplayCombo.SelectedItem is not DisplayProfile display || !display.Online)
        { LidarStatus.Text = "Kalibrációhoz válassz online célkijelzőt."; return; }
        if (!int.TryParse(ProjectionW.Text, out var pw) || !int.TryParse(ProjectionH.Text, out var ph)
            || !int.TryParse(ProjectionOffsetX.Text, out var ox) || !int.TryParse(ProjectionOffsetY.Text, out var oy)
            || pw <= 0 || ph <= 0)
        { LidarStatus.Text = "Érvénytelen vetítési méret vagy eltolás."; return; }
        try
        {
            // Validate BEFORE stopping any existing calibration or starting learning.
            ProjectionGeometry.Placement(display, pw, ph, ox, oy);
            _calibration.Cancel();
            _touch.Reset();
            _touchEnabled = false;
            _externalGame.ReleasePointer();
            LidarGameClicksCheck.IsChecked = false;
            CloseProjectionCalibration();
            _settings.TargetDisplayId = display.Id;
            _settings.ProjectionWidth = pw; _settings.ProjectionHeight = ph;
            _settings.ProjectionOffsetX = ox; _settings.ProjectionOffsetY = oy;
            _projectionCalibration = new CalibrationProjectionWindow(display, pw, ph, ox, oy,
                UseDisplayScalingCheck.IsChecked == true);
            _projectionCalibration.Show();
            InvalidatePendingHits();
            ClearLidarHitTest_Click(this, new RoutedEventArgs());
            _lidarHitTestWindow?.Close();
            _activeCalibration = null;
            _activeProfile = null;
            _lidar.MinimumDistanceMm = (float)LidarMinimumDistance.Value;
            _lidar.DeviationThresholdMm = (float)LidarThresholdSlider.Value;
            lock (_lidarDiagnosticsGate) { _lastLidarDeviation = null; _lidarDeviationCount = 0; }
            _lidar.StartLearning();
            _orientationStage = true;
            BeginPointTrainingButton.IsEnabled = false;
            OrientationControls.Visibility = Visibility.Visible;
            _learningUntil = DateTimeOffset.UtcNow.AddSeconds(10);
            CalibrationOverlay.Visibility = Visibility.Visible;
            AcceptCalibrationButton.IsEnabled = false;
            CalibrationValues.Text = "";
            CalibrationStatus.Text = "Háttértanulás – 10. Ne érj a falhoz!";
            _projectionCalibration.Update(null, true, 10);
            DrawCalibration();
        }
        catch (Exception ex)
        {
            try { if (_lidar.IsLearning) _lidar.StopLearning(); } catch { }
            CloseProjectionCalibration();
            _calibration.Cancel();
            CalibrationOverlay.Visibility = Visibility.Collapsed;
            LidarStatus.Text = "Kalibráció indítása sikertelen: " + ex.Message;
        }
    }
    private void Tick()
    {
        if (_testHitsDirty)
        {
            _testHitsDirty = false;
            LidarActualHitHistory.ItemsSource = _actualHitLines.AsEnumerable().Reverse().ToArray();
            DrawLidarHitPreview();
            _lidarHitTestWindow?.RenderPending();
        }
        _recordForeground = !_lidarTransition && _lidar?.State == LidarConnectionState.Scanning && _lidar.HasActiveBackground
            && _activeCalibration is not null && _activeProfile?.DisplayId == _settings.TargetDisplayId
            && !_calibration.Active && !_orientationStage;
        UpdateLidarDiagnostics();
        UpdateLidarHitHistory();
        DrawLidarMiniRadar();
        if (_externalGame.HasExited)
        {
            _externalGame.ReleaseExitedProcess();
            ExternalPreviewImage.Source = null;
            ExternalPreviewPanel.Visibility = Visibility.Collapsed;
            if (_webProjection is null) Browser.Visibility = Visibility.Visible;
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
        var enabledNow = !_lidarTransition && _activeCalibration is not null && _activeProfile?.DisplayId == _settings.TargetDisplayId && !_calibration.Active
            && CalibrationOverlay.Visibility != Visibility.Visible
            && LidarGameClicksCheck.IsChecked == true && _lidar?.State == LidarConnectionState.Scanning && _lidar.HasActiveBackground;
        if (_touchEnabled && !enabledNow)
        {
            Interlocked.Increment(ref _inputGeneration);
            _gameInputTracker.Reset();
            _touch.Reset();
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
                var frame = _externalGame.CaptureVisibleClient();
                if (frame is not null) ExternalPreviewImage.Source = frame;
            }
            catch (Exception ex)
            {
                if (!_previewErrorReported) GameStatus.Text = $"Előnézeti képrögzítés: {ex.Message}";
                _previewErrorReported = true;
            }
        }
        if (CalibrationOverlay.Visibility != Visibility.Visible) return;
        if (_lidar?.IsLearning == true)
        {
            var left = (_learningUntil - DateTimeOffset.UtcNow).TotalSeconds;
            if (left > 0)
            {
                CalibrationStatus.Text = $"Háttértanulás – {Math.Ceiling(left):0}";
                _projectionCalibration?.Update(null, true, (int)Math.Ceiling(left));
            }
            else
            {
                try
                {
                    _lidar.StopLearning();
                    if (_lidar.MeasuredAngleCount < 30)
                        throw new InvalidOperationException($"Kevés valóban mért háttérszög ({_lidar.MeasuredAngleCount}/360). Ellenőrizd a LiDAR-t és indítsd újra.");
                    _sonarDisplayRange = Math.Max(1000d, _lidar.GetLearnedDistances().Where(x => x is > 0).Select(x => (double)x!.Value).DefaultIfEmpty(6000d).Max() * 1.08);
                    lock (_lidarDiagnosticsGate) { _lastLidarDeviation = null; _lidarDeviationCount = 0; }
                    FitLidarBoundsToLearnedContour();
                    BeginPointTrainingButton.IsEnabled = true;
                    CalibrationStatus.Text = "1. szakasz: állítsd be a tájolást és az érzékelési keretet, majd indítsd a ponttanítást.";
                }
                catch (Exception ex)
                {
                    _calibration.Cancel();
                    CloseProjectionCalibration();
                    CalibrationOverlay.Visibility = Visibility.Collapsed;
                    LidarStatus.Text = "Háttértanulás sikertelen: " + ex.Message;
                }
            }
        }
        else if (_orientationStage)
        {
            DrawCalibration();
        }
        else if (_calibration.Active)
        {
            var snap = _calibration.Snapshot();
            CalibrationValues.Text = snap.Description;
            ArmCalibrationPointButton.IsEnabled = !snap.Completed && !_calibration.IsArmed;
            ConfirmCalibrationPointButton.IsEnabled = snap.Ready && _calibration.IsArmed;
            _projectionCalibration?.Update(snap, false);
            if (snap.Completed)
            {
                AcceptCalibrationButton.IsEnabled = true;
                CalibrationStatus.Text = snap.CenterErrorPixels is { } error && error > 50
                    ? $"Figyelem: középponti hiba {error:0.0} px. Ennek ellenére elfogadhatod és elmentheted."
                    : snap.CenterErrorPixels is null
                        ? "Figyelem: a leképezés nem számítható. A mért pontokat ettől még elmentheted."
                        : $"Öt pont kész. Középponti hiba: {snap.CenterErrorPixels:0.0} px. Elfogadható és menthető.";
            }
            DrawCalibration();
        }
    }
    private void UpdateLidarHitHistory()
    {
        if (LidarHitHistory is null) return;
        (DateTimeOffset At, float Angle, float Distance)[] hits;
        lock (_lidarDiagnosticsGate) hits = _recentLidarHits.Reverse().Take(40).ToArray();
        var model = _calibration.Active
            ? ProjectionCalibration.TryCreate(_calibration.Snapshot().Recorded ?? Array.Empty<CalibrationMeasurement>())
            : _activeCalibration;
        LidarHitHistory.Items.Clear();
        foreach (var hit in hits)
        {
            var xy = model?.Transform(hit.Angle, hit.Distance);
            LidarHitHistory.Items.Add($"{hit.At:HH:mm:ss.fff} | {hit.Angle,6:0.0}° | {hit.Distance,6:0} mm"
                + (xy is { } p ? $" | X={p.X:0}, Y={p.Y:0}" : ""));
        }
    }
    private void DrawLidarMiniRadar()
    {
        if (LidarMiniRadar is null) return;
        if (_lidar is null) { LidarMiniRadar.Children.Clear(); return; }
        var w = LidarMiniRadar.ActualWidth;
        var h = LidarMiniRadar.ActualHeight;
        if (w < 40 || h < 40) return;
        LidarMiniRadar.Children.Clear();
        var scans = _lidar.GetLatestPoints().Where(p => p.DistanceMillimeters > 0).Take(1200).ToArray();
        var contour = _lidar.IsLearning ? _lidar.GetLearningPreview() : _lidar.GetLearnedDistances();
        var max = _sonarDisplayRange;
        var cx = w / 2; var cy = h / 2; var radius = Math.Min(w, h) * .43;
        var ring = new Ellipse { Width = radius * 2, Height = radius * 2,
            Stroke = Brushes.SlateGray, StrokeThickness = 1 };
        Canvas.SetLeft(ring, cx - radius); Canvas.SetTop(ring, cy - radius);
        LidarMiniRadar.Children.Add(ring);
        var x1 = cx + LidarLeftLimit.Value / max * radius;
        var x2 = cx + LidarRightLimit.Value / max * radius;
        var y1 = cy - LidarTopLimit.Value / max * radius;
        var y2 = cy - LidarBottomLimit.Value / max * radius;
        var frame = new System.Windows.Shapes.Rectangle { Width = Math.Abs(x2 - x1), Height = Math.Abs(y2 - y1),
            Stroke = Brushes.Orange, StrokeThickness = 1.5, StrokeDashArray = new DoubleCollection { 5, 3 } };
        Canvas.SetLeft(frame, Math.Min(x1, x2)); Canvas.SetTop(frame, Math.Min(y1, y2));
        LidarMiniRadar.Children.Add(frame);
        var drawing = new DrawingGroup();
        var dc = drawing.Open();
        // Átlátszó vászonkeret: az Image mérete ne a pontfelhő befoglaló téglalapjától függjön.
        dc.DrawRectangle(Brushes.Transparent, null, new System.Windows.Rect(0, 0, w, h));
        dc.PushClip(new RectangleGeometry(new System.Windows.Rect(0, 0, w, h)));
        void Dot(double angle, double distance, double size, System.Windows.Media.Brush brush)
        {
            if (distance <= 0) return;
            var a = angle * Math.PI / 180d;
            var rr = distance / max * radius;
            var (sin, cos) = Math.SinCos(a);
            dc.DrawEllipse(brush, null, new System.Windows.Point(cx + cos * rr, cy - sin * rr), size / 2, size / 2);
        }
        var shape = new Polyline { Stroke = Brushes.White, StrokeThickness = 1.6 };
        for (var i = 0; i < contour.Length; i++)
        {
            if (contour[i] is not { } distance || distance <= 0) continue;
            var a = (i + .5) * Math.PI / 180d;
            var rr = Math.Min(radius, distance / max * radius);
            shape.Points.Add(new Point(cx + Math.Cos(a) * rr, cy - Math.Sin(a) * rr));
        }
        LidarMiniRadar.Children.Add(shape);
        foreach (var scan in scans) Dot(scan.AngleDegrees, scan.DistanceMillimeters, 2, Brushes.DarkSeaGreen);
        LidarForegroundEventArgs? recent;
        DateTimeOffset at;
        lock (_lidarDiagnosticsGate) { recent = _lastLidarDeviation; at = _lastLidarDeviationAt; }
        if (recent is not null && DateTimeOffset.UtcNow - at < TimeSpan.FromSeconds(1.5))
            Dot(recent.AngleDegrees, recent.DistanceMillimeters, 10, Brushes.Red);
        dc.Pop();
        dc.Close();
        drawing.Freeze();
        LidarMiniRadar.Children.Add(new System.Windows.Controls.Image { Source = new DrawingImage(drawing), Width = w, Height = h, IsHitTestVisible = false });
        var label = new TextBlock { Text = $"Fehér: {shape.Points.Count}/360 | zöld: {scans.Length} | {max:0} mm",
            Foreground = Brushes.White, FontSize = 11,
            Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(180, 0, 0, 0)) };
        Canvas.SetLeft(label, 3); Canvas.SetTop(label, 3);
        LidarMiniRadar.Children.Add(label);
    }
    private void UpdateLidarDiagnostics()
    {
        if (LidarLiveDiagnostics is null) return;
        var lidar = _lidar;
        if (lidar is null)
        {
            LidarLiveDiagnostics.Text = "LiDAR: nincs csatlakoztatva.";
            return;
        }
        LidarForegroundEventArgs? last;
        DateTimeOffset at;
        long count;
        lock (_lidarDiagnosticsGate)
        {
            last = _lastLidarDeviation;
            at = _lastLidarDeviationAt;
            count = _lidarDeviationCount;
        }
        var learning = lidar.IsLearning;
        var baseline = lidar.GetLearnedDistances();
        var covered = baseline.Count(x => x is > 0);
        var source = learning ? "MOST TANUL (korábbi referencia törölve)"
            : covered > 0 ? "aktív tanult referencia (lehet korábban betöltött)" : "NINCS tanult referencia";
        var coverage = learning ? lidar.LearningAngleCount : covered;
        var status = $"LiDAR: {lidar.State} | Háttér: {source} | szögek: {coverage}/360 | küszöb: {lidar.DeviationThresholdMm:0} mm | minimum: {lidar.MinimumDistanceMm:0} mm | eltérések: {count}";
        if (last is not null)
        {
            var age = DateTimeOffset.UtcNow - at;
            var model = _calibration.Active
                ? ProjectionCalibration.TryCreate(_calibration.Snapshot().Recorded ?? Array.Empty<CalibrationMeasurement>())
                : _activeCalibration;
            var xy = model?.Transform(last.AngleDegrees, last.DistanceMillimeters);
            status += $"\\nUtolsó érzékelés ({age.TotalSeconds:0.0} s): {last.AngleDegrees:0.0}° / {last.DistanceMillimeters:0} mm"
                + $" | háttér: {last.ReferenceDistanceMillimeters:0} mm | eltérés: {last.DifferenceMillimeters:0} mm ({last.DifferencePercent:0.0}%)"
                + (xy is { } p ? $" | képernyő: {p.X:0}, {p.Y:0} px" : " | képernyő: még nincs kalibrálva");
        }
        else status += "\\nMég nincs küszöböt átlépő érzékelés.";
        LidarLiveDiagnostics.Text = status;
    }
    private void DrawCalibration()
    {
        if (CalibrationCanvas is null) return;
        CalibrationCanvas.Children.Clear();
        var w = CalibrationCanvas.ActualWidth; var h = CalibrationCanvas.ActualHeight;
        if (w < 20 || h < 20 || _lidar is null) return;
        var snap = _calibration.Snapshot();
        var scans = _lidar.GetLatestPoints()
            .Where(p => p.DistanceMillimeters > 0 && float.IsFinite(p.DistanceMillimeters))
            .Take(1500).ToArray();
        // Full 360° sonar footprint always fits the host canvas.
        var maxDistance = _sonarDisplayRange / (CalibrationZoomSlider?.Value ?? 1d);
        var radius = Math.Min(w, h) * .43;
        var cx = w / 2; var cy = h / 2;
        (double X, double Y) Oriented(double x, double y)
        {
            var rot = LidarRotationCombo?.SelectedIndex ?? 0;
            for (var k = 0; k < rot; k++) (x, y) = (-y, x);
            if (LidarMirrorX?.IsChecked == true) x = -x;
            if (LidarMirrorY?.IsChecked == true) y = -y;
            return (x, y);
        }
        void Mark(double angle, double distance, double size, System.Windows.Media.Brush fill)
        {
            var a = angle * Math.PI / 180d;
            var rr = distance / maxDistance * radius;
            var dot = new Ellipse { Width = size, Height = size, Fill = fill };
            var (xx, yy) = Oriented(Math.Cos(a) * rr, Math.Sin(a) * rr);
            Canvas.SetLeft(dot, cx + xx - size / 2);
            Canvas.SetTop(dot, cy - yy - size / 2);
            CalibrationCanvas.Children.Add(dot);
        }
        // The origin is the physical LiDAR position. Do not draw a fixed-size
        // radar circle: zoom should scale the measurements and clip at canvas edges.
        var originHorizontal = new System.Windows.Shapes.Line
        {
            X1 = cx - 9, X2 = cx + 9, Y1 = cy, Y2 = cy,
            Stroke = Brushes.DodgerBlue, StrokeThickness = 2, IsHitTestVisible = false
        };
        var originVertical = new System.Windows.Shapes.Line
        {
            X1 = cx, X2 = cx, Y1 = cy - 9, Y2 = cy + 9,
            Stroke = Brushes.DodgerBlue, StrokeThickness = 2, IsHitTestVisible = false
        };
        CalibrationCanvas.Children.Add(originHorizontal);
        CalibrationCanvas.Children.Add(originVertical);
        var originLabel = new TextBlock
        {
            Text = "LiDAR (0, 0)", Foreground = Brushes.DodgerBlue,
            Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(190, 12, 22, 36)),
            Padding = new Thickness(3), IsHitTestVisible = false
        };
        Canvas.SetLeft(originLabel, cx + 12);
        Canvas.SetTop(originLabel, cy + 9);
        CalibrationCanvas.Children.Add(originLabel);
        // Orange rectangle: physical limits relative to the LiDAR, using the same zoom as the scan.
        var left = cx + LidarLeftLimit.Value / maxDistance * radius;
        var right = cx + LidarRightLimit.Value / maxDistance * radius;
        var top = cy - LidarTopLimit.Value / maxDistance * radius;
        var bottom = cy - LidarBottomLimit.Value / maxDistance * radius;
        var limitFrame = new System.Windows.Shapes.Rectangle
        {
            Width = Math.Abs(right - left), Height = Math.Abs(bottom - top),
            Stroke = Brushes.Orange, StrokeThickness = 2,
            StrokeDashArray = new DoubleCollection { 6, 4 },
            IsHitTestVisible = false
        };
        Canvas.SetLeft(limitFrame, Math.Min(left, right)); Canvas.SetTop(limitFrame, Math.Min(top, bottom));
        CalibrationCanvas.Children.Add(limitFrame);
        // Background contour: the actual freshly measured learning preview, or active reference.
        var contour = _lidar.IsLearning ? _lidar.GetLearningPreview() : _lidar.GetLearnedDistances();
        var outline = new Polyline { Stroke = Brushes.White, StrokeThickness = 1.8, IsHitTestVisible = false };
        for (var i = 0; i < contour.Length; i++)
        {
            if (contour[i] is not { } dist || dist <= 0) continue;
            var radians = (i + .5) * Math.PI / 180d;
            var rr = dist / maxDistance * radius;
            var (xx, yy) = Oriented(Math.Cos(radians) * rr, Math.Sin(radians) * rr);
            outline.Points.Add(new Point(cx + xx, cy - yy));
        }
        CalibrationCanvas.Children.Add(outline);
        foreach (var p in scans) Mark(p.AngleDegrees, p.DistanceMillimeters, 2.5, Brushes.LightGreen);
        if (_orientationStage && !_lidar.IsLearning)
        {
            var projected = scans.Select(p => { var a = p.AngleDegrees * Math.PI / 180d;
                return Oriented(p.DistanceMillimeters * Math.Cos(a), p.DistanceMillimeters * Math.Sin(a)); }).ToArray();
            var orientedBackground = new float?[360];
            for (int i = 0; i < contour.Length; i++) if (contour[i] is > 0)
            {
                var backgroundRadians = (i + .5) * Math.PI / 180d;
                var (x, y) = Oriented(Math.Cos(backgroundRadians), Math.Sin(backgroundRadians));
                var backgroundIndex = (int)Math.Floor((Math.Atan2(y, x) * 180 / Math.PI + 360) % 360);
                orientedBackground[backgroundIndex] = contour[i];
            }
            _projectionCalibration?.ShowOrientation(projected, orientedBackground,
                LidarLeftLimit.Value, LidarRightLimit.Value, LidarTopLimit.Value, LidarBottomLimit.Value, maxDistance);
        }
        LidarForegroundEventArgs? recent;
        DateTimeOffset recentAt;
        lock (_lidarDiagnosticsGate) { recent = _lastLidarDeviation; recentAt = _lastLidarDeviationAt; }
        if (recent is not null && DateTimeOffset.UtcNow - recentAt < TimeSpan.FromSeconds(1.5))
            Mark(recent.AngleDegrees, recent.DistanceMillimeters, 11, Brushes.Red);
        if (snap.Recorded is { } recorded)
        {
            foreach (var p in recorded) Mark(p.Angle, p.Distance, 9, Brushes.LimeGreen);
            if (ProjectionCalibration.TryCreate(recorded) is { } model)
            {
                foreach (var target in snap.Points.Where(p => !p.Done))
                {
                    var estimate = model.Inverse(target.X * _settings.ProjectionWidth,
                        target.Y * _settings.ProjectionHeight);
                    if (estimate is { } lidar) Mark(lidar.Angle, lidar.Distance, 7, Brushes.Red);
                }
            }
        }
        if (snap.LiveAngle is { } angle && snap.LiveDistance is { } distance)
            Mark(angle, distance, 11, Brushes.DodgerBlue);
        var info = new TextBlock {
            Text = $"LiDAR 360° | 0–{maxDistance:0} mm | nagyítás: {CalibrationZoomSlider.Value:0.0}× | háttér: {outline.Points.Count}/360 szög\\n"
                + (snap.LiveAngle is { } a && snap.LiveDistance is { } d
                    ? $"Érintés: {a:0.0}° / {d:0} mm" : "Érintésre vár"),
            Foreground = Brushes.White, Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(190, 12, 22, 36)),
            Padding = new Thickness(4), FontSize = 12 };
        Canvas.SetLeft(info, 4); Canvas.SetTop(info, 4); CalibrationCanvas.Children.Add(info);
        if (_calibrationMouse is { } mouse)
        {
            var mmX = (mouse.X - cx) / radius * maxDistance;
            var mmY = (cy - mouse.Y) / radius * maxDistance;
            var pos = new TextBlock { Text = $"LiDAR: X {mmX:+0;-0;0} mm | Y {mmY:+0;-0;0} mm",
                Foreground = Brushes.Yellow, Background = Brushes.Black, Padding = new Thickness(5) };
            Canvas.SetLeft(pos, 4); Canvas.SetTop(pos, 50); CalibrationCanvas.Children.Add(pos);
        }
    }
    private void GamePreview_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (GameMouseLidarPosition is null || GamePreviewGrid is null) return;
        if (_orientationStage || _calibration.Active || CalibrationOverlay.Visibility == Visibility.Visible)
        {
            GameMouseLidarPosition.Visibility = Visibility.Collapsed;
            return;
        }
        GameMouseLidarPosition.Visibility = Visibility.Visible;
        if (_activeCalibration is null || GamePreviewGrid.ActualWidth <= 0 || GamePreviewGrid.ActualHeight <= 0)
        {
            GameMouseLidarPosition.Text = "LiDAR: kalibráció szükséges";
            return;
        }
        var p = e.GetPosition(GamePreviewGrid);
        var sx = p.X / GamePreviewGrid.ActualWidth * _settings.ProjectionWidth;
        var sy = p.Y / GamePreviewGrid.ActualHeight * _settings.ProjectionHeight;
        var lidar = _activeCalibration.Inverse(sx, sy);
        if (lidar is null)
        {
            GameMouseLidarPosition.Text = "LiDAR: ezen a ponton nincs leképezés";
            return;
        }
        var radians = lidar.Value.Angle * Math.PI / 180d;
        var x = lidar.Value.Distance * Math.Cos(radians);
        var y = lidar.Value.Distance * Math.Sin(radians);
        for (int k = 0; k < LidarRotationCombo.SelectedIndex; k++) (x, y) = (-y, x);
        if (LidarMirrorX.IsChecked == true) x = -x;
        if (LidarMirrorY.IsChecked == true) y = -y;
        GameMouseLidarPosition.Text = $"LiDAR: X {x:+0;-0;0} mm | Y {y:+0;-0;0} mm";
    }
    private void GamePreview_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (GameMouseLidarPosition is not null) GameMouseLidarPosition.Visibility = Visibility.Collapsed;
    }
    private void CalibrationCanvas_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        _calibrationMouse = e.GetPosition(CalibrationCanvas);
        DrawCalibration();
    }
    private void CalibrationCanvas_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        _calibrationMouse = null;
    }
    // Rebuild the initial rectangular frame from the learned 360-degree contour.
    // The points are physical millimetres from the LiDAR origin, not screen pixels.
    private void FitLidarBoundsToLearnedContour()
    {
        if (!_orientationStage || _lidar is null || _lidar.IsLearning
            || LidarRotationCombo is null || LidarMirrorX is null || LidarMirrorY is null) return;
        var contour = _lidar.GetLearnedDistances();
        var coordinates = new List<(double X, double Y)>();
        for (int i = 0; i < contour.Length; i++)
        {
            if (contour[i] is not { } distance || distance <= 0 || !float.IsFinite(distance)) continue;
            var radians = (i + .5) * Math.PI / 180d;
            double x = distance * Math.Cos(radians), y = distance * Math.Sin(radians);
            for (int k = 0; k < LidarRotationCombo.SelectedIndex; k++) (x, y) = (-y, x);
            if (LidarMirrorX.IsChecked == true) x = -x;
            if (LidarMirrorY.IsChecked == true) y = -y;
            coordinates.Add((x, y));
        }
        if (coordinates.Count < 2) return;
        double ClampMm(double value) => Math.Clamp(Math.Round(value), -10000d, 10000d);
        LidarLeftLimit.Value = ClampMm(coordinates.Min(p => p.X));
        LidarRightLimit.Value = ClampMm(coordinates.Max(p => p.X));
        LidarBottomLimit.Value = ClampMm(coordinates.Min(p => p.Y));
        LidarTopLimit.Value = ClampMm(coordinates.Max(p => p.Y));
        LidarNumericSlider_ValueChanged(this, new RoutedPropertyChangedEventArgs<double>(0, 0));
    }
    private void LidarOrientation_Changed(object sender, RoutedEventArgs e)
    {
        if (_lidar is not null && LidarRotationCombo is not null && LidarMirrorX is not null && LidarMirrorY is not null)
            _lidar.SetOrientation(LidarRotationCombo.SelectedIndex * 90, LidarMirrorX.IsChecked == true, LidarMirrorY.IsChecked == true);
        if (_orientationStage && _lidar?.IsLearning == false)
        {
            FitLidarBoundsToLearnedContour();
            DrawCalibration();
        }
    }
    private void BeginPointTraining_Click(object sender, RoutedEventArgs e)
    {
        if (!_orientationStage || _lidar?.IsLearning != false) return;
        _orientationStage = false;
        _lidar.SetOrientation(LidarRotationCombo.SelectedIndex * 90, LidarMirrorX.IsChecked == true, LidarMirrorY.IsChecked == true);
        BeginPointTrainingButton.IsEnabled = false;
        OrientationControls.Visibility = Visibility.Collapsed;
        _calibration.Begin(_settings.ProjectionWidth, _settings.ProjectionHeight);
        CalibrationStatus.Text = "2. szakasz: ötpontos tanítás. Nyomd meg a Pont mérésének indítása gombot.";
        DrawCalibration();
    }
    private void CalibrationCanvas_SizeChanged(object sender, SizeChangedEventArgs e) => DrawCalibration();
    private void AcceptCalibration_Click(object sender, RoutedEventArgs e)
    {
        if (_lidar is null || _calibration.Snapshot() is not { Completed: true }) return;
        try
        {
            _calibration.Save(_lidar.SerialNumber, _settings.TargetDisplayId, _lidar.GetLearnedDistances(),
                (float)LidarLeftLimit.Value, (float)LidarRightLimit.Value,
                (float)LidarTopLimit.Value, (float)LidarBottomLimit.Value,
                UseDisplayScalingCheck.IsChecked == true,
                (float)LidarMinimumDistance.Value, (float)LidarThresholdSlider.Value,
                LidarRotationCombo.SelectedIndex * 90, LidarMirrorX.IsChecked == true, LidarMirrorY.IsChecked == true,
                _lidar.CaptureConfig(), _settings.ProjectionOffsetX, _settings.ProjectionOffsetY);
            var profile = CalibrationSession.ListSaved(_lidar.SerialNumber, _settings.TargetDisplayId).FirstOrDefault().Profile;
            _activeCalibration = profile is null ? null : CreateCalibrationForCurrentProjection(profile);
            _activeProfile = profile;
            if (profile is not null) ApplySavedCalibrationOptions(profile);
            _calibration.Cancel();
            _touch.Reset();
            _touchEnabled = false;
            _externalGame.ReleasePointer();
            CalibrationOverlay.Visibility = Visibility.Collapsed;
            CloseProjectionCalibration();
            RefreshSavedCalibrations();
            EnableLidarClicksIfCalibrated();
            LidarStatus.Text = _activeCalibration is null
                ? "Ötpontos kalibráció és SonarMax elmentve, de a leképezés nem számítható: játék-érintés nem használható."
                : "Ötpontos kalibráció és a hozzá tartozó SonarMax mentve; LiDAR játék-kattintás automatikusan BE (a pontossági figyelmeztetés ellenére is).";
        }
        catch (Exception ex) { LidarStatus.Text = ex.Message; }
    }
    private void RestartCalibration_Click(object sender, RoutedEventArgs e) => Calibrate_Click(sender, e);
    private void CancelCalibration_Click(object sender, RoutedEventArgs e)
    {
        if (_lidar?.IsLearning == true) _lidar.StopLearning();
        _calibration.Cancel();
        _touch.Reset();
        _touchEnabled = false;
        _externalGame.ReleasePointer();
        CloseProjectionCalibration();
        CalibrationOverlay.Visibility = Visibility.Collapsed;
    }
    private void CloseProjectionCalibration()
    {
        if (_projectionCalibration is null) return;
        _projectionCalibration.Close();
        _projectionCalibration = null;
    }
    private async void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (_closeApproved) return;
        e.Cancel = true;
        if (_closingHost || _lidarTransition) return;
        _closingHost = true;
        _timer.Stop();
        InvalidatePendingHits();
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= DisplaySettingsChanged;
        try
        {
            if (_newLidarControllerWindow is { } window)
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
            _externalGame.Dispose();
            CloseWebProjection();
            CloseProjectionCalibration();
            _lidarHitTestWindow?.Close();
            _lidarHitTestWindow = null;
            _closeApproved = true;
            Dispatcher.BeginInvoke(new Action(Close));
        }
    }
}

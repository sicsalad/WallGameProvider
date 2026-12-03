using System.ComponentModel;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Input;
using System.Windows.Shapes;
using EasyWall.RPLIDAR;
using EasyWall.GameHost;

namespace EasyWall;

public partial class MainWindow : Window
{
    private readonly IRplidarDeviceDiscovery _discovery = new WindowsRplidarDeviceDiscovery();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private readonly object _sync = new();
    private IRplidarController? _lidar;
    private RplidarPoint? _lastPoint, _intervalPoint;
    private RplidarDeviationEventArgs? _lastDeviation;
    private DateTimeOffset _lastDeviationAt;
    private readonly List<RplidarCalibrationPoint> _draftCalibration = [];
    private bool _coordinateLearning;
    private bool _coordinateClickMode;
    private readonly Queue<string> _pendingHits = new();
    private readonly Queue<(float Angle, float Distance, DateTimeOffset Time)> _pendingHitMarkers = new();
    private readonly List<(float Angle, float Distance, DateTimeOffset Time)> _activeHitMarkers = new();
    private readonly ObservableCollection<string> _hitItems = new();
    private bool _watching, _busy, _closing;
    private bool _allowCloseAfterCleanup;
    public Func<CalibrationSnapshot?>? HostCalibrationSnapshot { get; set; }
    private float _from, _to;
    private double _maxRange = 6000;
    private float _angleOffset;
    private int _angleDirection = 1;
    private bool _syncingAngleControls;
    private bool _uiReady;

    public MainWindow()
    {
        InitializeComponent();
        _uiReady = true;
        HitsListBox.ItemsSource = _hitItems;
        RefreshProfileNames();
        _timer.Tick += (_, _) => Render();
        _timer.Start();
    }


    private void RefreshProfileNames()
    {
        var current = ProfileNameCombo.Text;
        ProfileNameCombo.ItemsSource = RplidarSettingsProfiles.Names();
        ProfileNameCombo.Text = current;
    }

    private void RefreshProfiles_Click(object sender, RoutedEventArgs e) => RefreshProfileNames();

    private void SaveProfile_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (_lidar is null) throw new InvalidOperationException("Előbb válassz LiDAR eszközt.");
            if (_lidar.IsLearning) throw new InvalidOperationException("Előbb fejezd be a távolságtanítást.");
            var name = ProfileNameCombo.Text;
            if (!float.TryParse(DeviationPercentText.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out var threshold)
                || !float.IsFinite(threshold) || threshold <= 0 || threshold > 100)
                throw new ArgumentException("Az eltérési küszöb 0 és 100 százalék között legyen.");
            if (!double.TryParse(MaxRangeText.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out var range)
                || !double.IsFinite(range) || range < 100 || range > 100000)
                throw new ArgumentException("A térképskála 100 és 100000 mm között legyen.");
            if (_coordinateLearning) ApplyReferenceCoordinateEdit();
            var profile = new RplidarSettingsProfile(1, name, _lidar.SerialNumber,
                _angleDirection, _angleOffset, threshold,
                DistanceMapCheck.IsChecked == true, range, ScanModeCombo.SelectedIndex,
                _lidar.GetLearnedDistances(), _draftCalibration.ToArray());
            RplidarSettingsProfiles.Save(profile);
            RefreshProfileNames();
            StatusText.Text = $"Profil mentve: {name}";
        }
        catch (Exception ex) { Error(ex); }
    }

    private void LoadProfile_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (_lidar is null) throw new InvalidOperationException("Előbb válassz LiDAR eszközt.");
            if (_lidar.IsLearning) throw new InvalidOperationException("Előbb fejezd be a távolságtanítást.");
            var profile = RplidarSettingsProfiles.Load(ProfileNameCombo.Text);
            if (!string.Equals(profile.DeviceSerial, _lidar.SerialNumber, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("A profil másik LiDAR sorozatszámához tartozik.");
            // Validate the calibration before changing any active settings.
            if (profile.CalibrationPoints.Length is > 0 and < 3)
                throw new InvalidOperationException("A profil kevesebb mint három XY referenciapontot tartalmaz.");
            if (profile.CalibrationPoints.Length >= 3)
            {
                var validation = new RplidarCoordinateCalibration();
                validation.SetPoints(profile.CalibrationPoints);
            }
            if (profile.LearnedDistances.Any(v => v.HasValue &&
                (!float.IsFinite(v.Value) || v.Value <= 0)))
                throw new InvalidOperationException("Érvénytelen tanult távolságok a profilban.");

            ReverseAngleCheck.IsChecked = profile.AngleDirection == -1;
            SetAngleOffset(profile.AngleOffsetDegrees);
            _lidar.LoadLearnedDistances(profile.LearnedDistances);
            _lidar.DeviationThresholdPercent = profile.DeviationThresholdPercent;
            DeviationPercentText.Text = profile.DeviationThresholdPercent.ToString("0.##", CultureInfo.CurrentCulture);
            _maxRange = profile.MaximumRangeMillimeters;
            MaxRangeText.Text = _maxRange.ToString("0.##", CultureInfo.CurrentCulture);
            DistanceMapCheck.IsChecked = profile.EnableDistanceMap;
            ScanModeCombo.SelectedIndex = profile.ScanModeIndex;

            if (profile.CalibrationPoints.Length >= 3) _lidar.SetCalibrationPoints(profile.CalibrationPoints);
            else _lidar.ClearCalibrationPoints();
            _coordinateLearning = false;
            _coordinateClickMode = false;
            _draftCalibration.Clear();
            _draftCalibration.AddRange(profile.CalibrationPoints);
            RefreshCalibrationList();
            LearningStatusText.Text = $"Betöltött tanult referencia: {_lidar.LearnedAngleCount}/360 fok.";
            StatusText.Text = $"Profil betöltve: {profile.Name}";
            Render();
        }
        catch (Exception ex) { Error(ex); }
    }

    private async void ScanButton_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        _busy = true;
        ScanButton.IsEnabled = false;
        try
        {
            await ReleaseAsync();
            ControlsBox.IsEnabled = false;
            DevicesListBox.ItemsSource = null;
            StatusText.Text = "Keresés...";
            var devices = await _discovery.DiscoverAsync();
            DevicesListBox.ItemsSource = devices;
            StatusText.Text = devices.Count == 0 ? "Nem található válaszoló RPLIDAR." : $"{devices.Count} igazolt RPLIDAR található.";
        }
        catch (Exception ex) { Error(ex); }
        finally { _busy = false; ScanButton.IsEnabled = true; }
    }

    private async void DevicesListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_busy || DevicesListBox.SelectedItem is not RplidarDevice device) return;
        _busy = true;
        try
        {
            await ReleaseAsync();
            _lidar = new RplidarController(device);
            _lidar.PointReceived += OnPoint;
            _lidar.DeviationDetected += OnDeviation;
            DistanceMapCheck.IsChecked = true;
            _lidar.EnableDistanceMap = true;
            _lidar.AngleDirection = _angleDirection;
            _lidar.AngleOffsetDegrees = _angleOffset;
            ControlsBox.IsEnabled = true;
            _coordinateLearning = false;
            _draftCalibration.Clear();
            _draftCalibration.AddRange(_lidar.GetCalibrationPoints().Select((p, i) => p.Number > 0 ? p : p with { Number = i + 1 }));
            RefreshCalibrationList();
            LearningStatusText.Text = $"Eltárolt referencia: {_lidar.LearnedAngleCount}/360 fok.";
            StatusText.Text = $"Kiválasztva: {device.PortName}. Kapcsolódj az eszközhöz.";
        }
        catch (Exception ex) { Error(ex); }
        finally { _busy = false; }
    }

    private void OnPoint(object? sender, RplidarPointEventArgs e)
    {
        lock (_sync)
        {
            _lastPoint = e.Point;
            if (_watching && (_from <= _to
                ? e.Point.AngleDegrees >= _from && e.Point.AngleDegrees <= _to
                : e.Point.AngleDegrees >= _from || e.Point.AngleDegrees <= _to))
                _intervalPoint = e.Point;
        }
    }

    private void OnDeviation(object? sender, RplidarDeviationEventArgs e)
    {
        lock (_sync)
        {
            _lastDeviation = e;
            _lastDeviationAt = DateTimeOffset.UtcNow;
            var xy = e.X.HasValue && e.Y.HasValue
                ? $"X={e.X.Value:F1}, Y={e.Y.Value:F1}"
                : "XY: nincs kalibrálva";
            _pendingHitMarkers.Enqueue((e.AngleDegrees, e.DistanceMillimeters, DateTimeOffset.UtcNow));
            while (_pendingHitMarkers.Count > 500) _pendingHitMarkers.Dequeue();
            _pendingHits.Enqueue($"{DateTime.Now:HH:mm:ss.fff} | {xy} | {e.AngleDegrees:F2}° | {e.DistanceMillimeters:F1} mm");
            while (_pendingHits.Count > 500) _pendingHits.Dequeue();
        }
    }


    private bool TryReferenceFields(out int number, out double x, out double y)
    {
        number = 0;
        x = 0;
        y = 0;
        if (!int.TryParse(ReferenceNumberText.Text, out number) || number < 1 ||
            !double.TryParse(ReferenceXText.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out x) ||
            !double.TryParse(ReferenceYText.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out y) ||
            !double.IsFinite(x) || !double.IsFinite(y))
        {
            StatusText.Text = "Adj meg pozitív egész pontszámot és érvényes X, Y koordinátát.";
            return false;
        }
        return true;
    }

    private int PointNumber(RplidarCalibrationPoint p, int index) => p.Number > 0 ? p.Number : index + 1;

    private void UpsertReference(int number, double x, double y, float angle, float distance)
    {
        var index = _draftCalibration.FindIndex((p) => p.Number == number);
        var point = new RplidarCalibrationPoint(angle, distance, x, y, number);
        if (index >= 0) _draftCalibration[index] = point;
        else _draftCalibration.Add(point);
        RefreshCalibrationList();
        CoordinateStatusText.Text = $"Pont {number}: X={x:0.##}, Y={y:0.##}; LiDAR {angle:0.##}°, {distance:0.#} mm.";
    }

    private void BeginCoordinates_Click(object sender, RoutedEventArgs e)
    {
        if (_lidar is null) { StatusText.Text = "Előbb válassz LiDAR-t."; return; }
        _coordinateLearning = true;
        _coordinateClickMode = false;
        CoordinateStatusText.Text = "Tanítás aktív. Add meg a pontszámot és a saját XY értékeidet.";
    }

    private void CaptureCoordinate_Click(object sender, RoutedEventArgs e)
    {
        if (_lidar is null || !_coordinateLearning) { StatusText.Text = "Előbb indítsd az XY tanítást."; return; }
        if (!TryReferenceFields(out _, out _, out _)) return;
        _coordinateClickMode = true;
        CoordinateStatusText.Text = "Most kattints a radartérképen a kijelölt pont helyére. Újabb kattintás felülírja ugyanazt a pontot.";
    }

    private void CaptureTouchCoordinate_Click(object sender, RoutedEventArgs e)
    {
        if (_lidar is null || !_coordinateLearning) { StatusText.Text = "Előbb indítsd az XY tanítást."; return; }
        if (!TryReferenceFields(out var number, out var x, out var y)) return;
        RplidarDeviationEventArgs? hit;
        DateTimeOffset time;
        lock (_sync) { hit = _lastDeviation; time = _lastDeviationAt; }
        if (hit is null || DateTimeOffset.UtcNow - time > TimeSpan.FromSeconds(2))
        {
            StatusText.Text = "Nincs friss LiDAR-találat (2 másodpercen belüli szükséges).";
            return;
        }
        UpsertReference(number, x, y, hit.AngleDegrees, hit.DistanceMillimeters);
    }

    private void DeleteCoordinate_Click(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(ReferenceNumberText.Text, out var number) || number < 1) return;
        _draftCalibration.RemoveAll(p => p.Number == number);
        RefreshCalibrationList();
        CoordinateStatusText.Text = $"A(z) {number}. pont törölve a szerkesztett listából. Mentéshez: Tanulás kész.";
    }

    private void ReferenceFields_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        ApplyReferenceCoordinateEdit();
        Keyboard.ClearFocus();
        e.Handled = true;
    }

    private void ReferenceFields_LostFocus(object sender, RoutedEventArgs e) => ApplyReferenceCoordinateEdit();

    private void ApplyReferenceCoordinateEdit()
    {
        if (!_uiReady || !_coordinateLearning) return;
        if (!TryReferenceFields(out var number, out var x, out var y)) return;
        var index = _draftCalibration.FindIndex(p => p.Number == number);
        if (index < 0) return;
        _draftCalibration[index] = _draftCalibration[index] with { X = x, Y = y };
        RefreshCalibrationList();
    }

    private void CalibrationPointsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_uiReady || CalibrationPointsList.SelectedIndex < 0) return;
        var index = CalibrationPointsList.SelectedIndex;
        if (index >= _draftCalibration.Count) return;
        var point = _draftCalibration.OrderBy(p => p.Number).ElementAt(index);
        ReferenceNumberText.Text = point.Number.ToString(CultureInfo.CurrentCulture);
        ReferenceXText.Text = point.X.ToString("0.##", CultureInfo.CurrentCulture);
        ReferenceYText.Text = point.Y.ToString("0.##", CultureInfo.CurrentCulture);
    }

    private void FinishCoordinates_Click(object sender, RoutedEventArgs e)
    {
        if (!_coordinateLearning || _lidar is null) return;
        try
        {
            ApplyReferenceCoordinateEdit();
            _lidar.SetCalibrationPoints(_draftCalibration);
            _coordinateLearning = false;
            _coordinateClickMode = false;
            CoordinateStatusText.Text = $"XY tanítás kész: {_draftCalibration.Count} számozott pont mentve.";
        }
        catch (Exception ex) { Error(ex); }
    }

    private void RadarClickLayer_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (!_coordinateLearning || !_coordinateClickMode || _lidar is null) return;
        if (!TryReferenceFields(out var number, out var x, out var y)) return;
        var width = RadarCanvas.ActualWidth;
        var height = RadarCanvas.ActualHeight;
        if (width < 20 || height < 20) return;
        var centerX = width / 2d;
        var centerY = height / 2d;
        var radius = Math.Max(1d, Math.Min(width, height) / 2d - 20d);
        var position = e.GetPosition(RadarCanvas);
        var dx = position.X - centerX;
        var dy = centerY - position.Y;
        var pixels = Math.Sqrt(dx * dx + dy * dy);
        if (pixels > radius || pixels < 0.01)
        {
            StatusText.Text = "A radarkörön belül, de a középponton kívül kattints.";
            return;
        }
        var angle = (float)((Math.Atan2(dy, dx) * 180d / Math.PI + 360d) % 360d);
        var distance = (float)(pixels / radius * _maxRange);
        UpsertReference(number, x, y, angle, distance);
        e.Handled = true;
    }

    private void RenderReferenceMarkers(double width, double height, double radius)
    {
        RadarReferenceLayer.Width = width;
        RadarReferenceLayer.Height = height;
        RadarReferenceLayer.Children.Clear();
        var cx = width / 2d;
        var cy = height / 2d;
        foreach (var p in _draftCalibration)
        {
            var radians = p.AngleDegrees * Math.PI / 180d;
            var r = p.DistanceMillimeters / _maxRange * radius;
            var x = cx + r * Math.Cos(radians);
            var y = cy - r * Math.Sin(radians);
            if (r > radius) continue;
            var marker = new Ellipse { Width = 22, Height = 22, Fill = Brushes.Gold,
                Stroke = Brushes.Black, StrokeThickness = 1 };
            Canvas.SetLeft(marker, x - 11);
            Canvas.SetTop(marker, y - 11);
            RadarReferenceLayer.Children.Add(marker);
            var label = new TextBlock { Text = p.Number.ToString(CultureInfo.InvariantCulture),
                Foreground = Brushes.Black, FontSize = 11, FontWeight = FontWeights.Bold };
            Canvas.SetLeft(label, x - (p.Number >= 10 ? 7 : 3.5));
            Canvas.SetTop(label, y - 8);
            RadarReferenceLayer.Children.Add(label);
        }
    }

    private void RefreshCalibrationList()
    {
        CalibrationPointsList.ItemsSource = _draftCalibration.OrderBy(p => p.Number)
            .Select(p => $"{p.Number}. X={p.X:0.##}, Y={p.Y:0.##} | {p.AngleDegrees:0.##}°, {p.DistanceMillimeters:0.#} mm")
            .ToArray();
        if (!_coordinateLearning)
            CoordinateStatusText.Text = _lidar?.HasCoordinateCalibration == true
                ? $"Betöltve: {_draftCalibration.Count} referenciapont."
                : "Nincs aktív XY kalibráció.";
    }

    private void LearningCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (!_uiReady || _lidar is null) return;
        try
        {
            if (LearningCheck.IsChecked == true)
            {
                if (_lidar.State != RplidarConnectionState.Scanning)
                    throw new InvalidOperationException("Tanuláshoz előbb indítsd el a szkennelést.");
                if (!float.TryParse(DeviationPercentText.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out var threshold))
                    throw new ArgumentException("Érvénytelen százalék.");
                _lidar.DeviationThresholdPercent = threshold;
                _lidar.StartLearning();
                LearningStatusText.Text = "Tanulás folyamatban...";
            }
            else
            {
                _lidar.StopLearning();
                LearningStatusText.Text = $"Tanulás kész: {_lidar.LearnedAngleCount}/360 fok. Referencia mentve.";
            }
        }
        catch (Exception ex)
        {
            Error(ex);
            if (LearningCheck.IsChecked == true) LearningCheck.IsChecked = false;
        }
    }

    private async Task ExecuteAsync(Func<IRplidarController, Task> action)
    {
        if (_busy || _lidar is null) return;
        _busy = true;
        try
        {
            await action(_lidar);
            StatusText.Text = $"Kapcsolat: {_lidar.State}; motor: {(_lidar.IsMotorRunning ? "BE" : "KI")}";
        }
        catch (Exception ex) { Error(ex); }
        finally { _busy = false; }
    }

    private void Connect_Click(object sender, RoutedEventArgs e) => _ = ExecuteAsync(async l =>
    {
        await l.ConnectAsync();
        HealthText.Text = HealthString(l.Health);
    });
    private void Disconnect_Click(object sender, RoutedEventArgs e) => _ = ExecuteAsync(l => l.DisconnectAsync());
    private void MotorOn_Click(object sender, RoutedEventArgs e) => _ = ExecuteAsync(l => l.StartMotorAsync());
    private void MotorOff_Click(object sender, RoutedEventArgs e) => _ = ExecuteAsync(l => l.StopMotorAsync());
    private void ScanOn_Click(object sender, RoutedEventArgs e) => _ = ExecuteAsync(l =>
        l.StartScanAsync(ScanModeCombo.SelectedIndex == 1 ? RplidarScanMode.Force : RplidarScanMode.Normal));
    private void ScanOff_Click(object sender, RoutedEventArgs e) => _ = ExecuteAsync(l => l.StopScanAsync());
    private void StopAll_Click(object sender, RoutedEventArgs e) => _ = ExecuteAsync(async l =>
    {
        await l.StopScanAsync();
        await l.StopMotorAsync();
    });
    private void Health_Click(object sender, RoutedEventArgs e) => _ = ExecuteAsync(async l =>
        HealthText.Text = HealthString(await l.RefreshHealthAsync()));
    private static string HealthString(RplidarHealth? h) => h is null ? "Nincs adat" :
        $"{h.Status}, hibakód: {h.ErrorCode}, mérve: {h.ReadAt:HH:mm:ss}";


    private void ReverseAngle_Changed(object sender, RoutedEventArgs e)
    {
        _angleDirection = ReverseAngleCheck.IsChecked == true ? -1 : 1;
        if (_lidar is not null) _lidar.AngleDirection = _angleDirection;
        if (_uiReady) ResetDisplayedMeasurements();
    }

    private void AngleOffsetSlider_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_syncingAngleControls) return;
        SetAngleOffset((float)e.NewValue);
    }

    private void AngleOffsetText_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        ApplyTypedAngleOffset();
        Keyboard.ClearFocus();
        e.Handled = true;
    }

    private void AngleOffsetText_LostFocus(object sender, RoutedEventArgs e) => ApplyTypedAngleOffset();

    private void ApplyTypedAngleOffset()
    {
        if (!float.TryParse(AngleOffsetText.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out var value)
            || !float.IsFinite(value) || value < -180 || value > 180)
        {
            AngleOffsetText.Text = _angleOffset.ToString("0.##", CultureInfo.CurrentCulture);
            StatusText.Text = "A szögeltolás -180° és +180° között lehet.";
            return;
        }
        SetAngleOffset(value);
    }

    private void SetAngleOffset(float degrees)
    {
        _angleOffset = degrees;
        if (_lidar is not null) _lidar.AngleOffsetDegrees = degrees;
        _syncingAngleControls = true;
        AngleOffsetSlider.Value = degrees;
        AngleOffsetText.Text = degrees.ToString("0.##", CultureInfo.CurrentCulture);
        _syncingAngleControls = false;
        ResetDisplayedMeasurements();
    }

    private void ResetDisplayedMeasurements()
    {
        lock (_sync) { _lastPoint = null; _intervalPoint = null; }
        LastPointText.Text = "Várakozás új mérésre...";
        IntervalText.Text = "Várakozás új mérésre...";
    }

    private void DistanceMap_Changed(object sender, RoutedEventArgs e)
    {
        if (_lidar is not null) _lidar.EnableDistanceMap = DistanceMapCheck.IsChecked == true;
    }

    private static string FormatPoint(RplidarPoint p) =>
        $"{p.AngleDegrees:F2}° | {p.DistanceMillimeters:F1} mm | minőség: {p.Quality}";

    private void ShowLastPoint_Click(object sender, RoutedEventArgs e)
    {
        lock (_sync)
            LastPointText.Text = _lastPoint is { } p ? FormatPoint(p) : "Még nincs mérési pont.";
    }

    private void WatchInterval_Click(object sender, RoutedEventArgs e)
    {
        if (!ParseAngle(FromAngleText.Text, out var from) || !ParseAngle(ToAngleText.Text, out var to))
        {
            MessageBox.Show("A szögek 0 és 360 között legyenek."); return;
        }
        lock (_sync) { _from = from; _to = to; _intervalPoint = null; _watching = true; }
        IntervalText.Text = "Várakozás mérési pontra...";
    }
    private static bool ParseAngle(string text, out float value) =>
        float.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value)
        && float.IsFinite(value) && value >= 0 && value <= 360;

    private void ApplyRange_Click(object sender, RoutedEventArgs e)
    {
        if (!double.TryParse(MaxRangeText.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out var range)
            || !double.IsFinite(range) || range < 100 || range > 100000)
        {
            MessageBox.Show("100–100000 mm közötti távolságot adj meg."); return;
        }
        _maxRange = range;
        Render();
    }
    private void RadarCanvas_SizeChanged(object sender, SizeChangedEventArgs e) => Render();

    private void Render()
    {
        lock (_sync)
        {
            var count = 0;
            while (_pendingHits.Count > 0 && count++ < 60)
                _hitItems.Insert(0, _pendingHits.Dequeue());
        }
        while (_hitItems.Count > 200) _hitItems.RemoveAt(_hitItems.Count - 1);
        lock (_sync)
        {
            while (_pendingHitMarkers.Count > 0)
                _activeHitMarkers.Add(_pendingHitMarkers.Dequeue());
        }
        var now = DateTimeOffset.UtcNow;
        _activeHitMarkers.RemoveAll(m => now - m.Time >= TimeSpan.FromMilliseconds(1500));
        if (_activeHitMarkers.Count > 500) _activeHitMarkers.RemoveRange(0, _activeHitMarkers.Count - 500);
        lock (_sync)
            if (_lastDeviation is { } deviation)
                DeviationText.Text = $"Távolság a LiDAR középpontjától: {deviation.DistanceMillimeters:F1} mm | Szög: {deviation.AngleDegrees:F2}°";
        lock (_sync)
            if (_watching && _intervalPoint is { } p) IntervalText.Text = FormatPoint(p);

        var w = RadarCanvas.ActualWidth;
        var h = RadarCanvas.ActualHeight;
        if (w < 20 || h < 20) return;
        var cx = w / 2; var cy = h / 2;
        var radius = Math.Max(1, Math.Min(w, h) / 2 - 20);
        Circle(RadarOuter, cx, cy, radius);
        Circle(RadarMiddle, cx, cy, radius / 2);
        RadarHorizontal.X1 = cx - radius; RadarHorizontal.X2 = cx + radius;
        RadarHorizontal.Y1 = RadarHorizontal.Y2 = cy;
        RadarVertical.Y1 = cy - radius; RadarVertical.Y2 = cy + radius;
        RadarVertical.X1 = RadarVertical.X2 = cx;
        Canvas.SetLeft(RadarCenter, cx - 4); Canvas.SetTop(RadarCenter, cy - 4);
        RadarClickLayer.Width = w;
        RadarClickLayer.Height = h;
        RenderReferenceMarkers(w, h, radius);
        RadarHitLayer.Width = w;
        RadarHitLayer.Height = h;
        RadarHitLayer.Children.Clear();
        foreach (var hit in _activeHitMarkers)
        {
            if (hit.Distance <= 0 || hit.Distance > _maxRange) continue;
            var angle = hit.Angle * Math.PI / 180d;
            var distance = hit.Distance / _maxRange * radius;
            var marker = new Ellipse { Width = 8, Height = 8, Fill = Brushes.Red };
            Canvas.SetLeft(marker, cx + distance * Math.Cos(angle) - 4);
            Canvas.SetTop(marker, cy - distance * Math.Sin(angle) - 4);
            RadarHitLayer.Children.Add(marker);
        }

        // Overlay the host's calibration data without opening a second serial connection.
        if (HostCalibrationOverlayCheck.IsChecked == true && HostCalibrationSnapshot?.Invoke() is { } host)
        {
            void Overlay(float angle, float distance, System.Windows.Media.Brush brush, double size)
            {
                if (distance <= 0 || distance > _maxRange) return;
                var rad = angle * Math.PI / 180d;
                var rr = distance / _maxRange * radius;
                var dot = new Ellipse { Width = size, Height = size, Fill = brush,
                    Stroke = Brushes.White, StrokeThickness = 1 };
                Canvas.SetLeft(dot, cx + rr * Math.Cos(rad) - size / 2);
                Canvas.SetTop(dot, cy - rr * Math.Sin(rad) - size / 2);
                RadarHitLayer.Children.Add(dot);
            }
            foreach (var point in host.Recorded ?? Array.Empty<CalibrationMeasurement>())
                Overlay(point.Angle, point.Distance, Brushes.LimeGreen, 12);
            if (host.LiveAngle is { } angle && host.LiveDistance is { } distance)
                Overlay(angle, distance, Brushes.DodgerBlue, 14);
        }

        // The learned contour is independent of the live map toggle and remains visible.
        var learned = _lidar?.GetLearnedDistances();
        var learnedPoints = new PointCollection();
        if (learned is not null)
        {
            for (var i = 0; i < 360; i++)
            {
                if (learned[i] is not { } distance || distance <= 0 || distance > _maxRange) continue;
                var angle = (i + 0.5) * Math.PI / 180d;
                var r = distance / _maxRange * radius;
                learnedPoints.Add(new Point(cx + r * Math.Cos(angle), cy - r * Math.Sin(angle)));
            }
        }
        RadarLearnedShape.Points = learnedPoints;
        RadarLearnedShape.IsHitTestVisible = false;

        if (_lidar?.EnableDistanceMap != true)
        {
            RadarShape.Points.Clear();
            RadarInfoText.Text = $"Élő térkép KI (jelöld be a 360°-os távolságtérképet) | tanult: {learnedPoints.Count}/360 fok | LiDAR: {_lidar?.State.ToString() ?? "nincs csatlakoztatva"}";
            return;
        }
        var measurements = _lidar.GetLastCompleteRevolution()
            .Where(m => m.DistanceMillimeters > 0 && m.DistanceMillimeters <= _maxRange)
            .OrderBy(m => m.ActualAngle).ToArray();
        var points = new PointCollection();
        foreach (var m in measurements)
        {
            var a = m.ActualAngle * Math.PI / 180;
            var r = m.DistanceMillimeters / _maxRange * radius;
            points.Add(new Point(cx + r * Math.Cos(a), cy - r * Math.Sin(a)));
        }
        RadarShape.Points = points;
        RadarInfoText.Text = $"Zöld: {measurements.Length} pont | fehér: {learnedPoints.Count} fok | skála: {_maxRange:0} mm | LiDAR: {_lidar?.State.ToString() ?? "nincs csatlakoztatva"}" + (measurements.Length < 30 ? " | Kevés mérési pont: ellenőrizd a portot, a szkennelést és a térkép kapcsolót." : "");
    }

    private static void Circle(System.Windows.Shapes.Ellipse ellipse, double cx, double cy, double r)
    {
        ellipse.Width = ellipse.Height = 2 * r;
        Canvas.SetLeft(ellipse, cx - r); Canvas.SetTop(ellipse, cy - r);
    }

    private void Error(Exception ex) => StatusText.Text = "Hiba: " + ex.Message;

    private async Task ReleaseAsync()
    {
        if (_lidar is null) return;
        var previous = _lidar;
        _lidar = null;
        previous.PointReceived -= OnPoint;
        previous.DeviationDetected -= OnDeviation;
        _coordinateLearning = false;
        _coordinateClickMode = false;
        _draftCalibration.Clear();
        lock (_sync) { _lastDeviation = null; _pendingHits.Clear(); _pendingHitMarkers.Clear(); }
        _activeHitMarkers.Clear();
        _hitItems.Clear();
        RefreshCalibrationList();
        if (previous.IsLearning) previous.StopLearning();
        if (_uiReady) LearningCheck.IsChecked = false;
        await previous.DisposeAsync();
    }

    private async void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (_allowCloseAfterCleanup) return;
        e.Cancel = true;
        if (_closing) return;
        _closing = true;
        IsEnabled = false;
        _timer.Stop();
        try { await ReleaseAsync(); }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine("LiDAR cleanup: " + ex); }
        // Never call Close synchronously from the original Closing dispatch.
        // Schedule a fresh close after the async cleanup and current WPF close cycle finish.
        _ = Dispatcher.BeginInvoke(new Action(() =>
        {
            _allowCloseAfterCleanup = true;
            Close();
        }), DispatcherPriority.Background);
    }
}

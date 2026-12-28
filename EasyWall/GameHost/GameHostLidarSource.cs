using EasyWall.Lidar;

namespace EasyWall.GameHost;

/// <summary>A játékhost és az új, közös LiDAR-vezérlő közötti adapter. Nem nyit saját COM-portot.
/// A fizikai minőség, háttér, orientáció és téglalap szűrés az új pipeline-on fut.
/// A vetítés öt mérési pontból számított homográfiája és a játék érintéskövetése külön marad.</summary>
internal sealed class GameHostLidarSource : IAsyncDisposable
{
    private readonly ILidarController _controller;
    private readonly LidarInfo _device;
    private readonly object _gate = new();
    private readonly Queue<LidarPoint> _points = new();
    private readonly ILidarPointFilter[] _previousFilters;
    private LidarQualityFilter _quality;
    private LidarThresholdFilter _threshold;
    private LidarOrientationFilter _orientation = new();
    private LidarWindowFilter _window = new() { MinimumX = -6000, MaximumX = 6000, MinimumY = -6000, MaximumY = 6000 };
    private bool _disposed;
    public event EventHandler<LidarForegroundEventArgs>? DeviationDetected;

    public GameHostLidarSource(ILidarController controller, LidarInfo device)
    {
        _controller = controller;
        _device = device;
        _previousFilters = controller.PointFilters.Filters.ToArray();
        _quality = _previousFilters.OfType<LidarQualityFilter>().FirstOrDefault()?.Snapshot() as LidarQualityFilter ?? new();
        var mode = _previousFilters.OfType<LidarThresholdFilter>().FirstOrDefault()?.LearningMode ?? LidarThresholdLearningMode.Median;
        _threshold = new() { LearningMode = mode, Margin = 40, MinimumDistanceMm = 150 };
        // A kezelőben előre megadott fizikai paramétereket átvesszük, a hátteret
        // csak mentett, az eszközhöz tartozó kalibrációból vagy új tanításból használjuk.
        if (_previousFilters.OfType<LidarThresholdFilter>().FirstOrDefault()?.Snapshot() is LidarThresholdFilter threshold)
        { _threshold = threshold; _threshold.SetStatus(LidarThresholdStatus.Empty); }
        if (_previousFilters.OfType<LidarOrientationFilter>().FirstOrDefault()?.Snapshot() is LidarOrientationFilter orientation)
            _orientation = orientation;
        if (_previousFilters.OfType<LidarWindowFilter>().FirstOrDefault()?.Snapshot() is LidarWindowFilter window)
            _window = window;
        InstallFilters();
        controller.PointReceived += OnRawPoint;
        controller.FilteredPointReceived += OnFilteredPoint;
    }

    private void InstallFilters() => _controller.PointFilters.SetFilters([_quality, _threshold, _orientation, _window]);
    public LidarConnectionState State => _controller.State.ConnectionState;
    public LidarHealth? Health => _controller.Info?.Health;
    public string SerialNumber => _controller.Info?.SerialNumber ?? _device.SerialNumber;
    public bool IsMotorRunning => _controller.State.IsMotorRunning;
    public bool IsLearning { get { lock (_gate) return _threshold.Status == LidarThresholdStatus.Collect; } }
    public bool HasActiveBackground { get { lock (_gate) return _threshold.Status == LidarThresholdStatus.Active; } }
    public int MeasuredAngleCount { get { lock (_gate) return _threshold.MeasuredAngleCount; } }
    public int LearningAngleCount { get { lock (_gate) return _threshold.LearningAngleCount; } }
    public float MinimumDistanceMm
    {
        get { lock (_gate) return _threshold.MinimumDistanceMm; }
        set { lock (_gate) _threshold.Edit(() => _threshold.MinimumDistanceMm = value); }
    }
    public float DeviationThresholdMm
    {
        get { lock (_gate) return _threshold.Margin; }
        set { lock (_gate) _threshold.Edit(() => _threshold.Margin = (int)Math.Round(value)); }
    }

    private async Task Execute(LidarCommand command, IReadOnlyDictionary<LidarCommandArgument, string>? args = null)
    {
        var result = await _controller.Command(command, args).ConfigureAwait(false);
        if (!result.Success) throw new InvalidOperationException(result.Message);
    }
    public Task ConnectAsync() => Execute(LidarCommand.Connect, new Dictionary<LidarCommandArgument, string>
    { [LidarCommandArgument.PortName] = _device.PortName, [LidarCommandArgument.SerialNumber] = _device.SerialNumber });
    public Task StartMotorAsync() => Execute(LidarCommand.StartMotor);
    public Task StopMotorAsync() => Execute(LidarCommand.StopMotor);
    public Task StartScanAsync(LidarScanMode mode) => Execute(LidarCommand.StartScan, new Dictionary<LidarCommandArgument, string>
    { [LidarCommandArgument.ScanMode] = mode.ToString() });
    public Task StopScanAsync() => Execute(LidarCommand.StopScan);

    public void StartLearning()
    {
        lock (_gate) { _threshold.SetStatus(LidarThresholdStatus.Empty); _threshold.SetStatus(LidarThresholdStatus.Collect); }
    }
    public void StopLearning()
    {
        lock (_gate)
        {
            if (_threshold.Status != LidarThresholdStatus.Collect) return;
            _threshold.SetStatus(LidarThresholdStatus.Stable);
            if (_threshold.MeasuredAngleCount > 0) _threshold.SetStatus(LidarThresholdStatus.Active);
        }
    }
    public void ClearLearnedDistances() { lock (_gate) _threshold.SetStatus(LidarThresholdStatus.Empty); }
    public float?[] GetLearnedDistances() { lock (_gate) return _threshold.GetDistances(); }
    public float?[] GetLearningPreview() { lock (_gate) return _threshold.GetLearningPreview(); }

    /// <summary>A korábbi profilok 360 nyers poláris távolságát mm-re kerekítve tölti át.</summary>
    public void LoadLearnedDistances(float?[] distances)
    {
        if (distances.Length != 360 || distances.Any(d => d.HasValue && (!float.IsFinite(d.Value) || d.Value < 0)))
            throw new ArgumentException("Érvénytelen háttérprofil.");
        lock (_gate)
        {
            _threshold.SetStatus(LidarThresholdStatus.Empty);
            _threshold.Edit(() => _threshold.Distances = distances.Select(d => d > 0 ? (int?)Math.Max(1, (int)Math.Round(d.Value)) : null).ToArray());
            if (_threshold.MeasuredAngleCount > 0) _threshold.SetStatus(LidarThresholdStatus.Active);
        }
    }

    /// <summary>A régi, forgatás UTÁNI tükrözést a pipeline forgatás ELŐTTI Y-tükrözésére alakítja.</summary>
    public void SetOrientation(int rotation, bool mirrorX, bool mirrorY)
    {
        lock (_gate) _orientation.Edit(() =>
        {
            _orientation.ReverseAngle = mirrorX != mirrorY;
            _orientation.AngleOffset = ((mirrorX && mirrorY ? rotation + 180 :
                mirrorX ? 180 - rotation : mirrorY ? -rotation : rotation) % 360 + 360) % 360;
            _orientation.OffsetX = _orientation.OffsetY = 0;
        });
    }
    public void SetBoxLimits(float left, float right, float top, float bottom)
    {
        lock (_gate) _window.Edit(() =>
        {
            _window.MinimumX = (int)Math.Floor(Math.Min(left, right));
            _window.MaximumX = (int)Math.Ceiling(Math.Max(left, right));
            _window.MinimumY = (int)Math.Floor(Math.Min(top, bottom));
            _window.MaximumY = (int)Math.Ceiling(Math.Max(top, bottom));
        });
    }

    /// <summary>Az ötpontos profilhoz a ténylegesen működő fizikai láncot is eltárolja.</summary>
    public string CaptureConfig()
    {
        lock (_gate) return new LidarConfig
        {
            Name = "GameHost", Device = _controller.Info as LidarInfo, PortName = _controller.Info?.PortName,
            ScanMode = _controller.State.ScanMode ?? LidarScanMode.Normal,
            Filters = [_quality, _threshold, _orientation, _window]
        }.ToJson();
    }
    /// <summary>A fizikai szűrőket visszaállítja a port újranyitása nélkül. Idegen eszköz vagy hibás lánc nem alkalmazható.</summary>
    public LidarScanMode RestoreConfig(string json, bool requireActiveBackground = true)
    {
        var config = LidarConfig.FromJson(json);
        if (config.Device is not null && !string.Equals(config.Device.SerialNumber, SerialNumber, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("A kalibráció másik fizikai LiDAR-hoz tartozik.");
        if (config.Filters.Count != 4 || config.Filters[0] is not LidarQualityFilter quality
            || config.Filters[1] is not LidarThresholdFilter threshold
            || config.Filters[2] is not LidarOrientationFilter orientation || config.Filters[3] is not LidarWindowFilter window
            || (requireActiveBackground && (threshold.Status != LidarThresholdStatus.Active || threshold.MeasuredAngleCount == 0)))
            throw new ArgumentException("Érvénytelen játékhost szűrőlánc.");
        lock (_gate)
        {
            _quality = quality; _threshold = threshold; _orientation = orientation; _window = window;
            InstallFilters();
        }
        return config.ScanMode;
    }
    /// <summary>A kezelőben módosított paraméterek a host szűrőláncának
    /// azonos helyére kerülnek. A host a pontos példányt használja tovább.</summary>
    public bool ReplaceFilter(LidarConfiguredFilter original, LidarConfiguredFilter replacement)
    {
        replacement.Validate();
        lock (_gate)
        {
            if (_disposed) return false;
            if (ReferenceEquals(original,_quality) && replacement is LidarQualityFilter quality) _quality = quality;
            else if (ReferenceEquals(original,_threshold) && replacement is LidarThresholdFilter threshold)
            {
                // A háttér újratanítása a kalibrációs varázsló feladata; a kezelő
                // a margin/minimum/minőség és a tanulási mód paramétereit állíthatja.
                if (threshold.Status != _threshold.Status) throw new InvalidOperationException("A háttér állapotát a kalibrációs varázsló kezeli.");
                _threshold = threshold;
            }
            else if (ReferenceEquals(original,_orientation) && replacement is LidarOrientationFilter orientation) _orientation = orientation;
            else if (ReferenceEquals(original,_window) && replacement is LidarWindowFilter window) _window = window;
            else return false;
            InstallFilters();
            return true;
        }
    }
    public (int Left,int Right,int Top,int Bottom) GetBoxLimits()
    {
        lock (_gate) return (_window.MinimumX,_window.MaximumX,_window.MaximumY,_window.MinimumY);
    }
    public (double X,double Y) Orient(double x,double y)
    {
        lock (_gate)
        {
            if (_orientation.ReverseAngle) y=-y;
            var (sin,cos)=Math.SinCos(_orientation.AngleOffset*Math.PI/180);
            return (x*cos-y*sin+_orientation.OffsetX,x*sin+y*cos+_orientation.OffsetY);
        }
    }
    public bool IsWithinBox(double x,double y)
    {
        lock (_gate) return x>=_window.MinimumX && x<=_window.MaximumX && y>=_window.MinimumY && y<=_window.MaximumY;
    }
    public LidarPoint[] GetLatestPoints() { lock (_gate) return _points.Reverse().ToArray(); }
    private void OnRawPoint(object? sender, LidarPointEventArgs e)
    {
        lock (_gate)
        {
            if (_disposed) return;
            if (_points.Count >= 1200) _points.Dequeue();
            _points.Enqueue(e.Point);
        }
    }
    private void OnFilteredPoint(object? sender, LidarPointEventArgs e)
    {
        LidarForegroundEventArgs? hit = null;
        lock (_gate)
        {
            var p = e.Point;
            if (_disposed || _threshold.GetActiveReference(p.AngleDegrees) is not int reference || reference <= 0
                || p.DistanceMillimeters <= 0 || !float.IsFinite(p.DistanceMillimeters)) return;
            var baseline = (double)reference;
            // Megőrizzük a régi téglalap-kilépési távolságot: ha az origó a dobozban van,
            // a keret széle és a tanult háttér közül a közelebbi a hatásos referencia.
            if (_orientation.OffsetX == 0 && _orientation.OffsetY == 0 && _window.MinimumX <= 0 && _window.MaximumX >= 0 && _window.MinimumY <= 0 && _window.MaximumY >= 0)
            {
                var cos = p.ConvertedX / p.DistanceMillimeters;
                var sin = p.ConvertedY / p.DistanceMillimeters;
                if (cos > 1e-6) baseline = Math.Min(baseline, _window.MaximumX / cos);
                if (cos < -1e-6) baseline = Math.Min(baseline, _window.MinimumX / cos);
                if (sin > 1e-6) baseline = Math.Min(baseline, _window.MaximumY / sin);
                if (sin < -1e-6) baseline = Math.Min(baseline, _window.MinimumY / sin);
            }
            if (baseline <= 0 || p.DistanceMillimeters >= baseline - _threshold.Margin
                || p.DistanceMillimeters < _threshold.MinimumDistanceMm) return;
            hit = new(p, (float)baseline);
        }
        DeviationDetected?.Invoke(this, hit);
    }
    /// <summary>Kizárólag a host munkamenetét zárja; a közös vezérlő tulajdonosa a főablak.</summary>
    public async ValueTask DisposeAsync()
    {
        lock (_gate) { if (_disposed) return; _disposed = true; }
        _controller.PointReceived -= OnRawPoint;
        _controller.FilteredPointReceived -= OnFilteredPoint;
        try { await Execute(LidarCommand.Disconnect).ConfigureAwait(false); }
        finally { _controller.PointFilters.SetFilters(_previousFilters); }
    }
}

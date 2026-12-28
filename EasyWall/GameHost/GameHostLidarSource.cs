using EasyWall.Lidar;

namespace EasyWall.GameHost;

/// <summary>A játékhost és a közös vezérlő adaptere. A tényleges, szabadon szerkeszthető
/// PointFilters lánc az egyetlen szűrési forrás; nem tartunk fenn második, rejtett láncot.
/// Az ötpontos vetítési leképezés a nyers poláris koordinátákat használja.</summary>
internal sealed class GameHostLidarSource : IAsyncDisposable
{
    private readonly ILidarController _controller;
    private readonly LidarInfo _device;
    private readonly object _gate = new();
    private readonly Queue<LidarPoint> _points = new();
    private readonly ILidarPointFilter[] _previousFilters;
    private volatile bool _disposed;
    public event EventHandler<LidarForegroundEventArgs>? DeviationDetected;

    public GameHostLidarSource(ILidarController controller, LidarInfo device)
    {
        _controller = controller;
        _device = device;
        _previousFilters = controller.PointFilters.Filters.ToArray();
        // Csak az első, még konfigurálatlan munkamenet kap alapértelmezett láncot.
        // A mentett profil betöltése az üres láncot és tetszőleges sorrendet is megtartja.
        if (_previousFilters.Length == 0) ResetLegacyFilters();
        else controller.PointFilters.SetFilters(_previousFilters.Select(f => f is LidarConfiguredFilter configured ? configured.Snapshot() : f));
        controller.PointReceived += OnRawPoint;
        controller.FilteredPointReceived += OnFilteredPoint;
    }

    private LidarThresholdFilter? FirstThreshold => _controller.PointFilters.Filters.OfType<LidarThresholdFilter>().FirstOrDefault();
    private LidarOrientationFilter? FirstOrientation => _controller.PointFilters.Filters.OfType<LidarOrientationFilter>().FirstOrDefault();
    private LidarWindowFilter? FirstWindow => _controller.PointFilters.Filters.OfType<LidarWindowFilter>().FirstOrDefault();
    private LidarThresholdFilter[] Thresholds => _controller.PointFilters.Filters.OfType<LidarThresholdFilter>().ToArray();
    public LidarConnectionState State => _controller.State.ConnectionState;
    public LidarHealth? Health => _controller.Info?.Health;
    public string SerialNumber => _controller.Info?.SerialNumber ?? _device.SerialNumber;
    public bool IsMotorRunning => _controller.State.IsMotorRunning;

    /// <summary>A tanuló szűrők továbbra is kapnak mintákat, de nem generálunk játékbemenetet.</summary>
    public bool IsLearning
    {
        get
        {
            foreach (var filter in _controller.PointFilters.CurrentSnapshot)
                if (filter is LidarThresholdFilter { Status: LidarThresholdStatus.Collect }
                    || filter is LidarConverterFilter { Status: LidarConverterStatus.GetX1 or LidarConverterStatus.GetX2 or LidarConverterStatus.GetY1 or LidarConverterStatus.GetY2 })
                    return true;
            return false;
        }
    }
    public bool CanPublishHits => !_disposed && !IsLearning;
    public bool HasThreshold => FirstThreshold is not null;
    /// <summary>A lánc utolsó bekapcsolt kalibrációja adja a végső vászonkoordinátát.</summary>
    public LidarCalibrationFilter? ActiveCalibration => _controller.PointFilters.CurrentSnapshot.OfType<LidarCalibrationFilter>().LastOrDefault(f=>f.Enabled);
    public bool HasCalibrationFilter => _controller.PointFilters.CurrentSnapshot.Any(f=>f is LidarCalibrationFilter);

    public void InstallCalibration(CalibrationMeasurement[] points,int width,int height,string displayId,int offsetX,int offsetY,int? displayOrientation=null)
    {
        var old = _controller.PointFilters.CurrentSnapshot.OfType<LidarCalibrationFilter>().LastOrDefault();
        var filter = new LidarCalibrationFilter
        {
            Points=points, Enabled=true, ReferenceWidth=width, ReferenceHeight=height,
            DisplayId=displayId, ProjectionOffsetX=offsetX, ProjectionOffsetY=offsetY, DisplayOrientationDegrees=displayOrientation,
            SonarColor=old?.SonarColor, ShowSonarPoints=old is null ? true : old.ShowSonarPoints
        };
        filter.Validate();
        if (old is null) _controller.PointFilters.AddFilter(filter);
        else _controller.PointFilters.ReplaceFilter(old,filter);
    }

    /// <summary>Az újonnan kézzel létrehozott leképezést az aktuális vetítéshez társítjuk.</summary>
    public void BindUnassignedCalibration(string displayId,int offsetX,int offsetY,int? displayOrientation=null)
    {
        foreach (var filter in _controller.PointFilters.CurrentSnapshot.OfType<LidarCalibrationFilter>())
            filter.Edit(() =>
            {
                if (string.IsNullOrWhiteSpace(filter.DisplayId))
                {
                    filter.DisplayId=displayId; filter.ProjectionOffsetX=offsetX; filter.ProjectionOffsetY=offsetY;
                }
                if (filter.DisplayId==displayId && filter.DisplayOrientationDegrees is null)
                    filter.DisplayOrientationDegrees=displayOrientation;
            });
    }

    public bool HasActiveBackground
    {
        get { var filters = Thresholds; return filters.Length > 0 && filters.All(f => f.Status == LidarThresholdStatus.Active && f.MeasuredAngleCount > 0); }
    }
    public int MeasuredAngleCount { get { var filters=Thresholds; return filters.Length == 0 ? 0 : filters.Min(f=>f.MeasuredAngleCount); } }
    public int LearningAngleCount { get { var filters=Thresholds; return filters.Length == 0 ? 0 : filters.Min(f=>f.LearningAngleCount); } }
    public float MinimumDistanceMm
    {
        get => FirstThreshold?.MinimumDistanceMm ?? 0;
        set { if (FirstThreshold is { } filter) filter.Edit(() => filter.MinimumDistanceMm=value); }
    }
    public float DeviationThresholdMm
    {
        get => FirstThreshold?.Margin ?? 0;
        set { if (FirstThreshold is { } filter) filter.Edit(() => filter.Margin=(int)Math.Round(value)); }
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

    /// <summary>A varázsló a ténylegesen létező Threshold szűrőket tanítja.
    /// Ha a felhasználó eltávolította őket, nem hozunk létre új rejtett szűrőt.</summary>
    public void StartLearning()
    {
        foreach (var threshold in Thresholds) threshold.RestartLearning();
    }
    public void StopLearning()
    {
        foreach (var threshold in Thresholds)
        {
            if (threshold.Status != LidarThresholdStatus.Collect) continue;
            threshold.SetStatus(LidarThresholdStatus.Stable);
            if (threshold.MeasuredAngleCount > 0) threshold.SetStatus(LidarThresholdStatus.Active);
        }
    }
    public void PauseBackgroundLearning()
    {
        foreach (var threshold in Thresholds)
            if (threshold.Status == LidarThresholdStatus.Collect) threshold.SetStatus(LidarThresholdStatus.Stable);
    }
    public void ClearLearnedDistances() { foreach(var threshold in Thresholds) threshold.SetStatus(LidarThresholdStatus.Empty); }
    public float?[] GetLearnedDistances() => FirstThreshold?.GetDistances() ?? new float?[360];
    public float?[] GetLearningPreview() => FirstThreshold?.GetLearningPreview() ?? new float?[360];

    /// <summary>Régi, csak külön mezőket tartalmazó JSON kompatibilis alaplánca.
    /// A mai, teljes LidarConfigJson esetében ezt soha nem hívjuk meg.</summary>
    public void ResetLegacyFilters() => _controller.PointFilters.SetFilters([
        new LidarQualityFilter(),
        new LidarOrientationFilter(),
        new LidarThresholdFilter { LearningMode = LidarThresholdLearningMode.Median, Margin = 44, MinimumDistanceMm = 15 },
        new LidarWindowFilter { MinimumX = -6000, MaximumX = 6000, MinimumY = -6000, MaximumY = 6000 }
    ]);

    public void LoadLearnedDistances(float?[] distances)
    {
        if (distances.Length != 360 || distances.Any(d => d.HasValue && (!float.IsFinite(d.Value) || d.Value < 0)))
            throw new ArgumentException("Érvénytelen háttérprofil.");
        if (FirstThreshold is not { } threshold) return;
        threshold.SetStatus(LidarThresholdStatus.Empty);
        threshold.Edit(() => threshold.Distances = distances.Select(d => d > 0 ? (int?)Math.Max(1, (int)Math.Round(d.Value)) : null).ToArray());
        if (threshold.MeasuredAngleCount > 0) threshold.SetStatus(LidarThresholdStatus.Active);
    }
    public void SetOrientation(int rotation, bool mirrorX, bool mirrorY)
    {
        if (FirstOrientation is not { } orientation) return;
        orientation.Edit(() =>
        {
            orientation.MirrorX = orientation.MirrorY = false;
            orientation.ReverseAngle = mirrorX != mirrorY;
            orientation.AngleOffset = ((mirrorX && mirrorY ? rotation + 180 :
                mirrorX ? 180 - rotation : mirrorY ? -rotation : rotation) % 360 + 360) % 360;
            orientation.OffsetX = orientation.OffsetY = 0;
        });
    }
    public void SetBoxLimits(float left, float right, float top, float bottom)
    {
        if (FirstWindow is not { } window) return;
        window.Edit(() =>
        {
            window.MinimumX = (int)Math.Floor(Math.Min(left, right));
            window.MaximumX = (int)Math.Ceiling(Math.Max(left, right));
            window.MinimumY = (int)Math.Floor(Math.Min(top, bottom));
            window.MaximumY = (int)Math.Ceiling(Math.Max(top, bottom));
        });
    }

    /// <summary>Pillanatkép a tényleges, rendezett láncról (üres lánc is érvényes).</summary>
    public string CaptureConfig()
    {
        var filters = _controller.PointFilters.Filters;
        if (filters.Any(f => f is not LidarConfiguredFilter))
            throw new InvalidOperationException("Nem szerializálható szűrő van a láncban.");
        return new LidarConfig
        {
            Name = "GameHost", Device = _controller.Info as LidarInfo ?? _device, PortName = _controller.Info?.PortName ?? _device.PortName,
            ScanMode = _controller.State.ScanMode ?? LidarScanMode.Normal,
            Filters = filters.Cast<LidarConfiguredFilter>().ToList()
        }.ToJson();
    }
    /// <summary>A fájl teljes láncát portbontás nélkül alkalmazza, a sorrendet és az állapotokat megőrizve.</summary>
    public LidarScanMode RestoreConfig(string json)
    {
        var config = LidarConfig.FromJson(json);
        if (config.Device is not null && !string.Equals(config.Device.SerialNumber, SerialNumber, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("A kalibráció másik fizikai LiDAR-hoz tartozik.");
        _controller.PointFilters.SetFilters(config.Filters);
        return config.ScanMode;
    }
    // A régi mezők csak kompatibilitási metaadatok. Nem szűrünk újra ezek alapján.
    public (int Left,int Right,int Top,int Bottom) GetBoxLimits() => FirstWindow is { } w
        ? (w.MinimumX,w.MaximumX,w.MaximumY,w.MinimumY) : (-12000,12000,12000,-12000);
    public (double X,double Y) Orient(double x,double y)
    {
        foreach(var filter in _controller.PointFilters.CurrentSnapshot)
            if(filter is LidarOrientationFilter orientation)
                (x,y)=orientation.Transform(x,y);
        return (x,y);
    }
    /// <summary>Infer the physical orientation from fresh ordered calibration targets.
    /// The freshly learned raw threshold stays valid. Explicit manual/multiple orientation filters are left alone.</summary>
    public bool ApplyAutomaticOrientation(IReadOnlyList<CalibrationMeasurement> points)
    {
        var chain=_controller.PointFilters.CurrentSnapshot;
        var orientations=chain.OfType<LidarOrientationFilter>().ToArray();
        if (orientations.Length!=1 || !orientations[0].AutoFromCalibration ||
            LidarOrientationFilter.Infer(points) is not { } inferred) return false;
        var current=orientations[0];
        inferred.OffsetX=current.OffsetX; inferred.OffsetY=current.OffsetY;
        inferred.SonarColor=current.SonarColor; inferred.ShowSonarPoints=current.ShowSonarPoints;
        var ordered=chain.Where(f=>!ReferenceEquals(f,current)).ToList();
        int insertion=ordered.TakeWhile(f=>f is LidarQualityFilter).Count();
        if (current.SameGeometry(inferred) && Array.IndexOf(chain,current)==insertion) return false;
        ordered.Insert(insertion,inferred);
        _controller.PointFilters.ResetPlacement(ordered,keepFreshBackground:true);
        return true;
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
        var p=e.Point;
        // Régi lánc pillanatképéből érkező, még futó pontot eldobjuk.
        if (_disposed || !ReferenceEquals(e.FilterSnapshot,_controller.PointFilters.CurrentSnapshot)
            || !CanPublishHits || p.DistanceMillimeters <= 0 || !float.IsFinite(p.DistanceMillimeters)
            || !float.IsFinite(p.AngleDegrees)) return;
        float reference = 0;
        foreach(var filter in e.FilterSnapshot!)
            if (filter is LidarThresholdFilter threshold && threshold.GetActiveReference(p.AngleDegrees) is int r)
            { reference=r; break; }
        // A pipeline már ellenőrizte az ÖSSZES szűrőt a beállított sorrendben.
        // A játékhost nem ismétli meg sem a Threshold, sem a Window ellenőrzését.
        if (ReferenceEquals(e.FilterSnapshot,_controller.PointFilters.CurrentSnapshot))
            DeviationDetected?.Invoke(this,new LidarForegroundEventArgs(p,reference) { FilterSnapshot=e.FilterSnapshot });
    }

    public async ValueTask DisposeAsync()
    {
        lock (_gate) { if (_disposed) return; _disposed = true; }
        _controller.PointReceived -= OnRawPoint;
        _controller.FilteredPointReceived -= OnFilteredPoint;
        try { await Execute(LidarCommand.Disconnect).ConfigureAwait(false); }
        finally { _controller.PointFilters.SetFilters(_previousFilters); }
    }
}

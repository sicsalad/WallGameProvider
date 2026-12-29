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
    private readonly LidarFilterSweepBuffer _sonarSweeps=new(8192);
    private readonly List<LidarPoint> _sonarCurrent=[];
    private LidarPoint[] _sonarPrevious=[];
    internal (LidarPoint[] Previous,LidarPoint[] Current,List<LidarSonarLayer> Layers) CaptureCalibrationSonar()
    {
        var chain=_controller.PointFilters.CurrentSnapshot;
        LidarPoint[] previous,current;
        (LidarPoint[] Previous,LidarPoint[] Current)[] stages;
        lock(_gate)
        {
            previous=_sonarPrevious;current=_sonarCurrent.ToArray();
            stages=Enumerable.Range(0,chain.Length).Select(i=>_sonarSweeps.Read(chain,i)).ToArray();
        }
        return (previous,current,LidarWindow.BuildSonarLayers(chain,i=>stages[i],showLast:true));
    }
    private readonly ILidarPointFilter[] _previousFilters;
    private volatile bool _disposed;
    private volatile bool _calibrationSampling;
    private long _lastRawTick=-1;
    public bool HasRecentRawData { get { long tick=Interlocked.Read(ref _lastRawTick); return tick>=0 && Environment.TickCount64-tick<=750; } }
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

    private LidarGeometricThresholdFilter? FirstGeometric => GeometricThresholds.FirstOrDefault();
    private LidarGeometricThresholdFilter[] GeometricThresholds => _controller.PointFilters.CurrentSnapshot.OfType<LidarGeometricThresholdFilter>().ToArray();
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
                    || filter is LidarGeometricThresholdFilter { Status: LidarThresholdStatus.Collect }
                    || filter is LidarConverterFilter { Status: LidarConverterStatus.GetX1 or LidarConverterStatus.GetX2 or LidarConverterStatus.GetY1 or LidarConverterStatus.GetY2 })
                    return true;
            return false;
        }
    }
    public bool CanPublishHits => !_disposed && !IsLearning;
    public bool HasThreshold => FirstGeometric is not null || FirstThreshold is not null;
    /// <summary>A lánc utolsó bekapcsolt kalibrációja adja a végső vászonkoordinátát.</summary>
    public LidarCalibrationFilter? ActiveCalibration => _controller.PointFilters.CurrentSnapshot.OfType<LidarCalibrationFilter>().LastOrDefault(f=>f.Enabled);
    public bool HasCalibrationFilter => _controller.PointFilters.CurrentSnapshot.Any(f=>f is LidarCalibrationFilter);

    public void InstallCalibration(CalibrationMeasurement[] points,int width,int height,string displayId,int offsetX,int offsetY,int? displayOrientation=null,bool refreshAll=false)
    {
        var chain=_controller.PointFilters.CurrentSnapshot;
        var old = chain.OfType<LidarCalibrationFilter>().LastOrDefault();
        var filter = new LidarCalibrationFilter
        {
            Points=points, Enabled=true, ReferenceWidth=width, ReferenceHeight=height,
            DisplayId=displayId, ProjectionOffsetX=offsetX, ProjectionOffsetY=offsetY, DisplayOrientationDegrees=displayOrientation,
            SonarColor=old?.SonarColor, ShowSonarPoints=old is null ? true : old.ShowSonarPoints
        };
        filter.Validate();
        if (old is null) _controller.PointFilters.AddFilter(filter);
        else if(refreshAll)
        {
            _controller.PointFilters.SetFilters(chain.Select(f=>
            {
                if(ReferenceEquals(f,old)) return filter;
                if(f is not LidarCalibrationFilter previous) return f;
                var copy=(LidarCalibrationFilter)filter.Snapshot();
                copy.Enabled=false; copy.SonarColor=previous.SonarColor; copy.ShowSonarPoints=previous.ShowSonarPoints;
                return copy;
            }));
        }
        else _controller.PointFilters.ReplaceFilter(old,filter);
    }

    /// <summary>Az új kézi kalibráció egységes fizikai lánca. A régi profilról
    /// a host tranzakciós mentést készít; a tanult háttér nyers szögindexű.</summary>
    public ILidarPointFilter[] PrepareManualCalibration(LidarOrientationFilter placement,bool useQuality,bool useWindow)
    {
        var chain=_controller.PointFilters.CurrentSnapshot;
        var next=new List<ILidarPointFilter>();
        if (useQuality)
            next.Add(chain.OfType<LidarQualityFilter>().FirstOrDefault()?.Snapshot() ?? new LidarQualityFilter());
        if (chain.OfType<LidarOrientationFilter>().FirstOrDefault() is { } oldOrientation)
        {
            placement.SonarColor=oldOrientation.SonarColor;
            placement.ShowSonarPoints=oldOrientation.ShowSonarPoints;
        }
        next.Add(placement);
        var threshold=(LidarGeometricThresholdFilter?)chain.OfType<LidarGeometricThresholdFilter>().FirstOrDefault()?.Snapshot()
            ?? new LidarGeometricThresholdFilter { Margin=50, MinimumDistanceMm=0, ShowSonarBounds=true };
        threshold.SetStatus(LidarThresholdStatus.Empty);
        threshold.ShowSonarBounds=true;
        next.Add(threshold);
        if (useWindow)
        {
            var window=(LidarWindowFilter?)chain.OfType<LidarWindowFilter>().FirstOrDefault()?.Snapshot() ?? new LidarWindowFilter();
            window.MinimumX=window.MinimumY=LidarWindowFilter.MinimumLimit;
            window.MaximumX=window.MaximumY=LidarWindowFilter.MaximumLimit;
            window.ShowSonarBounds=true;
            next.Add(window);
        }
        var calibration=(LidarCalibrationFilter?)chain.OfType<LidarCalibrationFilter>().LastOrDefault()?.Snapshot()
            ?? new LidarCalibrationFilter();
        calibration.Enabled=false; calibration.Points=[];
        next.Add(calibration);
        return next.ToArray();
    }

    public bool IsOrientationAligned(IReadOnlyList<CalibrationMeasurement> points)
    {
        if(points.Count<4) return false;
        var xy=points.Take(4).Select(p=>
        {
            var (sin,cos)=Math.SinCos(p.Angle*Math.PI/180);
            return Orient(p.Distance*cos,p.Distance*sin);
        }).ToArray();
        double rx=xy[1].X-xy[0].X+xy[2].X-xy[3].X, ry=xy[1].Y-xy[0].Y+xy[2].Y-xy[3].Y;
        double dx=xy[3].X-xy[0].X+xy[2].X-xy[1].X, dy=xy[3].Y-xy[0].Y+xy[2].Y-xy[1].Y;
        // Az X jobbra, az Y lefelé mutasson; az enyhe fizikai ferdeséget
        // a pontos nyers homográfia kezeli, nem egy második elforgatás.
        return rx>Math.Abs(ry) && dy>Math.Abs(dx);
    }

    /// <summary>A végleges, teljes vászon inverz sarkai adják a Window fizikai határait,
    /// nem a régi/hozzávetőleges kerület. A Window hiánya teljesen megengedett.</summary>
    public void FitWindowsToCalibration()
    {
        var chain=_controller.PointFilters.CurrentSnapshot;
        var windows=chain.OfType<LidarWindowFilter>().ToArray();
        if (windows.Length==0) return;
        var calibration=ActiveCalibration ?? throw new InvalidOperationException("Nincs aktív kalibráció.");
        var corners=new[]{(0d,0d),((double)calibration.ReferenceWidth,0d),
            ((double)calibration.ReferenceWidth,(double)calibration.ReferenceHeight),(0d,(double)calibration.ReferenceHeight)};
        var physical=corners.Select(c=>
        {
            var raw=calibration.Inverse(c.Item1,c.Item2) ?? throw new InvalidOperationException("A kép fizikai határa nem számítható.");
            var (sin,cos)=Math.SinCos(raw.Angle*Math.PI/180);
            return Orient(raw.Distance*cos,raw.Distance*sin);
        }).ToArray();
        double minX=physical.Min(p=>p.X),maxX=physical.Max(p=>p.X),minY=physical.Min(p=>p.Y),maxY=physical.Max(p=>p.Y);
        const int padding=50;
        if (minX<LidarWindowFilter.MinimumLimit || maxX>LidarWindowFilter.MaximumLimit ||
            minY<LidarWindowFilter.MinimumLimit || maxY>LidarWindowFilter.MaximumLimit)
            throw new InvalidOperationException("A vetített kép kívül esik a Window ±12000 mm tartományán. Kapcsold ki a Window filtert.");
        _controller.PointFilters.SetFilters(chain.Select(f=>
        {
            if(f is not LidarWindowFilter old) return f;
            var w=(LidarWindowFilter)old.Snapshot();
            w.MinimumX=(int)Math.Max(LidarWindowFilter.MinimumLimit,Math.Floor(minX)-padding);
            w.MaximumX=(int)Math.Min(LidarWindowFilter.MaximumLimit,Math.Ceiling(maxX)+padding);
            w.MinimumY=(int)Math.Max(LidarWindowFilter.MinimumLimit,Math.Floor(minY)-padding);
            w.MaximumY=(int)Math.Min(LidarWindowFilter.MaximumLimit,Math.Ceiling(maxY)+padding);
            w.Validate();
            return w;
        }));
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
        get { var legacy=Thresholds; var geometric=GeometricThresholds;
            return legacy.Length+geometric.Length>0 && legacy.All(f=>f.Status==LidarThresholdStatus.Active && f.CoveredAngleCount>0)
                && geometric.All(f=>f.Status==LidarThresholdStatus.Active && f.CoveredAngleCount>0); }
    }
    public int MeasuredAngleCount => FirstGeometric?.MeasuredAngleCount ?? FirstThreshold?.MeasuredAngleCount ?? 0;
    public int CoveredAngleCount => FirstGeometric?.CoveredAngleCount ?? FirstThreshold?.CoveredAngleCount ?? 0;
    public int LearningAngleCount => FirstGeometric?.LearningAngleCount ?? FirstThreshold?.LearningAngleCount ?? 0;
    public float MinimumDistanceMm
    {
        get => FirstGeometric?.MinimumDistanceMm ?? FirstThreshold?.MinimumDistanceMm ?? 0;
        set { if(FirstGeometric is { } g) g.Edit(()=>g.MinimumDistanceMm=value); else if(FirstThreshold is { } f) f.Edit(()=>f.MinimumDistanceMm=value); }
    }
    public float DeviationThresholdMm
    {
        get => FirstGeometric?.Margin ?? FirstThreshold?.Margin ?? 0;
        set { if(FirstGeometric is { } g) g.Edit(()=>g.Margin=(int)Math.Clamp(Math.Round(value),0,12000)); else if(FirstThreshold is { } f) f.Edit(()=>f.Margin=(int)Math.Round(value)); }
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
    public void StartLearning(bool useObservedCoverage=false)
    {
        foreach(var geometric in GeometricThresholds) geometric.RestartLearning();
        foreach (var threshold in Thresholds)
            threshold.Edit(()=>
            {
                if (useObservedCoverage && !threshold.UseObservedCoverage)
                {
                    threshold.SetStatus(LidarThresholdStatus.Empty);
                    if (threshold.LearningMode==LidarThresholdLearningMode.Median)
                        threshold.LearningMode=LidarThresholdLearningMode.LowerPercentile;
                    threshold.UseObservedCoverage=true;
                    threshold.ShowSonarBounds=true;
                }
                threshold.RestartLearning();
            });
    }
    public void StopLearning()
    {
        foreach(var geometric in GeometricThresholds) if(geometric.Status==LidarThresholdStatus.Collect)
        { geometric.SetStatus(LidarThresholdStatus.Stable); if(geometric.CoveredAngleCount>0) geometric.SetStatus(LidarThresholdStatus.Active); }
        foreach (var threshold in Thresholds)
        {
            if (threshold.Status != LidarThresholdStatus.Collect) continue;
            threshold.SetStatus(LidarThresholdStatus.Stable);
            if (threshold.CoveredAngleCount > 0) threshold.SetStatus(LidarThresholdStatus.Active);
        }
    }
    public void PauseBackgroundLearning()
    {
        foreach(var geometric in GeometricThresholds) if(geometric.Status==LidarThresholdStatus.Collect) geometric.SetStatus(LidarThresholdStatus.Stable);
        foreach (var threshold in Thresholds)
            if (threshold.Status == LidarThresholdStatus.Collect) threshold.SetStatus(LidarThresholdStatus.Stable);
    }
    public void ClearLearnedDistances() { foreach(var g in GeometricThresholds) g.SetStatus(LidarThresholdStatus.Empty); foreach(var threshold in Thresholds) threshold.SetStatus(LidarThresholdStatus.Empty); }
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
    /// <summary>Install the perimeter-derived orientation and padded physical Window before fine calibration.
    /// The Threshold remains in raw sensor polar space: tracing the screen does not overwrite the learned wall.</summary>
    public (int Left,int Right,int Top,int Bottom,double Angle,bool Mirrored) ApplyBoundaryGeometry(CalibrationBoundary boundary)
    {
        var chain=_controller.PointFilters.CurrentSnapshot;
        var orientations=chain.OfType<LidarOrientationFilter>().ToArray();
        if(orientations.Length>1 || orientations is [{AutoFromCalibration:false}])
            throw new InvalidOperationException("Az automatikus kerületbejáráshoz egy automatikus Orientáció szűrő szükséges (vagy nincs még Orientáció).");
        var inferred=LidarOrientationFilter.Infer(boundary.Corners)
            ?? throw new InvalidOperationException("A kerületből nem számítható tájolás.");
        if(orientations.FirstOrDefault() is { } oldOrientation)
        {
            inferred.OffsetX=oldOrientation.OffsetX; inferred.OffsetY=oldOrientation.OffsetY;
            inferred.SonarColor=oldOrientation.SonarColor; inferred.ShowSonarPoints=oldOrientation.ShowSonarPoints;
        }
        // Use the fitted full-screen corners and every rough observation; avoid
        // making a projective extrapolation from deliberately imprecise points.
        var fitted=boundary.Corners.Select(p=>CalibrationBoundary.XY(p)).Select(p=>inferred.Transform(p.X,p.Y)).ToArray();
        var physical=fitted.Concat(boundary.Trace.Select(p=>CalibrationBoundary.XY(p)).Select(p=>inferred.Transform(p.X,p.Y))).ToArray();
        double minX=physical.Min(p=>p.X),maxX=physical.Max(p=>p.X),minY=physical.Min(p=>p.Y),maxY=physical.Max(p=>p.Y);
        if(new[]{minX,maxX,minY,maxY}.Any(v=>!double.IsFinite(v)) || minX>LidarWindowFilter.MaximumLimit ||
            maxX<LidarWindowFilter.MinimumLimit || minY>LidarWindowFilter.MaximumLimit || maxY<LidarWindowFilter.MinimumLimit)
            throw new InvalidOperationException("A számított kép nem ábrázolható a fizikai szűrő ±12000 mm tartományában.");
        int padding=(int)Math.Clamp(Math.Ceiling(Math.Max(maxX-minX,maxY-minY)*.10),250,1200);
        int left=(int)Math.Clamp(Math.Floor(minX)-padding,LidarWindowFilter.MinimumLimit,LidarWindowFilter.MaximumLimit);
        int right=(int)Math.Clamp(Math.Ceiling(maxX)+padding,LidarWindowFilter.MinimumLimit,LidarWindowFilter.MaximumLimit);
        int top=(int)Math.Clamp(Math.Floor(minY)-padding,LidarWindowFilter.MinimumLimit,LidarWindowFilter.MaximumLimit);
        int bottom=(int)Math.Clamp(Math.Ceiling(maxY)+padding,LidarWindowFilter.MinimumLimit,LidarWindowFilter.MaximumLimit);

        var next=new List<ILidarPointFilter>();
        next.AddRange(chain.OfType<LidarQualityFilter>());
        next.Add(inferred);
        next.AddRange(chain.Where(f=>f is LidarThresholdFilter or LidarGeometricThresholdFilter));
        // All Window filters work in the same oriented physical millimetre space,
        // before any Converter changes units. Preserve presentation settings.
        var windows=chain.OfType<LidarWindowFilter>().ToArray();
        if(windows.Length==0) windows=[new LidarWindowFilter()];
        foreach(var oldWindow in windows)
        {
            var window=(LidarWindowFilter)oldWindow.Snapshot();
            window.MinimumX=left; window.MaximumX=right; window.MinimumY=top; window.MaximumY=bottom;
            window.ShowSonarBounds=true; window.Validate();
            next.Add(window);
        }
        // The fitted physical edges are the new Converter reference measurements.
        // Keep configured output ranges (also reversed ranges); a subsequent Converter
        // is calibrated in the coordinate space produced by the preceding one.
        double x1=fitted.Min(p=>p.X),x2=fitted.Max(p=>p.X),y1=fitted.Min(p=>p.Y),y2=fitted.Max(p=>p.Y);
        foreach(var filter in chain.Where(f=>f is not (LidarQualityFilter or LidarOrientationFilter or LidarThresholdFilter or LidarGeometricThresholdFilter or LidarWindowFilter)))
        {
            if(filter is LidarConfiguredFilter configured)
            {
                var copy=configured.Snapshot();
                switch(copy)
                {
                    case LidarConverterFilter converter:
                        converter.SetStatus(LidarConverterStatus.Empty);
                        converter.LearnedX1=x1; converter.LearnedX2=x2;
                        converter.LearnedY1=y1; converter.LearnedY2=y2;
                        converter.SamplesX1.Enqueue(x1); converter.SamplesX2.Enqueue(x2);
                        converter.SamplesY1.Enqueue(y1); converter.SamplesY2.Enqueue(y2);
                        converter.CountX1=converter.CountX2=converter.CountY1=converter.CountY2=1;
                        converter.SetStatus(LidarConverterStatus.Active);
                        // Preserve axis direction for the next converter.
                        x1=Math.Min(converter.RefX1,converter.RefX2); x2=Math.Max(converter.RefX1,converter.RefX2);
                        y1=Math.Min(converter.RefY1,converter.RefY2); y2=Math.Max(converter.RefY1,converter.RefY2);
                        break;
                    case LidarCalibrationFilter calibration:
                        calibration.Enabled=false; calibration.Points=[]; calibration.DisplayId=null; calibration.DisplayOrientationDegrees=null; break;
                }
                next.Add(copy);
            }
            else next.Add(filter);
        }
        // All changes occur together while the wizard owns the input. No second hardware connection.
        _controller.PointFilters.SetFilters(next);
        return (left,right,top,bottom,inferred.AngleOffset,inferred.MirrorY);
    }
    public LidarPoint[] GetLatestPoints() { lock (_gate) return _points.Reverse().ToArray(); }
    private void OnRawPoint(object? sender, LidarPointEventArgs e)
    {
        lock (_gate)
        {
            if (_disposed) return;
            Interlocked.Exchange(ref _lastRawTick,Environment.TickCount64);
            if (_points.Count >= 1200) _points.Dequeue();
            _points.Enqueue(e.Point);
            if(_calibrationSampling)
            {
                bool newSweep=(e.Point.NewRevolution && _sonarCurrent.Count>0)||_sonarCurrent.Count>=8192;
                if(newSweep) { _sonarPrevious=_sonarCurrent.ToArray(); _sonarCurrent.Clear(); }
                _sonarSweeps.BeginPoint(_controller.PointFilters.CurrentSnapshot,newSweep);
                _sonarCurrent.Add(e.Point);
            }
        }
    }
    /// <summary>Kalibráció közben a ténylegesen bekapcsolt fizikai szűrők utáni
    /// minták és minden köztes szonárréteg. Az ötpontos leképezés nyers koordinátát használ.</summary>
    public void SetCalibrationSampling(bool enabled)
    {
        if(_calibrationSampling==enabled) return;
        _calibrationSampling=enabled;
        if(enabled) _controller.PointFilters.StagePointReceived+=OnCalibrationStage;
        else
        {
            _controller.PointFilters.StagePointReceived-=OnCalibrationStage;
            lock(_gate) { _sonarSweeps.Clear();_sonarCurrent.Clear();_sonarPrevious=[]; }
        }
    }
    private void OnCalibrationStage(ILidarPointFilter[] snapshot,int index,LidarPoint point)
    {
        if(!_calibrationSampling) return;
        lock(_gate)
            if(ReferenceEquals(snapshot,_controller.PointFilters.CurrentSnapshot)) _sonarSweeps.Append(snapshot,index,point);
        if(snapshot[index] is not (LidarThresholdFilter or LidarGeometricThresholdFilter or LidarWindowFilter)) return;
        for(int i=index+1;i<snapshot.Length;i++) if(snapshot[i] is LidarThresholdFilter or LidarGeometricThresholdFilter or LidarWindowFilter) return;
        if(!snapshot.Any(f=>f is LidarThresholdFilter or LidarGeometricThresholdFilter)) return;
        PublishForeground(new LidarPointEventArgs(point){FilterSnapshot=snapshot});
    }
    private void OnFilteredPoint(object? sender, LidarPointEventArgs e)
    {
        if(_calibrationSampling) return;
        PublishForeground(e);
    }
    private void PublishForeground(LidarPointEventArgs e)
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
        SetCalibrationSampling(false);
        _controller.PointReceived -= OnRawPoint;
        _controller.FilteredPointReceived -= OnFilteredPoint;
        try { await Execute(LidarCommand.Disconnect).ConfigureAwait(false); }
        finally { _controller.PointFilters.SetFilters(_previousFilters); }
    }
}

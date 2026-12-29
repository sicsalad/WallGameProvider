using System.IO;
using System.Text.Json;

namespace EasyWall.GameHost;

public sealed record CalibrationTarget(int Number, string Label, double X, double Y, bool Done);
public enum CalibrationStage { Inactive, Background, BackgroundFailed, BoundaryCountdown, BoundaryCollecting, BoundaryReady, BoundaryReview, BoundaryFailed, RefineBackground, RefineBackgroundFailed, RefineClear, Countdown, Collecting, PointReady, Review, InitialClear, ReviewClear, RawReview, QualityReview, OrientationReview, ThresholdReview, WindowReview, RefinedThresholdReview }
public sealed record CalibrationSnapshot(bool Completed, string Description, IReadOnlyList<CalibrationTarget> Points,
    CalibrationStage Stage, int SecondsRemaining, int SampleCount, int TotalSamples, int RequiredSamples,
    bool CanAccept, double? CenterErrorPixels, double? MaxErrorPixels, string? MappingMode, IReadOnlyList<CalibrationMeasurement> Recorded, IReadOnlyList<double>? ErrorsPixels, bool IsPaused = false)
{
    public bool IsBoundary => Stage is CalibrationStage.BoundaryCountdown or CalibrationStage.BoundaryCollecting
        or CalibrationStage.BoundaryReady or CalibrationStage.BoundaryReview or CalibrationStage.BoundaryFailed
        or CalibrationStage.RefineBackground or CalibrationStage.RefineBackgroundFailed or CalibrationStage.RefineClear;
    public bool IsFilterReview => Stage is CalibrationStage.RawReview or CalibrationStage.QualityReview or CalibrationStage.OrientationReview or CalibrationStage.ThresholdReview or CalibrationStage.WindowReview or CalibrationStage.RefinedThresholdReview;
    public bool CanConfirm => !IsPaused && (IsFilterReview || (Stage is CalibrationStage.Collecting or CalibrationStage.PointReady) && SampleCount>0
        || Stage == CalibrationStage.BoundaryReady && SampleCount>=1);
    public bool Touching => !IsPaused && (Stage is CalibrationStage.Collecting or CalibrationStage.BoundaryCollecting) && SampleCount>0;
    public bool Ready => !IsPaused && (Stage is CalibrationStage.PointReady or CalibrationStage.BoundaryReady);
}
public sealed record CalibrationProfile(string LidarSerial, string DisplayId, DateTimeOffset SavedAt, CalibrationMeasurement[] Points, float?[]? LearnedDistances = null, int ProjectionWidth = 0, int ProjectionHeight = 0,
    float LeftLimit = -6000, float RightLimit = 6000, float TopLimit = 6000, float BottomLimit = -6000,
    bool UseDisplayScaling = true, float MinimumDistanceMm = 150, float DeviationThresholdMm = 40, int RotationDegrees = 0, bool MirrorX = false, bool MirrorY = false, string? LidarConfigJson = null, int? ProjectionOffsetX = null, int? ProjectionOffsetY = null, string? Name = null, int RequiredSamples = 20, int SampleWidthMm = 100, int SampleHeightMm = 100, bool CalibrationFilterManaged = false);

/// <summary>Az ötpontos, időzített kalibráció állapotgépe. A mérőszál és az UI
/// ugyanazt a zárat használja; a valódi gépidő helyett tesztidő is megadható.
/// A háttér tényleges tanulását a GameHostLidarSource végzi.</summary>
public sealed class CalibrationSession
{
    private static readonly (string Label, double X, double Y)[] DefaultTargets =
    [
        ("Bal felső", .07, .07), ("Jobb felső", .93, .07),
        ("Jobb alsó", .93, .93), ("Bal alsó", .07, .93), ("Közép", .5, .5)
    ];
    private static readonly (string Label,double X,double Y)[] BoundaryTargets =
    [
        ("Kezdőpont · bal felső",.03,.03),("Felső él közepe",.5,.03),("Jobb felső",.97,.03),
        ("Jobb él közepe",.97,.5),("Jobb alsó",.97,.97),("Alsó él közepe",.5,.97),
        ("Bal alsó",.03,.97),("Bal él közepe",.03,.5),("Vissza a kezdőponthoz",.03,.03)
    ];
    private readonly object _gate = new();
    private readonly List<CalibrationMeasurement> _completed = [];
    private (string Label, double X, double Y)[] _targets = DefaultTargets;
    private (string Label,double X,double Y)[] _boundaryTargets=BoundaryTargets;
    private readonly List<CalibrationMeasurement> _boundary=[];
    private bool _traceBoundary, _verifyQuiet, _stepwise, _useQuality, _useWindow;
    private ProjectionCalibration? _reviewModel;
    private PixelRect _visibleLocal;
    private CalibrationMeasurement? _boundarySample;
    private int _boundaryReceived;
    private bool _quietInputAvailable=true;
    private static readonly TimeSpan InitialQuiet=TimeSpan.FromSeconds(2);
    private static readonly TimeSpan TouchRelease=TimeSpan.FromMilliseconds(350);
    private TimeSpan QuietDuration => _stage==CalibrationStage.RefineClear || _boundary.Count==0 ? InitialQuiet : TouchRelease;
    private string? _boundaryError;
    private CalibrationBoundary? _boundaryResult;
    public CalibrationBoundary? Boundary { get { lock(_gate) return _boundaryResult; } }
    private bool IsBoundaryStage => _stage is CalibrationStage.BoundaryCountdown or CalibrationStage.BoundaryCollecting
        or CalibrationStage.BoundaryReady or CalibrationStage.BoundaryReview or CalibrationStage.BoundaryFailed
        or CalibrationStage.RefineBackground or CalibrationStage.RefineBackgroundFailed or CalibrationStage.RefineClear;
    private CalibrationSampleCluster _cluster = new(100, 100);
    private CalibrationStage _stage;
    private int _width, _height, _requiredSamples = 20, _sampleWidth = 100, _sampleHeight = 100;
    private DateTimeOffset _deadline;
    private string? _backgroundError;
    private bool _paused;
    public bool Paused { get { lock (_gate) return _paused; } }
    public bool Active { get { lock (_gate) return _stage != CalibrationStage.Inactive; } }
    public CalibrationStage Stage { get { lock (_gate) return _stage; } }

    public void Begin(int width, int height, PixelRect? visibleLocal = null, int requiredSamples = 20,
        int sampleWidthMm = 100, int sampleHeightMm = 100, DateTimeOffset? now = null, bool traceBoundary=false, bool verifyQuiet=false, bool stepwise=false, bool useQuality=false, bool useWindow=false)
    {
        if (width <= 0 || height <= 0 || requiredSamples is < 1 or > 1000
            || sampleWidthMm is < 1 or > 12000 || sampleHeightMm is < 1 or > 12000)
            throw new ArgumentOutOfRangeException(nameof(width), "Érvénytelen vászon, mintaszám vagy mintaterület.");
        var r = visibleLocal ?? new PixelRect(0, 0, width, height);
        if (r.Width <= 0 || r.Height <= 0 || r.X < 0 || r.Y < 0 || (long)r.X+r.Width > width || (long)r.Y+r.Height > height)
            throw new ArgumentOutOfRangeException(nameof(visibleLocal));
        lock (_gate)
        {
            _width = width; _height = height; _requiredSamples = requiredSamples;
            _traceBoundary=traceBoundary; _verifyQuiet=verifyQuiet; _stepwise=stepwise;_useQuality=useQuality;_useWindow=useWindow; _visibleLocal=r;
            _boundaryTargets=BoundaryTargets.Select(t=>(t.Label,(r.X+t.X*r.Width)/width,(r.Y+t.Y*r.Height)/height)).ToArray();
            _sampleWidth = sampleWidthMm; _sampleHeight = sampleHeightMm;
            // A célok a kijelzőn ténylegesen látható metszetbe kerülnek, a teljes vászon koordinátáiban.
            _targets = DefaultTargets.Select(t => (t.Label, (r.X+t.X*r.Width)/width, (r.Y+t.Y*r.Height)/height)).ToArray();
            _paused=false;
            StartBackgroundLocked(now ?? DateTimeOffset.UtcNow);
            if(_stepwise) _stage=CalibrationStage.RawReview;
        }
    }

    private void StartBackgroundLocked(DateTimeOffset now)
    {
        _completed.Clear(); _reviewModel=null; _boundary.Clear(); _boundaryResult=null; _boundaryError=null; _boundarySample=null; _boundaryReceived=0; _cluster = new(_sampleWidth, _sampleHeight);
        _stage = CalibrationStage.Background; _deadline = now.AddSeconds(10); _backgroundError = null;
    }
    public bool BackgroundElapsed(DateTimeOffset? now = null)
    { lock (_gate) return !_paused && (_stage is CalibrationStage.Background or CalibrationStage.RefineBackground) && (now ?? DateTimeOffset.UtcNow) >= _deadline; }

    public void FinishBackground(bool success, string? error = null, DateTimeOffset? now = null)
    {
        lock (_gate)
        {
            if (_paused || _stage is not (CalibrationStage.Background or CalibrationStage.RefineBackground)) return;
            bool refining=_stage==CalibrationStage.RefineBackground;
            var time=now??DateTimeOffset.UtcNow;
            if(success)
            {
                if(_stepwise) _stage=refining?CalibrationStage.RefinedThresholdReview:CalibrationStage.ThresholdReview;
                else if(refining) StartRefineClearLocked(time);
                else StartAfterBackgroundLocked(time);
            }
            else { _stage=refining?CalibrationStage.RefineBackgroundFailed:CalibrationStage.BackgroundFailed; _backgroundError=error; }
        }
    }

    private void StartAfterBackgroundLocked(DateTimeOffset now)
    {
        if(_traceBoundary) { _boundary.Clear(); _boundaryResult=null; _boundaryError=null; StartBoundaryPointLocked(now); }
        else if (_verifyQuiet) StartQuietLocked(CalibrationStage.InitialClear,now);
        else StartPointLocked(now);
    }
    private void StartQuietLocked(CalibrationStage stage,DateTimeOffset now)
    {
        _stage=stage; _deadline=now+InitialQuiet; _boundaryReceived=0; _quietInputAvailable=true;
    }
    private void StartBoundaryPointLocked(DateTimeOffset now)
    {
        _boundarySample=null; _boundaryReceived=0; _quietInputAvailable=true;
        _stage=CalibrationStage.BoundaryCountdown; _deadline=now+QuietDuration;
    }
    public void CompleteBoundary(bool success,string? error=null,DateTimeOffset? now=null)
    {
        lock(_gate)
        {
            if(_paused||_stage!=CalibrationStage.BoundaryReview) return;
            if(success) StartRefineBackgroundLocked(now??DateTimeOffset.UtcNow);
            else { _stage=CalibrationStage.BoundaryFailed; _boundaryError=error; _boundaryResult=null; }
        }
    }

    private void StartRefineBackgroundLocked(DateTimeOffset now)
    {
        _stage=CalibrationStage.RefineBackground; _deadline=now.AddSeconds(10); _backgroundError=null;
        _boundarySample=null; _boundaryReceived=0;
    }
    private void StartRefineClearLocked(DateTimeOffset now)
    {
        _stage=CalibrationStage.RefineClear; _deadline=now+InitialQuiet;
        _boundaryReceived=0; _quietInputAvailable=true;
    }

    private void StartPointLocked(DateTimeOffset now)
    {
        _cluster = new(_sampleWidth, _sampleHeight);
        _stage = CalibrationStage.Countdown; _deadline = now.AddSeconds(10);
    }

    /// <summary>A visszaszámlálás után nyitjuk meg a mintavételt; cél elérésekor
    /// rövid sárga visszajelzést követően magától lép a következő pontra.</summary>
    public void Advance(DateTimeOffset? now = null, bool backgroundInputAvailable=true)
    {
        lock (_gate)
        {
            if (_paused) return;
            var time = now ?? DateTimeOffset.UtcNow;
            if (_stage == CalibrationStage.Countdown && time >= _deadline) _stage = CalibrationStage.Collecting;
            else if (_stage is CalibrationStage.InitialClear or CalibrationStage.ReviewClear)
            {
                if (!backgroundInputAvailable)
                { _quietInputAvailable=false; _deadline=time+InitialQuiet; }
                else
                {
                    if (!_quietInputAvailable) { _quietInputAvailable=true; _deadline=time+InitialQuiet; }
                    if (time>=_deadline)
                    {
                        if (_stage==CalibrationStage.InitialClear) StartPointLocked(time);
                        else _stage=CalibrationStage.Review;
                    }
                }
            }
            else if (_verifyQuiet && _stage==CalibrationStage.Review && _reviewModel is not null && !backgroundInputAvailable)
                StartQuietLocked(CalibrationStage.ReviewClear,time);
            else if (_stage == CalibrationStage.PointReady && time >= _deadline) ConfirmLocked(time);
            else if (_stage is CalibrationStage.BoundaryCountdown or CalibrationStage.RefineClear)
            {
                // A silent/disconnected input is not proof of an empty, actively scanned wall.
                if(!backgroundInputAvailable)
                { _quietInputAvailable=false; _deadline=time+QuietDuration; }
                else
                {
                    if(!_quietInputAvailable) { _quietInputAvailable=true; _deadline=time+QuietDuration; }
                    if(time>=_deadline)
                    {
                        if(_stage==CalibrationStage.RefineClear) StartPointLocked(time);
                        else if(_boundary.Count==_boundaryTargets.Length)
                        {
                            _boundaryResult=CalibrationBoundary.TryCreate(_boundary,new CalibrationBoundaryRect(_visibleLocal.X,_visibleLocal.Y,_visibleLocal.Width,_visibleLocal.Height));
                            _stage=_boundaryResult is null?CalibrationStage.BoundaryFailed:CalibrationStage.BoundaryReview;
                            _boundaryError=_boundaryResult is null?"Mind a kilenc pont rögzítve, de a tájolás nem számítható (elfajult geometria). Járd körbe újra.":null;
                        }
                        else { _stage=CalibrationStage.BoundaryCollecting; _boundaryReceived=0; }
                    }
                }
            }
            else if (_stage==CalibrationStage.BoundaryReady && time>=_deadline) ConfirmLocked(time);
        }
    }

    public void Observe(float angleDegrees, float distanceMillimeters, DateTimeOffset? now = null)
    {
        if (!float.IsFinite(angleDegrees) || !float.IsFinite(distanceMillimeters) || distanceMillimeters <= 0) return;
        lock (_gate)
        {
            if (_paused) return;
            var time=now??DateTimeOffset.UtcNow;
            if (_stage==CalibrationStage.InitialClear)
            { _boundaryReceived++; _deadline=time+InitialQuiet; return; }
            if (_verifyQuiet && (_stage is CalibrationStage.ReviewClear or CalibrationStage.Review) && _reviewModel is { } review)
            {
                // A végleges háttérteszt csak a fizikailag vetített képbe eső pontokat számolja,
                // ugyanúgy, ahogy a játék kalibrációs szűrője.
                if (review.Transform(angleDegrees,distanceMillimeters) is { } screen &&
                    screen.X>=0 && screen.X<_width && screen.Y>=0 && screen.Y<_height)
                {
                    if (_stage==CalibrationStage.Review) StartQuietLocked(CalibrationStage.ReviewClear,time);
                    _boundaryReceived++; _deadline=time+InitialQuiet;
                }
                return;
            }
            if(_stage is CalibrationStage.BoundaryCountdown or CalibrationStage.RefineClear)
            {
                // Every foreground point resets the empty-wall timer, even if it is far away.
                _boundaryReceived++; _deadline=time+QuietDuration;
                return;
            }
            if(_stage==CalibrationStage.BoundaryCollecting)
            {
                // This is a rough perimeter, not the precise five-point calibration.
                // Any valid foreground measurement constitutes the next touch.
                _boundaryReceived++;
                var marker=_boundaryTargets[_boundary.Count];
                _boundarySample=new CalibrationMeasurement(_boundary.Count+1,marker.X*_width,marker.Y*_height,angleDegrees,distanceMillimeters,1);
                _stage=CalibrationStage.BoundaryReady; _deadline=time.AddMilliseconds(200);
                return;
            }
            if(_stage!=CalibrationStage.Collecting) return;
            var radians=angleDegrees*Math.PI/180d;
            double x=distanceMillimeters*Math.Cos(radians),y=distanceMillimeters*Math.Sin(radians);
            _cluster.Add(x,y);
            if (_cluster.BestCount >= _requiredSamples)
            { _stage = CalibrationStage.PointReady; _deadline = (now ?? DateTimeOffset.UtcNow).AddMilliseconds(350); }
        }
    }

    private string QuietDescription(int seconds)
    {
        string prefix=_stage==CalibrationStage.RefineClear?"3. Újratanult háttér ellenőrzése":
            _boundary.Count==0?"2. Háttér ellenőrzése a kerületbejárás előtt – ne érj a falhoz":
            _boundary.Count==_boundaryTargets.Length?"Mind a 9 pont megvan – vedd el a kezed":
            $"2. Kerületbejárás – {_boundary.Count+1}/9. pont, vedd el a kezed az előző ponttól";
        return prefix+(_quietInputAvailable?$" · {_boundaryReceived} Threshold utáni pont az ellenőrzés alatt; még {seconds} mp tiszta háttér szükséges.":" · Nincs aktív háttér vagy friss nyers LiDAR-mérés.");
    }
    
    /// <summary>A kerületnél már egyetlen érvényes szűrt minta rögzíthető.</summary>
    public bool ConfirmPoint(DateTimeOffset? now = null)
    { lock (_gate) return ConfirmLocked(now ?? DateTimeOffset.UtcNow); }
    private bool ConfirmLocked(DateTimeOffset now)
    {
        if (_paused) return false;
        switch(_stage)
        {
            case CalibrationStage.RawReview: _stage=_useQuality?CalibrationStage.QualityReview:CalibrationStage.OrientationReview;return true;
            case CalibrationStage.QualityReview: _stage=CalibrationStage.OrientationReview;return true;
            case CalibrationStage.OrientationReview: StartBackgroundLocked(now);return true;
            case CalibrationStage.ThresholdReview:
                if(_traceBoundary) StartAfterBackgroundLocked(now);
                else if(_useWindow) _stage=CalibrationStage.WindowReview;
                else StartAfterBackgroundLocked(now);
                return true;
            case CalibrationStage.RefinedThresholdReview:
                if(_useWindow) _stage=CalibrationStage.WindowReview;
                else StartRefineClearLocked(now);
                return true;
            case CalibrationStage.WindowReview:
                if(_traceBoundary) StartRefineClearLocked(now);
                else StartAfterBackgroundLocked(now);
                return true;
        }
        if(_stage==CalibrationStage.BoundaryReady)
        {
            if(_boundarySample is not { } sample || _boundary.Count>=_boundaryTargets.Length) return false;
            _boundary.Add(sample);
            StartBoundaryPointLocked(now);
            return true;
        }
        if (_stage is not (CalibrationStage.Collecting or CalibrationStage.PointReady)
            || _cluster.Average is not { } p || _completed.Count >= _targets.Length) return false;
        var target = _targets[_completed.Count];
        _completed.Add(new CalibrationMeasurement(_completed.Count+1, target.X*_width, target.Y*_height,
            (float)((Math.Atan2(p.Y,p.X)*180/Math.PI+360)%360),
            (float)Math.Sqrt(p.X*p.X+p.Y*p.Y), _cluster.BestCount));
        if (_completed.Count == _targets.Length)
        {
            _reviewModel=ProjectionCalibration.TryCreate(_completed);
            if (_verifyQuiet && _reviewModel?.IsAccurate(_completed,_width,_height)==true)
                StartQuietLocked(CalibrationStage.ReviewClear,now);
            else { _stage=CalibrationStage.Review; _reviewModel=null; }
        }
        else StartPointLocked(now);
        return true;
    }

    /// <summary>Újra: ugyanaz a lépés nulláról, újabb tíz másodperces visszaszámlálással.</summary>
    public void Retry(DateTimeOffset? now = null)
    {
        lock (_gate)
        {
            if (_paused) return;
            var time = now ?? DateTimeOffset.UtcNow;
            if (_stage is CalibrationStage.Background or CalibrationStage.BackgroundFailed or CalibrationStage.ThresholdReview) StartBackgroundLocked(time);
            else if (_stage is CalibrationStage.RefineBackground or CalibrationStage.RefineBackgroundFailed or CalibrationStage.RefinedThresholdReview) StartRefineBackgroundLocked(time);
            else if (_stage==CalibrationStage.RefineClear) StartRefineClearLocked(time);
            else if (_stage is CalibrationStage.InitialClear or CalibrationStage.ReviewClear) StartQuietLocked(_stage,time);
            else if (IsBoundaryStage) { _boundary.Clear(); _boundaryResult=null; _boundaryError=null; StartBoundaryPointLocked(time); }
            else if (_stage is CalibrationStage.Countdown or CalibrationStage.Collecting or CalibrationStage.PointReady) StartPointLocked(time);
        }
    }

    /// <summary>Vissza: eldobjuk az aktuális és az előző pont eredményét, újramérjük
    /// az előzőt. Az első ponttól a háttérhez, a háttértől a megszakításhoz lépünk.</summary>
    public void Back(DateTimeOffset? now = null)
    {
        lock (_gate)
        {
            if (_paused) return;
            var time = now ?? DateTimeOffset.UtcNow;
            if(_stepwise)
            {
                switch(_stage)
                {
                    case CalibrationStage.RawReview: CancelLocked();return;
                    case CalibrationStage.QualityReview: _stage=CalibrationStage.RawReview;return;
                    case CalibrationStage.OrientationReview: _stage=_useQuality?CalibrationStage.QualityReview:CalibrationStage.RawReview;return;
                    case CalibrationStage.Background:
                    case CalibrationStage.BackgroundFailed: _stage=CalibrationStage.OrientationReview;return;
                    case CalibrationStage.ThresholdReview: StartBackgroundLocked(time);return;
                    case CalibrationStage.RefinedThresholdReview: StartRefineBackgroundLocked(time);return;
                    case CalibrationStage.WindowReview: _stage=_traceBoundary?CalibrationStage.RefinedThresholdReview:CalibrationStage.ThresholdReview;return;
                    case CalibrationStage.InitialClear:
                    case CalibrationStage.Countdown:
                    case CalibrationStage.Collecting:
                    case CalibrationStage.PointReady:
                    case CalibrationStage.RefineClear:
                        if(_completed.Count==0)
                        { _stage=_useWindow?CalibrationStage.WindowReview:_traceBoundary?CalibrationStage.RefinedThresholdReview:CalibrationStage.ThresholdReview;return; }
                        break;
                }
            }
            if (_stage is CalibrationStage.Background or CalibrationStage.BackgroundFailed) { CancelLocked(); return; }
            if (_stage == CalibrationStage.Inactive) return;
            if (IsBoundaryStage) { StartBackgroundLocked(time); return; }
            if (_completed.Count == 0) StartBackgroundLocked(time);
            else { _completed.RemoveAt(_completed.Count-1); StartPointLocked(time); }
        }
    }

    /// <summary>A pontgyűjtés és az automatikus továbblépés szünetel, a hardver mérhet tovább.</summary>
    public bool Pause()
    {
        lock (_gate)
        {
            if (_stage==CalibrationStage.Inactive || _paused) return false;
            _paused=true; return true;
        }
    }

    /// <summary>Folytatáskor az aktuális, félbemért pont mintáit eldobjuk, hogy különböző
    /// szűrőbeállítások mintái ne keveredjenek. A már rögzített pontok megmaradnak.</summary>
    public void Resume(bool useExistingBackground=false, DateTimeOffset? now=null)
    {
        lock (_gate)
        {
            if (!_paused) return;
            _paused=false;
            var time=now ?? DateTimeOffset.UtcNow;
            if (_stage is CalibrationStage.Background or CalibrationStage.BackgroundFailed)
            {
                if (useExistingBackground) {if(_stepwise) _stage=CalibrationStage.ThresholdReview;else StartAfterBackgroundLocked(time);}
                else StartBackgroundLocked(time);
            }
            else if (_stage is CalibrationStage.RefineBackground or CalibrationStage.RefineBackgroundFailed)
            {
                if(useExistingBackground) {if(_stepwise) _stage=CalibrationStage.RefinedThresholdReview;else StartRefineClearLocked(time);}
                else StartRefineBackgroundLocked(time);
            }
            else if(_stage==CalibrationStage.RefineClear) StartRefineClearLocked(time);
            else if (_stage is CalibrationStage.InitialClear or CalibrationStage.ReviewClear) StartQuietLocked(_stage,time);
            else if (_stage==CalibrationStage.Review && _verifyQuiet && _reviewModel is not null)
                StartQuietLocked(CalibrationStage.ReviewClear,time);
            else if (_stage is CalibrationStage.BoundaryCountdown or CalibrationStage.BoundaryCollecting or CalibrationStage.BoundaryReady)
                StartBoundaryPointLocked(time);
            else if (_stage is CalibrationStage.Countdown or CalibrationStage.Collecting or CalibrationStage.PointReady)
                StartPointLocked(time);
        }
    }

    public void Cancel() { lock (_gate) CancelLocked(); }
    private void CancelLocked() { _paused=false; _stage = CalibrationStage.Inactive; _cluster = new(_sampleWidth, _sampleHeight); _completed.Clear(); _reviewModel=null; _boundary.Clear(); _boundaryResult=null; }

    public CalibrationSnapshot Snapshot(DateTimeOffset? now = null)
    {
        lock (_gate)
        {
            var completed = _stage is CalibrationStage.Review or CalibrationStage.ReviewClear;
            var targets=IsBoundaryStage?_boundaryTargets:_targets;
            var recorded=IsBoundaryStage?_boundary:_completed;
            var points = targets.Select((t,i) => new CalibrationTarget(i+1,t.Label,t.X,t.Y,i<recorded.Count)).ToArray();
            var seconds = _stage is CalibrationStage.Background or CalibrationStage.Countdown or CalibrationStage.BoundaryCountdown or CalibrationStage.RefineBackground or CalibrationStage.RefineClear or CalibrationStage.InitialClear or CalibrationStage.ReviewClear
                ? Math.Max(0,(int)Math.Ceiling((_deadline-(now ?? DateTimeOffset.UtcNow)).TotalSeconds)) : 0;
            var model = completed ? ProjectionCalibration.TryCreate(_completed) : null;
            var errors=model is null ? null : _completed.Select(p=>
            {
                var mapped=model.Transform(p.Angle,p.Distance)!.Value;
                return Math.Sqrt(Math.Pow(mapped.X-p.ScreenX,2)+Math.Pow(mapped.Y-p.ScreenY,2));
            }).ToArray();
            double? centerError=errors is { Length:5 } ? errors[4] : null;
            double? maxError=errors?.Max();
            bool accurate=model?.IsAccurate(_completed,_width,_height)==true;
            string description = _stage switch
            {
                CalibrationStage.RawReview => "Nyers LiDAR-mérés: ellenőrizd a teljes mérési tartományt, majd Tovább.",
                CalibrationStage.QualityReview => "Quality: ellenőrizd a minőségszűrő után megmaradó pontokat, majd Tovább.",
                CalibrationStage.OrientationReview => "Tájolás: ellenőrizd, hogy a pontok helyes X/Y irányban jelennek meg, majd Tovább.",
                CalibrationStage.ThresholdReview or CalibrationStage.RefinedThresholdReview => "Geometriai Threshold: ellenőrizd az üres hátteret és érintéseket a közeli és távoli széleken. Margin állítható. Tovább csak jóváhagyásra.",
                CalibrationStage.WindowReview => "Window: ellenőrizd a pontokat. A keret most tág, a pontos képhatár az öt célpontból számítódik. Tovább csak jóváhagyásra.",
                CalibrationStage.Background => $"Háttértanulás – {seconds} mp. Ne érj a falhoz!",
                CalibrationStage.InitialClear => $"Üres játéktér ellenőrzése: {_boundaryReceived} találat; még {seconds} mp tiszta mérés szükséges.",
                CalibrationStage.ReviewClear => $"Vedd el a kezed! Végső háttérellenőrzés: {_boundaryReceived} képen belüli találat; még {seconds} mp tiszta mérés szükséges.",
                CalibrationStage.BackgroundFailed => "Háttértanulás sikertelen: "+_backgroundError,
                CalibrationStage.BoundaryCountdown or CalibrationStage.RefineClear => QuietDescription(seconds),
                CalibrationStage.BoundaryCollecting => $"2. Kerületbejárás – {_boundary.Count+1}/9. pont. Érintsd meg a jelölést! Bármely érvényes Threshold utáni pont elfogadható.",
                CalibrationStage.RefineBackground => $"3. Háttér újratanulása az új tájolással – {seconds} mp. Ne érj a falhoz!",
                CalibrationStage.RefineBackgroundFailed => "Újratanulás sikertelen: "+_backgroundError,
                CalibrationStage.BoundaryReady => $"2. Kerületbejárás – {_boundary.Count+1}/9. pont rögzítve.",
                CalibrationStage.BoundaryReview => "Kerület ellenőrizve. Tájolás és fizikai határ számítása…",
                CalibrationStage.BoundaryFailed => "Kerületbejárás sikertelen: "+_boundaryError,
                CalibrationStage.Countdown => $"Precíz kalibráció – {_completed.Count+1}/5. célpont – {seconds} mp.",
                CalibrationStage.Collecting => $"{_completed.Count+1}/5. pont – érintsd meg a célpontot! {_cluster.BestCount}/{_requiredSamples} jó minta ({_cluster.TotalCount} összes).",
                CalibrationStage.PointReady => $"{_completed.Count+1}/5. pont – elegendő minta, következő pont...",
                CalibrationStage.Review when model is null => "Az öt pontból nem számítható érvényes leképezés. Lépj vissza és mérd újra, vagy szakítsd meg.",
                CalibrationStage.Review => $"Az öt pont kész – {model.Mode}. Középponti eltérés: {centerError:0.0} px; legnagyobb eltérés: {maxError:0.0} px." +
                    (accurate ? " Elfogadható." : $" Sikertelen! Határ: {ProjectionCalibration.MaximumAllowedError(_width,_height):0.0} px. Mérd újra a pontokat."),
                _ => "Nincs aktív kalibrálás."
            };
            if (_paused) description="Kalibrálás szünetel – a LiDAR szűrői szerkeszthetők. Folytatáskor az aktuális pont újraindul.";
            return new CalibrationSnapshot(completed,description,points,_stage,seconds,
                IsBoundaryStage?(_boundarySample is null?0:1):_cluster.BestCount,IsBoundaryStage?_boundaryReceived:_cluster.TotalCount,
                IsBoundaryStage?1:_requiredSamples,accurate && _stage==CalibrationStage.Review && !_paused,centerError,maxError,model?.Mode,recorded.ToArray(),errors,_paused);
        }
    }
    private static string DisplayKey(string displayId)
    {
        var bytes = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(displayId));
        return Convert.ToHexString(bytes.AsSpan(0, 12));
    }
    public static CalibrationProfile? Load(string serial, string displayId)
    {
        if (string.IsNullOrWhiteSpace(serial) || string.IsNullOrWhiteSpace(displayId)) return null;
        var safe = string.Concat(serial.Where(char.IsLetterOrDigit));
        var folder = Path.Combine(EasyWallPaths.DataRoot, "GameHost", "Calibrations");
        var path = Path.Combine(folder, safe + "_" + DisplayKey(displayId) + ".json");
        if (!File.Exists(path))
        {
            // Backward compatibility: legacy calibration was saved once per LiDAR.
            path = Path.Combine(folder, safe + ".json");
            if (!File.Exists(path)) return null;
        }
        CalibrationProfile? profile;
        try { profile = JsonSerializer.Deserialize<CalibrationProfile>(File.ReadAllText(path)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        { return null; }
        if (profile is null || profile.LidarSerial != serial || profile.DisplayId != displayId
            || profile.Points is not { Length: 5 }) return null;
        var model = ProjectionCalibration.TryCreate(profile.Points);
        if (model is null) return null;
        return profile;
    }
    /// <summary>A konkrét, korábban kiválasztott kalibrációs fájl friss beolvasása.
    /// A mentés és visszatöltés nem használja a legördülő lista elavult példányát.</summary>
    public static CalibrationProfile ReadSaved(string path,string serial,string displayId)
    {
        var profile=JsonSerializer.Deserialize<CalibrationProfile>(File.ReadAllText(path))
            ?? throw new InvalidDataException("Üres kalibráció.");
        if (!string.Equals(profile.LidarSerial,serial,StringComparison.OrdinalIgnoreCase) || profile.DisplayId!=displayId
            || profile.Points is not { Length:5 } || ProjectionCalibration.TryCreate(profile.Points) is null)
            throw new InvalidDataException("A fájl nem érvényes kalibráció ehhez a LiDAR-hoz és kijelzőhöz.");
        return profile;
    }

    /// <summary>Az aktív kalibráció már létező fájljának atomi cseréje. A pontok és a
    /// vetítési geometria a caller által megadott konfigurációval együtt frissülhet.</summary>
    public static void UpdateSaved(string path,CalibrationProfile profile)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("A mentett kalibrációs fájl nem található.",path);
        _=ReadSaved(path,profile.LidarSerial,profile.DisplayId);
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            File.WriteAllText(tmp,JsonSerializer.Serialize(profile,new JsonSerializerOptions { WriteIndented=true }));
            File.Move(tmp,path,true);
        }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
    }

    public static IReadOnlyList<(string Path, CalibrationProfile Profile)> ListSaved(string serial, string displayId)
    {
        if (string.IsNullOrWhiteSpace(serial) || string.IsNullOrWhiteSpace(displayId))
            return Array.Empty<(string, CalibrationProfile)>();
        var safe = string.Concat(serial.Where(char.IsLetterOrDigit));
        var folder = Path.Combine(EasyWallPaths.DataRoot, "GameHost", "Calibrations");
        if (!Directory.Exists(folder)) return Array.Empty<(string, CalibrationProfile)>();
        var prefix = safe + "_" + DisplayKey(displayId);
        var results = new List<(string Path, CalibrationProfile Profile)>();
        foreach (var file in Directory.EnumerateFiles(folder, prefix + "*.json"))
        {
            try
            {
                var profile = JsonSerializer.Deserialize<CalibrationProfile>(File.ReadAllText(file));
                if (profile is { Points.Length: 5 } && profile.LidarSerial == serial && profile.DisplayId == displayId)
                    results.Add((file, profile));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
        }
        return results.OrderByDescending(p => p.Profile.SavedAt).ToArray();
    }
    public (string Path, CalibrationProfile Profile) Save(string serial, string displayId, float?[]? learnedDistances = null,
        float leftLimit = -6000, float rightLimit = 6000, float topLimit = 6000, float bottomLimit = -6000,
        bool useDisplayScaling = true, float minimumDistanceMm = 150, float deviationThresholdMm = 40, int rotationDegrees = 0, bool mirrorX = false, bool mirrorY = false, string? lidarConfigJson = null, int? projectionOffsetX = null, int? projectionOffsetY = null, string? name = null, bool calibrationFilterManaged = false)
    {
        CalibrationMeasurement[] points;
        lock (_gate)
        {
            if (_paused || _stage != CalibrationStage.Review || _completed.Count != _targets.Length || ProjectionCalibration.TryCreate(_completed)?.IsAccurate(_completed,_width,_height)!=true)
                throw new InvalidOperationException("Öt pontos, ellenőrzött, megfelelő pontosságú leképezés szükséges.");
            points = _completed.ToArray();
        }
        if (learnedDistances is not null && learnedDistances.Length != 360)
            throw new ArgumentException("A tanult távolságoknak 360 eleműnek kell lenniük.", nameof(learnedDistances));
        if (string.IsNullOrWhiteSpace(serial) || string.IsNullOrWhiteSpace(displayId))
            throw new ArgumentException("LiDAR sorozatszám és kijelzőazonosító szükséges.");
        var profile = new CalibrationProfile(serial,displayId,DateTimeOffset.UtcNow,points,learnedDistances,_width,_height,
            leftLimit,rightLimit,topLimit,bottomLimit,useDisplayScaling,minimumDistanceMm,deviationThresholdMm,rotationDegrees,mirrorX,mirrorY,
            lidarConfigJson,projectionOffsetX,projectionOffsetY,name,_requiredSamples,_sampleWidth,_sampleHeight,
            CalibrationFilterManaged: calibrationFilterManaged);
        return SaveNewProfile(profile);
    }

    /// <summary>Kézzel beállított vagy varázslóban mért öt pontos profil mentése új fájlba.</summary>
    public static (string Path, CalibrationProfile Profile) SaveNewProfile(CalibrationProfile profile)
    {
        if (string.IsNullOrWhiteSpace(profile.LidarSerial) || string.IsNullOrWhiteSpace(profile.DisplayId)
            || profile.Points is not { Length:5 } || ProjectionCalibration.TryCreate(profile.Points) is not { } model
            || !model.IsAccurate(profile.Points,profile.ProjectionWidth,profile.ProjectionHeight))
            throw new InvalidOperationException("Érvényes, megfelelő pontosságú öt pontos kalibráció szükséges.");
        var safe = string.Concat(profile.LidarSerial.Where(char.IsLetterOrDigit));
        var folder = Path.Combine(EasyWallPaths.DataRoot, "GameHost", "Calibrations");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, safe + "_" + DisplayKey(profile.DisplayId) + "_" + DateTimeOffset.UtcNow.ToString("yyyyMMdd_HHmmss_fff") + ".json");
        var tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(tmp,JsonSerializer.Serialize(profile,new JsonSerializerOptions { WriteIndented = true }));
            File.Move(tmp,path,false);
        }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
        return (path,profile);
    }
}

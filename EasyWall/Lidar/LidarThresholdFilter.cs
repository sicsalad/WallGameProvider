namespace EasyWall.Lidar;

/// <summary>Nyers poláris háttérmodell. A régi teljes körinterpoláció opcionálisan
/// megtartható; megfigyelt lefedettségnél a nyitott és az ismeretlen szögrekesz külön állapot.</summary>
public sealed class LidarThresholdFilter : LidarConfiguredFilter
{
    private const int AngleCount = 360;
    private const int RequiredNoReturnSamples = 3;
    private const int MaxInterpolationSpan = 3; // legfeljebb két hiányzó egészfokos rekesz
    public override string Name => "Threshold";
    /// <summary>A megtanult 360 fokos határ megjelenítése a szonáron, a pontoktól függetlenül.</summary>
    public bool ShowSonarBounds { get; set; }
    [System.Text.Json.Serialization.JsonInclude]
    public LidarThresholdStatus Status { get => _status; private set => _status = value; }
    private volatile LidarThresholdStatus _status;
    public int Margin { get; set; } = 0;
    /// <summary>A korábbi minimumos tanítás marad az alapértelmezés a diagnosztikai profilokban.</summary>
    public LidarThresholdLearningMode LearningMode { get; set; }
    /// <summary>Active módban az ennél közelebbi mérések kiesnek.</summary>
    public float MinimumDistanceMm { get; set; }
    /// <summary>Új kalibrációnál csak rövid réseket becsülünk. Ismételt 0 mm-es
    /// visszatérés nélküli mérés nyitott irányt jelent, nem fiktív közeli falat.</summary>
    public bool UseObservedCoverage { get; set; }
    public bool[] OpenAngles { get; set; } = new bool[AngleCount];
    public int[] NoReturnSamples { get; set; } = new int[AngleCount];
    // Medián vagy alsó percentilis Collect alatt; szögenként legfeljebb 256 pozitív minta.
    public List<int>?[] MedianSamples { get; set; } = new List<int>?[AngleCount];
    [System.Text.Json.Serialization.JsonIgnore]
    public int MeasuredAngleCount { get { int count = 0; Edit(() => count = Distances.Where((d, i) => d > 0 && !Interpolated[i]).Count()); return count; } }
    [System.Text.Json.Serialization.JsonIgnore]
    public int OpenAngleCount { get { lock(FilterGate) return UseObservedCoverage ? OpenAngles.Count(x=>x) : 0; } }
    [System.Text.Json.Serialization.JsonIgnore]
    public int CoveredAngleCount => MeasuredAngleCount+OpenAngleCount;
    [System.Text.Json.Serialization.JsonIgnore]
    public int LearningAngleCount
    {
        get
        {
            lock(FilterGate)
            {
                if (Status!=LidarThresholdStatus.Collect) return CoveredAngleCount;
                if (UseObservedCoverage)
                    return Enumerable.Range(0,AngleCount).Count(i=>Distances[i]>0 || NoReturnSamples[i]>=RequiredNoReturnSamples);
                return LearningMode==LidarThresholdLearningMode.Median
                    ? MedianSamples.Count(x=>x is { Count:>=3 }) : MeasuredAngleCount;
            }
        }
    }

    /// <summary>Nyitott irányok (tanulás alatt a pillanatnyi megfigyelés), nem távolságértékek.</summary>
    public bool[] GetOpenAnglesPreview()
    {
        lock(FilterGate)
        {
            if (!UseObservedCoverage) return new bool[AngleCount];
            return Status==LidarThresholdStatus.Collect
                ? Enumerable.Range(0,AngleCount).Select(i=>Distances[i] is null && NoReturnSamples[i]>=RequiredNoReturnSamples).ToArray()
                : OpenAngles.ToArray();
        }
    }

    /// <summary>Visszaadja a kész háttér vagy az éppen gyűjtött minták pillanatnyi minimumának másolatát.</summary>
    public float?[] GetDistances() { float?[] result = []; Edit(() => result = Distances.Select(d => (float?)d).ToArray()); return result; }

    /// <summary>A mediános tanulás közbeni előnézet időben korlátozott: legfeljebb 4 frissítés/mp.</summary>
    private float?[]? _medianPreview;
    private long _previewAt;
    public float?[] GetLearningPreview()
    {
        lock (FilterGate)
        {
            if (Status != LidarThresholdStatus.Collect || LearningMode == LidarThresholdLearningMode.Minimum) return GetDistances();
            if (_medianPreview is null || System.Diagnostics.Stopwatch.GetElapsedTime(_previewAt).TotalMilliseconds >= 250)
            {
                _medianPreview = MedianSamples.Select(list =>
                {
                    if (list is not { Count: > 0 }) return (float?)null;
                    var values = list.ToArray();
                    Array.Sort(values);
                    return (float?)values[LearningMode==LidarThresholdLearningMode.LowerPercentile ? (values.Length-1)/10 : values.Length/2];
                }).ToArray();
                _previewAt = System.Diagnostics.Stopwatch.GetTimestamp();
            }
            return (float?[])_medianPreview.Clone();
        }
    }

    /// <summary>A kész háttér referenciája; tanítás alatt nincs foreground esemény.</summary>
    public int? GetActiveReference(float angle)
    {
        lock (FilterGate) return Status == LidarThresholdStatus.Active && float.IsFinite(angle) ? Distances[AngleIndex(angle)] : null;
    }

    private static int AngleIndex(float angle) => ((int)Math.Floor(angle % 360) + 360) % 360;

    private void FinishLearning()
    {
        if (Status!=LidarThresholdStatus.Collect) return;
        Array.Clear(Interpolated);
        Array.Clear(OpenAngles);
        for (int i=0;i<AngleCount;i++)
        {
            if (LearningMode!=LidarThresholdLearningMode.Minimum)
            {
                var samples=MedianSamples[i];
                int required=LearningMode==LidarThresholdLearningMode.Median && !UseObservedCoverage ? 3 : 1;
                if (samples is not null && samples.Count>=required)
                {
                    samples.Sort();
                    // A háttér alsó, 10%-os percentilise: a mérési szórás miatt
                    // a statikus fal ne kerüljön a saját mediánja elé.
                    int index=LearningMode==LidarThresholdLearningMode.LowerPercentile
                        ? (samples.Count-1)/10 : samples.Count/2;
                    Distances[i]=samples[index];
                }
                else Distances[i]=null;
            }
            if (UseObservedCoverage && Distances[i] is null && NoReturnSamples[i]>=RequiredNoReturnSamples)
                OpenAngles[i]=true;
        }
        Array.Clear(MedianSamples);
        Array.Clear(NoReturnSamples);
    }
    /// <summary>360 egészfokos rekesz (360° = 0°), null = még nem tanult/kiszámított távolság.
    /// Active módban a hiányzó rekeszek interpolált távolsággal töltődnek fel.</summary>
    public int?[] Distances { get; set; } = new int?[AngleCount];

    /// <summary>Jelzi, mely távolságok keletkeztek interpolációval, nem közvetlen méréssel.
    /// A JSON-ban is megmarad, hogy új Collect esetén csak a valóban mért hátteret tartsuk meg.</summary>
    public bool[] Interpolated { get; set; } = new bool[AngleCount];

    /// <summary>Teljesen friss tanítás: a régi mért és interpolált minimumokat is eldobja.</summary>
    public void RestartLearning() => Edit(() =>
    {
        SetStatus(LidarThresholdStatus.Empty);
        SetStatus(LidarThresholdStatus.Collect);
    });

    /// <summary>Egy egészfokos referencia kézi módosítása. Active módban a hiányzó
    /// szögek a megmaradt mért/kézi horgonyokból ismét kiszámolódnak.</summary>
    public void SetReference(int angle,int? distance) => Edit(() =>
    {
        if (angle is <0 or >=AngleCount || distance is <=0)
            throw new ArgumentException("Szög: 0–359; távolság: pozitív mm vagy törlés.");
        if (Status is not (LidarThresholdStatus.Stable or LidarThresholdStatus.Active))
            throw new InvalidOperationException("A kézi háttérszerkesztéshez Stable vagy Active állapot szükséges.");
        if (Status == LidarThresholdStatus.Active && distance is null
            && !Enumerable.Range(0,AngleCount).Any(i=>i!=angle && Distances[i]>0 && !Interpolated[i])
            && (!UseObservedCoverage || !Enumerable.Range(0,AngleCount).Any(i=>i!=angle && OpenAngles[i])))
            throw new InvalidOperationException("Az utolsó referencia nem törölhető Active módban. Válts Stable-ra.");
        RemoveInterpolatedDistances();
        Distances[angle]=distance;
        Interpolated[angle]=false;
        OpenAngles[angle]=false;
        if (Status == LidarThresholdStatus.Active) FillMissingDistances();
    });

    /// <summary>Empty törli az összes adatot, Collect a becsléseket törli, Active kitölti a hiányzókat.
    /// Stable nem szűr és nem gyűjt. Sikertelen Active kérésnél az előző állapot marad.</summary>
    public void SetStatus(LidarThresholdStatus status) => Edit(() =>
    {
        if (!Enum.IsDefined(status)) throw new ArgumentException("Érvénytelen Threshold állapot.");
        ValidateData();
        if (status == LidarThresholdStatus.Empty)
        {
            Array.Clear(Distances);
            Array.Clear(Interpolated);
            Array.Clear(MedianSamples);
            Array.Clear(OpenAngles);
            Array.Clear(NoReturnSamples);
        }
        else if (status == LidarThresholdStatus.Collect)
        {
            RemoveInterpolatedDistances();
            if (Status != LidarThresholdStatus.Collect)
            {
                Array.Clear(OpenAngles); Array.Clear(NoReturnSamples);
                if (LearningMode!=LidarThresholdLearningMode.Minimum)
                { Array.Clear(Distances); Array.Clear(MedianSamples); }
            }
        }
        else if (status is LidarThresholdStatus.Active or LidarThresholdStatus.Stable)
        {
            // Sikertelen Active kérésnél a gyűjtés és a minták maradjanak meg.
            if (status == LidarThresholdStatus.Active && Status == LidarThresholdStatus.Collect
                && LearningAngleCount==0)
                throw new ArgumentException("Nincs elegendő háttérmérés vagy igazolt nyitott irány.");
            FinishLearning();
            if (status == LidarThresholdStatus.Active) FillMissingDistances();
        }
        _medianPreview = null;
        Status = status;
    });

    /// <summary>Újratanuláskor a becsült háttértávolság nem akadályozhatja a ténylegesen mért minimum rögzítését.</summary>
    private void RemoveInterpolatedDistances()
    {
        for (int i = 0; i < AngleCount; i++)
            if (Interpolated[i]) Distances[i] = null;
        Array.Clear(Interpolated);
    }

    /// <summary>A hiányzó egészfokos rekeszeket az eredeti LiDAR-origóból mért sugárhosszok
    /// szög szerinti lineáris interpolációjával pótolja. A két ismert határoló szög közötti
    /// minden hiányzó pontot az adott szögtávolság arányában számolja ki.
    /// Az utolsó ismert szög és az első ismert szög + 360° közötti részt ugyanígy kezeli.
    /// Csak ténylegesen mért rekeszek szolgálnak referenciaként.
    /// A hívó tartja a szűrő zárát.</summary>
    private void FillMissingDistances()
    {
        RemoveInterpolatedDistances();
        var anchors = Enumerable.Range(0, AngleCount)
            .Where(i => Distances[i].HasValue && !Interpolated[i]).ToArray();
        if (anchors.Length == 0)
        {
            if (UseObservedCoverage && OpenAngles.Any(x=>x)) return;
            throw new ArgumentException("Threshold: Active előtt érvényes háttértávolság vagy igazolt nyitott irány szükséges.");
        }

        for (int a = 0; a < anchors.Length; a++)
        {
            int start = anchors[a];
            int end = a + 1 < anchors.Length ? anchors[a + 1] : anchors[0] + AngleCount;
            int span = end - start;
            if (UseObservedCoverage && (span>MaxInterpolationSpan ||
                Enumerable.Range(1,span-1).Any(step=>OpenAngles[(start+step)%AngleCount]))) continue;
            int startDistance = Distances[start]!.Value;
            int endDistance = Distances[end % AngleCount]!.Value;
            if (UseObservedCoverage && Math.Abs((long)startDistance-endDistance)>Math.Max(150,Math.Min(startDistance,endDistance)*.10))
                continue; // mélységi törés: nincs megbízható köztes háttér

            // Egyetlen mért szög esetén a kör két határa ugyanaz a mért pont,
            // ezért az összes hiányzó szög ugyanazt a távolságot kapja.
            for (int step = 1; step < span; step++)
            {
                int i = (start + step) % AngleCount;
                // Egész milliméterre lefelé kerekített súlyozott átlag:
                // r = (r0 * (span-step) + r1 * step) / span.
                // Long számlálóval nincs int túlcsordulás vagy lebegőpontos kerekítési hiba.
                long weighted = (long)startDistance * (span - step) + (long)endDistance * step;
                Distances[i] = (int)(weighted / span);
                Interpolated[i] = true;
            }
        }
    }

    protected override bool Process(ref LidarPoint point)
    {
        if (Status == LidarThresholdStatus.Empty || Status == LidarThresholdStatus.Stable) return true;
        if (!float.IsFinite(point.DistanceMillimeters) || !float.IsFinite(point.AngleDegrees) || point.DistanceMillimeters<0)
            return Status != LidarThresholdStatus.Active;
        int index = AngleIndex(point.AngleDegrees);
        if (point.DistanceMillimeters==0)
        {
            if (UseObservedCoverage && Status==LidarThresholdStatus.Collect && NoReturnSamples[index]<256)
                NoReturnSamples[index]++;
            return Status!=LidarThresholdStatus.Active;
        }
        int distance = (int)Math.Floor(point.DistanceMillimeters);
        if (Status == LidarThresholdStatus.Collect)
        {
            if (LearningMode != LidarThresholdLearningMode.Minimum)
            {
                var samples = MedianSamples[index] ??= new List<int>(32);
                if (samples.Count < 256) samples.Add(distance);
            }
            if (Distances[index] is not int old || distance < old) Distances[index] = distance;
            return true;
        }
        if (point.DistanceMillimeters<MinimumDistanceMm) return false;
        if (Distances[index] is int threshold) return point.DistanceMillimeters < threshold-(double)Margin;
        // A 0 mm nem találat; de ismételten megfigyelt, üres irányban egy
        // későbbi pozitív mérés új akadály. Nem alkalmazunk képzelt határt.
        // A ténylegesen ismeretlen (nem mintavételezett) szög nem enged át pontot.
        return UseObservedCoverage && OpenAngles[index];
    }

    /// <summary>A tömbök és a paraméterek ellenőrzése, állapotváltoztatás nélkül.</summary>
    private void ValidateData()
    {
        if (!Enum.IsDefined(Status) || !Enum.IsDefined(LearningMode) || !float.IsFinite(MinimumDistanceMm) || MinimumDistanceMm < 0
            || MedianSamples is null || MedianSamples.Length != AngleCount || MedianSamples.Any(x => x is not null && (x.Count > 256 || x.Any(d => d < 0))) || Margin < 0 || Distances is null || Distances.Length != AngleCount
            || Distances.Any(x => x is < 0) || OpenAngles is null || OpenAngles.Length!=AngleCount
            || NoReturnSamples is null || NoReturnSamples.Length!=AngleCount || NoReturnSamples.Any(x=>x is <0 or >256)
            || OpenAngles.Where((open,i)=>open && Distances[i].HasValue).Any()
            || Interpolated is null || Interpolated.Length != AngleCount
            || Interpolated.Where((isInterpolated, i) => isInterpolated && !Distances[i].HasValue).Any())
            throw new ArgumentException("Érvénytelen Threshold beállítás.");
    }

    /// <summary>JSON-ból visszatöltött régebbi Active profilok hiányzó rekeszeit is automatikusan pótolja.</summary>
    public override void Validate() => Edit(() =>
    {
        ValidateData();
        if (Status == LidarThresholdStatus.Empty)
        {
            Array.Clear(Distances);
            Array.Clear(Interpolated);
            Array.Clear(MedianSamples);
            Array.Clear(OpenAngles); Array.Clear(NoReturnSamples);
        }
        else if (Status == LidarThresholdStatus.Collect) RemoveInterpolatedDistances();
        else if (Status == LidarThresholdStatus.Active) FillMissingDistances();
    });

    protected override string Describe()
    {
        int measured = Distances.Where((d, i) => d.HasValue && !Interpolated[i]).Count();
        int interpolated = Interpolated.Count(x => x);
        int open=GetOpenAnglesPreview().Count(x=>x);
        int unknown=AngleCount-measured-interpolated-open;
        return $"{Status} · {LearningMode} · {measured} mért, {interpolated} pótolt, {open} nyitott, {unknown} ismeretlen · Margin {Margin} mm · Minimum {MinimumDistanceMm:0.##} mm";
    }
}

/// <summary>Valódi mérési szög és távolság, nem egész fokra kerekített háttérérték.</summary>
public readonly record struct GeometricBackgroundSample(float Angle, float Distance)
{
    internal (double X,double Y) XY
    {
        get { var (s,c)=Math.SinCos(Angle*Math.PI/180); return (Distance*c,Distance*s); }
    }
}
internal readonly record struct GeometricBackgroundSegment(GeometricBackgroundSample A, GeometricBackgroundSample B);
internal sealed record GeometricBackgroundView(GeometricBackgroundSample[] Samples, GeometricBackgroundSegment[] Segments, bool[] Open);

/// <summary>Geometriai háttérszűrő: a sugár csak a látható térrész azonosítására szolgál,
/// a Margin az XY háttérkontúrtól vett euklideszi távolság milliméterben.</summary>
public sealed class LidarGeometricThresholdFilter : LidarConfiguredFilter
{
    private const int Bins=3600; // 0,1° csak a gyűjtés korlátja, a tényleges szög megmarad
    private const double MaxAngleGap=2.5, MaxSegmentLength=1000;
    private readonly List<GeometricBackgroundSample>?[] _learning=new List<GeometricBackgroundSample>?[Bins];
    private readonly int[] _noReturn=new int[Bins];
    private GeometricBackgroundSample[] _samples=[];
    private bool[] _open=new bool[Bins];
    private GeometricBackgroundView? _geometry, _preview;
    private long _previewAt;
    private Segment[] _segments=[];
    private (double X,double Y)[] _isolated=[];
    private Segment[][] _raySegments=[];
    private GeometricBackgroundSample?[] _sampleBins=[];
    private Dictionary<(int X,int Y),Segment[]> _spatial=[];
    private const double CellSize=250;
    private static int Cell(double value)=>(int)Math.Floor(value/CellSize);
    private readonly record struct Segment(double X,double Y,double DX,double DY,double LengthSquared)
    {
        public double DistanceSquared(double x,double y)
        {
            double t=Math.Clamp(((x-X)*DX+(y-Y)*DY)/LengthSquared,0,1);
            double a=x-X-t*DX,b=y-Y-t*DY;
            return a*a+b*b;
        }
        public double RayDistance(double ux,double uy)
        {
            double cross=ux*DY-uy*DX;
            if(Math.Abs(cross)<1e-9) return double.PositiveInfinity;
            double t=(X*uy-Y*ux)/cross;
            if(t< -1e-7 || t>1+1e-7) return double.PositiveInfinity;
            double r=(X*DY-Y*DX)/cross;
            return r>0?r:double.PositiveInfinity;
        }
    }

    public override string Name => "Threshold (geometriai)";
    public bool ShowSonarBounds { get; set; }=true;
    public int Margin { get; set; }=50;
    public float MinimumDistanceMm { get; set; }=0;
    [System.Text.Json.Serialization.JsonInclude]
    public LidarThresholdStatus Status { get; private set; }
    public GeometricBackgroundSample[] Samples { get=>_samples; set { _samples=value??[]; _geometry=null; } }
    public bool[] OpenBins { get=>_open; set { _open=value??new bool[Bins]; _geometry=null; } }
    private static float Normalize(float a)=>(a%360+360)%360;
    private static int Bin(float a)=>Math.Min(Bins-1,(int)(Normalize(a)*10));
    private static double Gap(float a,float b)=>(b-a+360)%360;
    private static int DegreesCount(IEnumerable<int> bins)=>bins.Select(i=>i/10).Distinct().Count();
    [System.Text.Json.Serialization.JsonIgnore]
    public int MeasuredAngleCount { get { lock(FilterGate) return DegreesCount(_samples.Select(s=>Bin(s.Angle))); } }
    [System.Text.Json.Serialization.JsonIgnore]
    public int CoveredAngleCount { get { lock(FilterGate) return DegreesCount(_samples.Select(s=>Bin(s.Angle)).Concat(Enumerable.Range(0,Bins).Where(i=>_open[i]))); } }
    [System.Text.Json.Serialization.JsonIgnore]
    public int LearningAngleCount { get { lock(FilterGate) return Status==LidarThresholdStatus.Collect
        ? DegreesCount(Enumerable.Range(0,Bins).Where(i=>_learning[i] is {Count:>0} || _noReturn[i]>=3)) : CoveredAngleCount; } }

    public void RestartLearning()=>Edit(()=>{SetStatus(LidarThresholdStatus.Empty);SetStatus(LidarThresholdStatus.Collect);});
    public void SetStatus(LidarThresholdStatus status)=>Edit(()=>
    {
        if(!Enum.IsDefined(status)) throw new ArgumentException("Érvénytelen állapot.");
        if(status==LidarThresholdStatus.Empty || (status==LidarThresholdStatus.Collect && Status!=status))
        {
            _samples=[]; _open=new bool[Bins]; Array.Clear(_learning); Array.Clear(_noReturn); _geometry=null;
        }
        else if(Status==LidarThresholdStatus.Collect && status!=Status)
        {
            _samples=LearnedSamples();
            _open=Enumerable.Range(0,Bins).Select(i=>_learning[i] is null && _noReturn[i]>=3).ToArray();
            Array.Clear(_learning); Array.Clear(_noReturn); _geometry=null;
        }
        _preview=null;
        if(status==LidarThresholdStatus.Active && CoveredAngleCount==0)
            throw new InvalidOperationException("Nincs megfigyelt háttér vagy nyitott irány.");
        Status=status;
        if(status==LidarThresholdStatus.Active) EnsureGeometry();
    });

    private GeometricBackgroundSample[] LearnedSamples()=>_learning.Where(x=>x is {Count:>0}).Select(x=>
    {
        // A tényleges mintát választjuk, nem átlagolt szöget vagy sugarat.
        var sorted=x!.OrderBy(s=>s.Distance).ToArray();
        return sorted[sorted.Length/2];
    }).OrderBy(p=>p.Angle).ToArray();

    private static GeometricBackgroundView BuildView(GeometricBackgroundSample[] samples,bool[] open)
    {
        var segments=new List<GeometricBackgroundSegment>();
        for(int i=0;i<samples.Length && samples.Length>1;i++)
        {
            var a=samples[i];var b=samples[(i+1)%samples.Length];
            double gap=Gap(a.Angle,b.Angle);
            if(gap<=0 || gap>MaxAngleGap) continue;
            int k=(Bin(a.Angle)+1)%Bins, end=Bin(b.Angle);
            bool crossesOpen=false;
            for(;k!=end && k!=Bin(a.Angle);k=(k+1)%Bins)
                if(open[k]) {crossesOpen=true;break;}
            if(crossesOpen) continue;
            var (ax,ay)=a.XY;var (bx,by)=b.XY;
            double dx=bx-ax,dy=by-ay,d2=dx*dx+dy*dy;
            if(d2<=1e-8) continue;
            bool supported=d2<=MaxSegmentLength*MaxSegmentLength;
            // Súroló irányban néhány tized fokhoz akár méteres falszakasz
            // tartozhat. Hosszabb hidat csak kétoldali, közel kollineáris
            // tényleges támaszmérés esetén engedünk, nyitott résen soha.
            if(!supported && gap<=1 && d2<=6000d*6000 && samples.Length>=4)
            {
                var before=samples[(i+samples.Length-1)%samples.Length];
                var after=samples[(i+2)%samples.Length];
                double length=Math.Sqrt(d2);
                bool Supports(GeometricBackgroundSample p,double ex,double ey)
                {
                    var (px,py)=p.XY;
                    double vx=px-ex,vy=py-ey;
                    double along=(vx*dx+vy*dy)/length;
                    return Math.Abs(along)>=50 && Math.Abs(vx*dy-vy*dx)/length<=30;
                }
                supported=Gap(before.Angle,a.Angle)<=MaxAngleGap && Gap(b.Angle,after.Angle)<=MaxAngleGap
                    && Supports(before,ax,ay) && Supports(after,bx,by);
            }
            if(supported) segments.Add(new(a,b));
        }
        return new(samples,segments.ToArray(),open);
    }

    private void EnsureGeometry()
    {
        if(_geometry is not null) return;
        _geometry=BuildView(_samples,_open);
        _sampleBins=new GeometricBackgroundSample?[Bins];
        foreach(var sample in _samples) _sampleBins[Bin(sample.Angle)]=sample;
        var connected=new HashSet<GeometricBackgroundSample>();
        var rays=new List<Segment>?[Bins];
        var spatial=new Dictionary<(int,int),List<Segment>>();
        _segments=_geometry.Segments.Select(s=>
        {
            var (x,y)=s.A.XY;var (bx,by)=s.B.XY;
            double dx=bx-x,dy=by-y;
            var segment=new Segment(x,y,dx,dy,dx*dx+dy*dy);
            connected.Add(s.A);connected.Add(s.B);
            int k=Bin(s.A.Angle), end=Bin(s.B.Angle);
            for(int n=0;n<Bins;n++,k=(k+1)%Bins)
            {
                (rays[k]??=new()).Add(segment);
                if(k==end) break;
            }
            for(int ix=Cell(Math.Min(x,bx));ix<=Cell(Math.Max(x,bx));ix++)
                for(int iy=Cell(Math.Min(y,by));iy<=Cell(Math.Max(y,by));iy++)
                {
                    if(!spatial.TryGetValue((ix,iy),out var list)) spatial[(ix,iy)]=list=new();
                    list.Add(segment);
                }
            return segment;
        }).ToArray();
        _raySegments=rays.Select(list=>list?.ToArray()??[]).ToArray();
        _spatial=spatial.ToDictionary(p=>p.Key,p=>p.Value.ToArray());
        _isolated=_samples.Where(s=>!connected.Contains(s)).Select(s=>s.XY).ToArray();
    }

    internal GeometricBackgroundView GetGeometry()
    {
        lock(FilterGate)
        {
            if(Status!=LidarThresholdStatus.Collect) {EnsureGeometry();return _geometry!;}
            if(_preview is null || System.Diagnostics.Stopwatch.GetElapsedTime(_previewAt).TotalMilliseconds>=500)
            {
                _preview=BuildView(LearnedSamples(),Enumerable.Range(0,Bins).Select(i=>_learning[i] is null && _noReturn[i]>=3).ToArray());
                _previewAt=System.Diagnostics.Stopwatch.GetTimestamp();
            }
            return _preview;
        }
    }
    protected override bool Process(ref LidarPoint point)
    {
        if(!float.IsFinite(point.AngleDegrees)||!float.IsFinite(point.DistanceMillimeters)||point.DistanceMillimeters<0||point.DistanceMillimeters>100000) return false;
        int bin=Bin(point.AngleDegrees);
        float angle=Normalize(point.AngleDegrees);
        if(Status==LidarThresholdStatus.Collect)
        {
            if(point.DistanceMillimeters>0)
            {
                var list=_learning[bin]??=new();
                if(list.Count<128) list.Add(new(angle,point.DistanceMillimeters));
            }
            else if(_noReturn[bin]<3) _noReturn[bin]++;
            return point.DistanceMillimeters>0;
        }
        if(Status!=LidarThresholdStatus.Active) return true;
        if(point.DistanceMillimeters<=0 || point.DistanceMillimeters<MinimumDistanceMm) return false;
        EnsureGeometry();
        var (sin,cos)=Math.SinCos(angle*Math.PI/180);
        double x=point.DistanceMillimeters*cos,y=point.DistanceMillimeters*sin;
        double nearest=double.PositiveInfinity;
        // A háttér mögötti pontokat a sugár metszése zárja ki; a Margin nem sugárkülönbség.
        foreach(var s in _raySegments[bin])
            nearest=Math.Min(nearest,s.RayDistance(cos,sin));
        // Egy elszigetelt mért pont csak a saját 0,1°-os megfigyelt rekeszében
        // adhat határt. Ismeretlen irányokba nem terjesztjük ki.
        if(!double.IsFinite(nearest) && _sampleBins[bin] is { } sample) nearest=sample.Distance;
        if(double.IsFinite(nearest) ? point.DistanceMillimeters>=nearest : !_open[bin]) return false;
        if(Margin<=0) return true;
        double clearance=(double)Margin*Margin;
        // Csak a keresési négyzet térindexcelláiban szereplő szakaszokat vizsgáljuk.
        if(Margin<=1000)
        {
            for(int ix=Cell(x-Margin);ix<=Cell(x+Margin);ix++)
                for(int iy=Cell(y-Margin);iy<=Cell(y+Margin);iy++)
                    if(_spatial.TryGetValue((ix,iy),out var nearby))
                        foreach(var s in nearby) if(s.DistanceSquared(x,y)<=clearance) return false;
        }
        else
            foreach(var s in _segments) if(s.DistanceSquared(x,y)<=clearance) return false;
        foreach(var (px,py) in _isolated)
        {
            double dx=x-px,dy=y-py;
            if(dx*dx+dy*dy<=clearance) return false;
        }
        return true;
    }

    public override void Validate()
    {
        if(!Enum.IsDefined(Status)||Margin<0||Margin>12000||!float.IsFinite(MinimumDistanceMm)||MinimumDistanceMm<0
            ||_open.Length!=Bins || _samples.Length>Bins || _samples.Any(s=>!float.IsFinite(s.Angle)||s.Angle<0||s.Angle>=360||!float.IsFinite(s.Distance)||s.Distance<=0||s.Distance>100000) || _samples.Select(s=>Bin(s.Angle)).Distinct().Count()!=_samples.Length)
            throw new ArgumentException("Érvénytelen geometriai Threshold adatok.");
        _samples=_samples.OrderBy(s=>s.Angle).ToArray();_geometry=null;
        if(Status==LidarThresholdStatus.Active && CoveredAngleCount==0) throw new ArgumentException("Üres aktív háttér.");
    }
    protected override string Describe()=> $"{Status} · {LearningAngleCount}/360° · Margin {Margin} mm (XY) · minimum {MinimumDistanceMm:0} mm";
}

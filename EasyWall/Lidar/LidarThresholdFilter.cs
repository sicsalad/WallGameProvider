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

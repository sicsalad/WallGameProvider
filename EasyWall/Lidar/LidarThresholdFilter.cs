namespace EasyWall.Lidar;

/// <summary>Fokonként a legközelebbi megtanult háttérpontot vagy a robusztus mediánt tárolja. Active-ra váltáskor
/// a hiányzó távolságokat körkörösen interpolálja, majd csak a háttér előtt lévő pontokat engedi át.</summary>
public sealed class LidarThresholdFilter : LidarConfiguredFilter
{
    private const int AngleCount = 360;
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
    // Csak mediános Collect alatt telik; szögenként legfeljebb 256 minta. A gyűjtés JSON-ból folytatható.
    public List<int>?[] MedianSamples { get; set; } = new List<int>?[AngleCount];
    [System.Text.Json.Serialization.JsonIgnore]
    public int MeasuredAngleCount { get { int count = 0; Edit(() => count = Distances.Where((d, i) => d > 0 && !Interpolated[i]).Count()); return count; } }
    [System.Text.Json.Serialization.JsonIgnore]
    public int LearningAngleCount { get { int count = 0; Edit(() => count = LearningMode == LidarThresholdLearningMode.Median && Status == LidarThresholdStatus.Collect
        ? MedianSamples.Count(x => x is { Count: >= 3 }) : MeasuredAngleCount); return count; } }

    /// <summary>Visszaadja a kész háttér vagy az éppen gyűjtött minták pillanatnyi minimumának másolatát.</summary>
    public float?[] GetDistances() { float?[] result = []; Edit(() => result = Distances.Select(d => (float?)d).ToArray()); return result; }

    /// <summary>A mediános tanulás közbeni előnézet időben korlátozott: legfeljebb 4 frissítés/mp.</summary>
    private float?[]? _medianPreview;
    private long _previewAt;
    public float?[] GetLearningPreview()
    {
        lock (FilterGate)
        {
            if (Status != LidarThresholdStatus.Collect || LearningMode != LidarThresholdLearningMode.Median) return GetDistances();
            if (_medianPreview is null || System.Diagnostics.Stopwatch.GetElapsedTime(_previewAt).TotalMilliseconds >= 250)
            {
                _medianPreview = MedianSamples.Select(list =>
                {
                    if (list is not { Count: > 0 }) return (float?)null;
                    var values = list.ToArray();
                    Array.Sort(values);
                    return (float?)values[values.Length / 2];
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

    private void FinishMedian()
    {
        if (LearningMode != LidarThresholdLearningMode.Median || Status != LidarThresholdStatus.Collect) return;
        Array.Clear(Interpolated);
        for (int i = 0; i < AngleCount; i++)
        {
            var samples = MedianSamples[i];
            if (samples is { Count: >= 3 }) { samples.Sort(); Distances[i] = samples[samples.Count / 2]; }
            else Distances[i] = null;
        }
        // A kész referencia elég, a mintákra ezután nincs szükség.
        Array.Clear(MedianSamples);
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
            && !Enumerable.Range(0,AngleCount).Any(i=>i!=angle && Distances[i]>0 && !Interpolated[i]))
            throw new InvalidOperationException("Az utolsó referencia nem törölhető Active módban. Válts Stable-ra.");
        RemoveInterpolatedDistances();
        Distances[angle]=distance;
        Interpolated[angle]=false;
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
        }
        else if (status == LidarThresholdStatus.Collect)
        {
            RemoveInterpolatedDistances();
            if (Status != LidarThresholdStatus.Collect && LearningMode == LidarThresholdLearningMode.Median)
            { Array.Clear(Distances); Array.Clear(MedianSamples); }
        }
        else if (status is LidarThresholdStatus.Active or LidarThresholdStatus.Stable)
        {
            // Sikertelen Active kérésnél a gyűjtés és a minták maradjanak meg.
            if (status == LidarThresholdStatus.Active && Status == LidarThresholdStatus.Collect
                && LearningMode == LidarThresholdLearningMode.Median && !MedianSamples.Any(x => x is { Count: >= 3 }))
                throw new ArgumentException("Legalább három minta szükséges egy szögben.");
            FinishMedian();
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
        var anchors = Enumerable.Range(0, AngleCount)
            .Where(i => Distances[i].HasValue && !Interpolated[i]).ToArray();
        if (anchors.Length == 0)
            throw new ArgumentException("Threshold: Active előtt legalább egy érvényes háttértávolságot tanítani kell.");

        for (int a = 0; a < anchors.Length; a++)
        {
            int start = anchors[a];
            int end = a + 1 < anchors.Length ? anchors[a + 1] : anchors[0] + AngleCount;
            int span = end - start;
            int startDistance = Distances[start]!.Value;
            int endDistance = Distances[end % AngleCount]!.Value;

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
        if (point.DistanceMillimeters <= 0 || !float.IsFinite(point.DistanceMillimeters) || !float.IsFinite(point.AngleDegrees))
            return Status != LidarThresholdStatus.Active;
        int index = AngleIndex(point.AngleDegrees);
        int distance = (int)Math.Floor(point.DistanceMillimeters);
        if (Status == LidarThresholdStatus.Collect)
        {
            if (LearningMode == LidarThresholdLearningMode.Median)
            {
                var samples = MedianSamples[index] ??= new List<int>(32);
                if (samples.Count < 256) samples.Add(distance);
            }
            if (Distances[index] is not int old || distance < old) Distances[index] = distance;
            return true;
        }
        // Active-ra váltáskor minden rekesz értéket kapott. Egy esetleges hiányzó referencia
        // (például közvetlen programozói módosítás) továbbra sem enged át igazolatlan találatot.
        return point.DistanceMillimeters >= MinimumDistanceMm && Distances[index] is int threshold && point.DistanceMillimeters < threshold - (double)Margin;
    }

    /// <summary>A tömbök és a paraméterek ellenőrzése, állapotváltoztatás nélkül.</summary>
    private void ValidateData()
    {
        if (!Enum.IsDefined(Status) || !Enum.IsDefined(LearningMode) || !float.IsFinite(MinimumDistanceMm) || MinimumDistanceMm < 0
            || MedianSamples is null || MedianSamples.Length != AngleCount || MedianSamples.Any(x => x is not null && (x.Count > 256 || x.Any(d => d < 0))) || Margin < 0 || Distances is null || Distances.Length != AngleCount
            || Distances.Any(x => x is < 0) || Interpolated is null || Interpolated.Length != AngleCount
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
        }
        else if (Status == LidarThresholdStatus.Collect) RemoveInterpolatedDistances();
        else if (Status == LidarThresholdStatus.Active) FillMissingDistances();
    });

    protected override string Describe()
    {
        int measured = Distances.Where((d, i) => d.HasValue && !Interpolated[i]).Count();
        int interpolated = Interpolated.Count(x => x);
        return $"{Status} · {LearningMode} · {measured + interpolated}/360 ({measured} mért, {interpolated} pótolt) · margin {Margin} mm";
    }
}

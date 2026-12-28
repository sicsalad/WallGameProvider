namespace EasyWall.Lidar;

/// <summary>Fokonként a legközelebbi megtanult háttérpontot tárolja. Active-ra váltáskor
/// a hiányzó távolságokat körkörösen interpolálja, majd csak a háttér előtt lévő pontokat engedi át.</summary>
public sealed class LidarThresholdFilter : LidarConfiguredFilter
{
    private const int AngleCount = 360;
    public override string Name => "Threshold";
    [System.Text.Json.Serialization.JsonInclude]
    public LidarThresholdStatus Status { get; private set; }
    public int Margin { get; set; } = 0;
    /// <summary>360 egészfokos rekesz (360° = 0°), null = még nem tanult/kiszámított távolság.
    /// Active módban a hiányzó rekeszek interpolált távolsággal töltődnek fel.</summary>
    public int?[] Distances { get; set; } = new int?[AngleCount];

    /// <summary>Jelzi, mely távolságok keletkeztek interpolációval, nem közvetlen méréssel.
    /// A JSON-ban is megmarad, hogy új Collect esetén csak a valóban mért hátteret tartsuk meg.</summary>
    public bool[] Interpolated { get; set; } = new bool[AngleCount];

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
        }
        else if (status == LidarThresholdStatus.Collect)
        {
            RemoveInterpolatedDistances();
        }
        else if (status == LidarThresholdStatus.Active)
        {
            FillMissingDistances();
        }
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
        int index = (int)Math.Floor((point.AngleDegrees % 360 + 360) % 360);
        int distance = (int)Math.Floor(point.DistanceMillimeters);
        if (Status == LidarThresholdStatus.Collect)
        {
            if (Distances[index] is not int old || distance < old) Distances[index] = distance;
            return true;
        }
        // Active-ra váltáskor minden rekesz értéket kapott. Egy esetleges hiányzó referencia
        // (például közvetlen programozói módosítás) továbbra sem enged át igazolatlan találatot.
        return Distances[index] is int threshold && point.DistanceMillimeters < threshold - (double)Margin;
    }

    /// <summary>A tömbök és a paraméterek ellenőrzése, állapotváltoztatás nélkül.</summary>
    private void ValidateData()
    {
        if (!Enum.IsDefined(Status) || Margin < 0 || Distances is null || Distances.Length != AngleCount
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
        }
        else if (Status == LidarThresholdStatus.Collect) RemoveInterpolatedDistances();
        else if (Status == LidarThresholdStatus.Active) FillMissingDistances();
    });

    protected override string Describe()
    {
        int measured = Distances.Where((d, i) => d.HasValue && !Interpolated[i]).Count();
        int interpolated = Interpolated.Count(x => x);
        return $"{Status} · {measured + interpolated}/360 ({measured} mért, {interpolated} pótolt) · margin {Margin} mm";
    }
}

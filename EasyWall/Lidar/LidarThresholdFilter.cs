namespace EasyWall.Lidar;

/// <summary>Fokonként a legközelebbi megtanult háttérpontot tárolja. Az Active csak a háttér előtt lévő pontokat engedi át.</summary>
public sealed class LidarThresholdFilter : LidarConfiguredFilter
{
    public override string Name => "Threshold";
    [System.Text.Json.Serialization.JsonInclude]
    public LidarThresholdStatus Status { get; private set; }
    public int Margin { get; set; } = 0;
    /// <summary>360 egészfokos rekesz (360° = 0°), null = még nem tanult távolság.</summary>
    public int?[] Distances { get; set; } = new int?[360];

    /// <summary>Empty-re váltáskor törli a korábbi tanulást. Stable nem szűr és nem gyűjt.</summary>
    public void SetStatus(LidarThresholdStatus status) => Edit(() =>
    {
        if (status == LidarThresholdStatus.Empty) Array.Clear(Distances);
        Status = status;
    });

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
        // Tanulatlan rekesz esetén nincs igazolt háttérhatár, ezért Active módban elutasítjuk.
        return Distances[index] is int threshold && point.DistanceMillimeters < threshold - (double)Margin;
    }

    public override void Validate()
    {
        if (!Enum.IsDefined(Status) || Margin < 0 || Distances is null || Distances.Length != 360
            || Distances.Any(x => x is < 0)) throw new ArgumentException("Érvénytelen Threshold beállítás.");
        if (Status == LidarThresholdStatus.Empty) Array.Clear(Distances);
    }
    protected override string Describe() => $"{Status} · {Distances.Count(x => x.HasValue)}/360 · margin {Margin} mm";
}

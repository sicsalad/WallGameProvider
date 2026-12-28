namespace EasyWall.Lidar;

/// <summary>Csak a zárt minőségi intervallumon belüli mérés halad tovább.</summary>
public sealed class LidarQualityFilter : LidarConfiguredFilter
{
    public override string Name => "Quality";
    public int Minimum { get; set; }
    public int Maximum { get; set; } = 63;
    protected override bool Process(ref LidarPoint point) => point.Quality >= Minimum && point.Quality <= Maximum;
    public override void Validate()
    {
        if (Minimum < 0 || Maximum > 63 || Minimum > Maximum)
            throw new ArgumentException("A Quality intervallum 0–63 között legyen, min ≤ max.");
    }
    protected override string Describe() => $"Q: {Minimum}–{Maximum}";
}

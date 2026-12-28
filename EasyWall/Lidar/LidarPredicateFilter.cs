namespace EasyWall.Lidar;

/// <summary>A publikus egyszerű delegáltat az átalakításra is képes láncba illeszti.</summary>
internal sealed class LidarPredicateFilter(LidarPointFilter predicate) : ILidarPointFilter
{
    internal LidarPointFilter Predicate { get; } = predicate;
    public bool Accept(ref LidarPoint point) => Predicate(point);
}

namespace EasyWall.Lidar;

/// <summary>Legfeljebb 100 térbeli találati csoport ismétlődéseit szűri.
/// A csoport középpontja az első pont; a továbbított koordináta mindig az aktuális eredeti ConvertedX/Y.</summary>
public sealed class LidarCutCountFilter : LidarConfiguredFilter
{
    public override string Name => "CutCount";
    public int MaxDistance { get; set; } = 100;
    public double MaxTimeDiff { get; set; } = 1;
    // Futásidejű, nem mentendő cache. Új munkamenetben az előző találatok ideje nem érvényes.
    private readonly List<(double X, double Y, DateTimeOffset Last)> _hits = new(100);
    protected override bool Process(ref LidarPoint point)
    {
        double x = point.ConvertedX, y = point.ConvertedY;
        if (point.DistanceMillimeters <= 0 || !double.IsFinite(x) || !double.IsFinite(y)) return false;
        int index = -1;
        double nearest = (double)MaxDistance * MaxDistance;
        for (int i = 0; i < _hits.Count; i++)
        {
            var hit = _hits[i];
            double d = (x - hit.X) * (x - hit.X) + (y - hit.Y) * (y - hit.Y);
            if (d <= nearest) { index = i; nearest = d; }
        }
        if (index >= 0)
        {
            var hit = _hits[index];
            if ((point.Timestamp - hit.Last).TotalSeconds < MaxTimeDiff) return false;
            _hits[index] = (hit.X, hit.Y, point.Timestamp);
            return true;
        }
        if (_hits.Count >= 100)
        {
            int oldest = 0;
            for (int i = 1; i < _hits.Count; i++) if (_hits[i].Last < _hits[oldest].Last) oldest = i;
            _hits.RemoveAt(oldest);
        }
        _hits.Add((x, y, point.Timestamp));
        return true;
    }
    public override void Validate()
    {
        if (MaxDistance < 0 || !double.IsFinite(MaxTimeDiff) || MaxTimeDiff < 0)
            throw new ArgumentException("A CutCount távolság és idő nem lehet negatív.");
    }
    protected override string Describe() => $"{MaxDistance} mm · {MaxTimeDiff:0.###} s · {_hits.Count}/100";
}

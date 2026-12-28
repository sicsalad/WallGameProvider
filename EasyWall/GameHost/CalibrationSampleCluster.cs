namespace EasyWall.GameHost;

/// <summary>A tanítási pont mintáinak térbeli keresőmátrixa. Minden minta középpontjára
/// megszámoljuk a megadott szélességű/magasságú téglalapba eső mintákat.
/// A legsűrűbb környezet koordinátáinak átlaga lesz a mérés eredménye.
/// Nem kerekítjük a valódi mm-koordinátákat a mátrix cellahatáraira.</summary>
public sealed class CalibrationSampleCluster
{
    private sealed class Sample(double x, double y)
    {
        public readonly double X = x, Y = y;
        public int Count = 1;
        public double SumX = x, SumY = y;
    }
    private const int Capacity = 10_000;
    private readonly double _width, _height;
    private readonly List<Sample> _samples = new();
    private readonly Dictionary<(long X, long Y), List<Sample>> _cells = new();
    private Sample? _best;
    public CalibrationSampleCluster(int widthMm, int heightMm)
    {
        if (widthMm <= 0 || heightMm <= 0) throw new ArgumentOutOfRangeException(nameof(widthMm));
        _width = widthMm; _height = heightMm;
    }
    public int TotalCount => _samples.Count;
    public int BestCount => _best?.Count ?? 0;
    public (double X, double Y)? Average => _best is { } b ? (b.SumX / b.Count, b.SumY / b.Count) : null;

    public void Add(double x, double y)
    {
        if (!double.IsFinite(x) || !double.IsFinite(y)) return;
        // A ritka, tartós háttérzaj ne növelhesse korlátlanul a memóriát.
        // Ha 10 000 minta sem volt elegendő, az utolsó 9 000 mintával folytatjuk.
        if (_samples.Count == Capacity)
        {
            var retained = _samples.Skip(1000).Select(s => (s.X, s.Y)).ToArray();
            _samples.Clear(); _cells.Clear(); _best = null;
            foreach (var p in retained) Insert(p.X, p.Y);
        }
        Insert(x, y);
    }

    private void Insert(double x, double y)
    {
        var sample = new Sample(x, y);
        var cell = ((long)Math.Floor(x / _width), (long)Math.Floor(y / _height));
        // A téglalap fél szélességű és fél magasságú környezetébe csak a
        // saját és a szomszédos cellákból kerülhet pont. A cella csak gyorsítóindex.
        for (long cx = cell.Item1 - 1; cx <= cell.Item1 + 1; cx++)
        for (long cy = cell.Item2 - 1; cy <= cell.Item2 + 1; cy++)
        {
            if (!_cells.TryGetValue((cx, cy), out var neighbors)) continue;
            foreach (var other in neighbors)
            {
                if (Math.Abs(other.X - x) > _width / 2 || Math.Abs(other.Y - y) > _height / 2) continue;
                other.Count++; other.SumX += x; other.SumY += y;
                sample.Count++; sample.SumX += other.X; sample.SumY += other.Y;
                if (_best is null || other.Count > _best.Count) _best = other;
            }
        }
        if (!_cells.TryGetValue(cell, out var bucket)) _cells[cell] = bucket = new();
        bucket.Add(sample);
        _samples.Add(sample);
        if (_best is null || sample.Count > _best.Count) _best = sample;
    }
}

namespace EasyWall.Lidar;

/// <summary>A szonár köztes rétegeinek WPF-től független, korlátos pufferelése.
/// Egy fordulat határát a nyers mérés adja, még akkor is, ha az összes pont kiesik.
/// A hívó ugyanazzal a rövid zárral védi, mint a nyers szonár puffereit.</summary>
internal sealed class LidarFilterSweepBuffer(int capacity)
{
    private ILidarPointFilter[]? _chain;
    private List<LidarPoint>[] _current = [];
    private LidarPoint[][] _previous = [];

    /// <summary>Csak az azonos láncpillanatképhez tartozó mérések kerülhetnek egy rétegbe.</summary>
    public bool EnsureChain(ILidarPointFilter[] chain)
    {
        if (ReferenceEquals(_chain, chain)) return false;
        _chain = chain;
        _current = chain.Select(_ => new List<LidarPoint>()).ToArray();
        _previous = chain.Select(_ => Array.Empty<LidarPoint>()).ToArray();
        return true;
    }

    public void BeginPoint(ILidarPointFilter[] chain, bool newSweep)
    {
        if (EnsureChain(chain) || !newSweep) return;
        for (int i=0; i<_current.Length; i++)
        {
            _previous[i] = _current[i].ToArray();
            _current[i].Clear();
        }
    }

    /// <summary>A késve érkező régi lánc köztes eredményét eldobjuk, nem keverjük az új sorrenddel.</summary>
    public bool Append(ILidarPointFilter[] chain, int stage, LidarPoint point)
    {
        if (!ReferenceEquals(_chain, chain) || (uint)stage >= (uint)_current.Length
            || _current[stage].Count >= capacity) return false;
        _current[stage].Add(point);
        return true;
    }

    /// <summary>Csak a kirajzolandó réteget másoljuk ki, legfeljebb az aktuális és előző fordulatot.</summary>
    public (LidarPoint[] Previous, LidarPoint[] Current) Read(ILidarPointFilter[] chain, int stage)
    {
        if (!ReferenceEquals(_chain,chain) || (uint)stage >= (uint)_current.Length) return ([],[]);
        return (_previous[stage], _current[stage].ToArray());
    }

    public void Clear()
    {
        _chain = null;
        _current = [];
        _previous = [];
    }
}

namespace EasyWall.Lidar;

/// <summary>A nyers mérésekből X/Y koordinátás eseményt előállító, sorrendtartó szűrőlánc.
/// Minden nyers pontot feldolgoz, a szűrők hozzáadási sorrendben futnak.
/// Csak az összes szűrőn átjutott pont vált ki szűrt eseményt.</summary>
public sealed class LidarPointFilterPipeline
{
    /// <summary>A szűrők hozzáadását és eltávolítását sorosítja. A mérőszál nem tartja ezt a zárat.</summary>
    private readonly object _filterGate = new();
    /// <summary>Változtathatatlan tömbpillanatkép, amelyet módosításkor új tömbbel cserélünk le.</summary>
    private LidarPointFilter[] _filters = [];
    /// <summary>A kivételt dobó szűrők miatt elutasított pontok száma.</summary>
    private long _filterErrorCount;
    /// <summary>Az utolsó szűrőhiba rövid leírása.</summary>
    private string? _lastFilterError;

    /// <summary>A jelenleg regisztrált szűrők független másolata, végrehajtási sorrendben.</summary>
    public IReadOnlyList<LidarPointFilter> Filters => Array.AsReadOnly(Volatile.Read(ref _filters));

    /// <summary>Szűrőhibák száma; kivételt dobó szűrő esetén az adott pont nem jut tovább.</summary>
    public long FilterErrorCount => Interlocked.Read(ref _filterErrorCount);

    /// <summary>Az utolsó szűrőhiba üzenete; hiba hiányában null.</summary>
    public string? LastFilterError => Volatile.Read(ref _lastFilterError);

    /// <summary>Az összes szűrőn átjutott X/Y koordinátás pont eseménye a mérőszálon.</summary>
    public event EventHandler<LidarPointXYEventArgs>? FilteredPointReceived;

    /// <summary>A szűrőt a lánc végére fűzi. Azonos delegált ismételt regisztrálása nem módosítja a sorrendet.
    /// A változás a következő feldolgozandó ponttól érvényes.</summary>
    public bool AddFilter(LidarPointFilter filter)
    {
        ArgumentNullException.ThrowIfNull(filter);
        // Egy több függvényt tartalmazó multicast delegate csak az utolsó visszatérési értéket adná.
        // Minden szűrőt önálló láncszemként kell regisztrálni.
        if (filter.GetInvocationList().Length != 1)
            throw new ArgumentException("Egyszerre egy szűrőfüggvényt regisztrálj.", nameof(filter));
        lock (_filterGate)
        {
            if (Array.IndexOf(_filters, filter) >= 0) return false;
            LidarPointFilter[] next = [.. _filters, filter];
            Volatile.Write(ref _filters, next);
            return true;
        }
    }

    /// <summary>Állapotot tároló szűrőobjektum regisztrálása; ugyanazt az objektumot a RemoveFilter-rel lehet eltávolítani.</summary>
    public bool AddFilter(ILidarPointFilter filter)
    {
        ArgumentNullException.ThrowIfNull(filter);
        return AddFilter(filter.Accept);
    }

    /// <summary>Eltávolítja a korábban hozzáadott szűrőt; a többi relatív sorrendje megmarad.</summary>
    public bool RemoveFilter(LidarPointFilter filter)
    {
        ArgumentNullException.ThrowIfNull(filter);
        lock (_filterGate)
        {
            int index = Array.IndexOf(_filters, filter);
            if (index < 0) return false;
            var next = new LidarPointFilter[_filters.Length - 1];
            Array.Copy(_filters, 0, next, 0, index);
            Array.Copy(_filters, index + 1, next, index, _filters.Length - index - 1);
            Volatile.Write(ref _filters, next);
            return true;
        }
    }

    /// <summary>A korábban regisztrált szűrőobjektum eltávolítása, az eredeti objektumpéldány alapján.</summary>
    public bool RemoveFilter(ILidarPointFilter filter)
    {
        ArgumentNullException.ThrowIfNull(filter);
        return RemoveFilter(filter.Accept);
    }

    /// <summary>Az összes szűrőt eltávolítja. Ettől kezdve minden nyers pont átjut a láncon.</summary>
    public void ClearFilters()
    {
        lock (_filterGate) Volatile.Write(ref _filters, Array.Empty<LidarPointFilter>());
    }

    /// <summary>A vezérlő minden nyers pontja után fut, akkor is, ha a nyers eseményre senki nem iratkozott fel.
    /// A pillanatkép sorrendjében vizsgálja a pontot; az első hamis eredmény vagy szűrőhiba megállítja a láncot.
    /// A szűrő és eseménykezelő kivételei nem állíthatják le a fizikai szkennelést.</summary>
    internal void Process(object sender, LidarPoint point)
    {
        var filters = Volatile.Read(ref _filters);
        var e = new LidarPointXYEventArgs(point);

        foreach (var filter in filters)
        {
            try
            {
                if (!filter(e)) return;
            }
            catch (Exception ex)
            {
                Volatile.Write(ref _lastFilterError, ex.Message);
                Interlocked.Increment(ref _filterErrorCount);
                return;
            }
        }

        var handlers = FilteredPointReceived;
        if (handlers is null) return;
        foreach (EventHandler<LidarPointXYEventArgs> handler in handlers.GetInvocationList())
        {
            try { handler(sender, e); }
            catch (Exception) { }
        }
    }
}

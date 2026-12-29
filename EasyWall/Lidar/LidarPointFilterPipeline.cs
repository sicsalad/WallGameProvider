namespace EasyWall.Lidar;

/// <summary>Sorrendtartó szűrőlánc; az eredeti pont másolatát kapja, a nyers eseményt nem módosítja.</summary>
public sealed class LidarPointFilterPipeline
{
    // A módosításokat sorosítjuk, az olvasó változtathatatlan tömbpillanatképpel dolgozik.
    private readonly object _gate = new();
    private ILidarPointFilter[] _filters = [];
    private long _filterErrorCount;
    private string? _lastFilterError;
    public IReadOnlyList<ILidarPointFilter> Filters => Array.AsReadOnly(Volatile.Read(ref _filters));
    // Belső, nem módosíthatóként kezelt tömbpillanatkép; pontonként nem allokálunk listát.
    internal ILidarPointFilter[] CurrentSnapshot => Volatile.Read(ref _filters);
    public long FilterErrorCount => Interlocked.Read(ref _filterErrorCount);
    public string? LastFilterError => Volatile.Read(ref _lastFilterError);
    // A feliratkozók tömbjét csak fel-/leiratkozáskor építjük újra, nem minden pontnál.
    private EventHandler<LidarPointEventArgs>? _filteredEvent;
    private Delegate[] _filteredSubscribers = [];
    public event EventHandler<LidarPointEventArgs>? FilteredPointReceived
    {
        add { lock (_gate) { _filteredEvent += value; Volatile.Write(ref _filteredSubscribers, _filteredEvent?.GetInvocationList() ?? []); } }
        remove { lock (_gate) { _filteredEvent -= value; Volatile.Write(ref _filteredSubscribers, _filteredEvent?.GetInvocationList() ?? []); } }
    }

    // A kezelő csak nyitott állapotban iratkozik fel. Értéktípusú pontokat adunk át,
    // a feliratkozók tömbjét nem építjük újra a mérési ciklusban.
    private Action<ILidarPointFilter[], int, LidarPoint>? _stageEvent;
    private Action<ILidarPointFilter[], int, LidarPoint>[] _stageSubscribers = [];
    /// <summary>Az egyes láncszemek által elfogadott pont az adott szűrő UTÁNI állapotában.
    /// A snapshot a feldolgozás sorrendjét azonosítja, az index nullától indul.
    /// Egy későbbi elutasítás nem vonja vissza a már átadott köztes eredményt.</summary>
    internal event Action<ILidarPointFilter[], int, LidarPoint>? StagePointReceived
    {
        add { lock (_gate) { _stageEvent += value; Volatile.Write(ref _stageSubscribers,
            _stageEvent?.GetInvocationList().Cast<Action<ILidarPointFilter[], int, LidarPoint>>().ToArray() ?? []); } }
        remove { lock (_gate) { _stageEvent -= value; Volatile.Write(ref _stageSubscribers,
            _stageEvent?.GetInvocationList().Cast<Action<ILidarPointFilter[], int, LidarPoint>>().ToArray() ?? []); } }
    }

    /// <summary>Egyszerű predikátum regisztrálása; azonos delegált nem kerül be kétszer.</summary>
    public bool AddFilter(LidarPointFilter filter)
    {
        ArgumentNullException.ThrowIfNull(filter);
        if (filter.GetInvocationList().Length != 1) throw new ArgumentException("Egyetlen szűrőfüggvény szükséges.");
        lock (_gate)
        {
            if (_filters.OfType<LidarPredicateFilter>().Any(x => x.Predicate == filter)) return false;
            return AddFilter(new LidarPredicateFilter(filter));
        }
    }

    /// <summary>Szűrőobjektum hozzáadása a lánc végéhez.</summary>
    public bool AddFilter(ILidarPointFilter filter)
    {
        ArgumentNullException.ThrowIfNull(filter);
        lock (_gate)
        {
            if (_filters.Any(x => ReferenceEquals(x, filter))) return false;
            ILidarPointFilter[] next = [.. _filters, filter];
            Volatile.Write(ref _filters, next);
            return true;
        }
    }

    public bool RemoveFilter(LidarPointFilter filter)
    {
        lock (_gate)
        {
            var match = _filters.OfType<LidarPredicateFilter>().FirstOrDefault(x => x.Predicate == filter);
            return match is not null && RemoveFilter(match);
        }
    }

    public bool RemoveFilter(ILidarPointFilter filter)
    {
        lock (_gate)
        {
            int index = Array.FindIndex(_filters, x => ReferenceEquals(x, filter));
            if (index < 0) return false;
            Volatile.Write(ref _filters, _filters.Where((_, i) => i != index).ToArray());
            return true;
        }
    }

    /// <summary>Kicserél egy láncszemet, a többi helyét és állapotát megtartva.</summary>
    public bool ReplaceFilter(ILidarPointFilter oldFilter, ILidarPointFilter newFilter)
    {
        ArgumentNullException.ThrowIfNull(newFilter);
        lock (_gate)
        {
            int index = Array.FindIndex(_filters, x => ReferenceEquals(x, oldFilter));
            if (index < 0 || _filters.Any(x => ReferenceEquals(x, newFilter))) return false;
            var next = _filters.ToArray();
            next[index] = newFilter;
            Volatile.Write(ref _filters, next);
            return true;
        }
    }

    /// <summary>Áthelyezés a végleges indexre, anélkül, hogy a szűrő tanult állapotát elveszítenénk.</summary>
    public bool MoveFilter(int from, int to)
    {
        lock (_gate)
        {
            if (from < 0 || from >= _filters.Length || to < 0 || to >= _filters.Length) return false;
            var next = _filters.ToList();
            var filter = next[from];
            next.RemoveAt(from);
            next.Insert(to, filter);
            Volatile.Write(ref _filters, next.ToArray());
            return true;
        }
    }

    /// <summary>Konfiguráció betöltésekor a teljes láncot egyszerre cseréli.</summary>
    public void SetFilters(IEnumerable<ILidarPointFilter> filters)
    {
        var next = filters.ToArray();
        if (next.Any(x => x is null) || next.Distinct(ReferenceEqualityComparer.Instance).Count() != next.Length)
            throw new ArgumentException("Null vagy ismételt szűrőpéldány.");
        lock (_gate) Volatile.Write(ref _filters, next);
    }

    public void ClearFilters() => SetFilters([]);

    /// <summary>New physical placement: publish one new snapshot, not partially reset live filters.
    /// The raw background is retained only after the current wizard has just learned it.</summary>
    internal void ResetPlacement(IEnumerable<ILidarPointFilter> filters, bool keepFreshBackground=false)
    {
        var next=filters.Select(f=>
        {
            if (f is not LidarConfiguredFilter configured) return f;
            var copy=configured.Snapshot();
            switch (copy)
            {
                case LidarGeometricThresholdFilter g when !keepFreshBackground:
                    g.SetStatus(LidarThresholdStatus.Empty); break;
                case LidarThresholdFilter t when !keepFreshBackground:
                    t.SetStatus(LidarThresholdStatus.Empty); break;
                case LidarConverterFilter c:
                    c.SetStatus(LidarConverterStatus.Empty); break;
                case LidarCalibrationFilter k:
                    k.Enabled=false; k.Points=[]; k.DisplayId=null; k.DisplayOrientationDegrees=null; break;
                case LidarWindowFilter w:
                    w.MinimumX=w.MinimumY=LidarWindowFilter.MinimumLimit;
                    w.MaximumX=w.MaximumY=LidarWindowFilter.MaximumLimit; break;
                // Snapshot also clears CutCount's non-persisted hit cache.
            }
            return (ILidarPointFilter)copy;
        }).ToArray();
        SetFilters(next);
    }

    /// <summary>Az első elutasítás vagy kivétel megállítja a láncot; minden továbbjutó pont egyetlen eseményt vált ki.</summary>
    internal void Process(object sender, LidarPoint point)
    {
        var original = point;
        var snapshot = CurrentSnapshot;
        var stageHandlers = Volatile.Read(ref _stageSubscribers);
        for (int i = 0; i < snapshot.Length; i++)
        {
            try
            {
                if (!snapshot[i].Accept(ref point)) return;
                // Egy saját szűrő sem írhatja át a fizikai mérést.
                if (!point.SameMeasurement(original))
                    throw new InvalidOperationException("A szűrő megváltoztatta a nyers mérést.");
            }
            catch (Exception ex)
            {
                Volatile.Write(ref _lastFilterError, ex.Message);
                Interlocked.Increment(ref _filterErrorCount);
                return;
            }
            if (stageHandlers.Length != 0)
            {
                if (!ReferenceEquals(snapshot,CurrentSnapshot)) return;
                foreach (var handler in stageHandlers)
                    try { handler(snapshot, i, point); } catch (Exception) { }
            }
        }
        if (!ReferenceEquals(snapshot,CurrentSnapshot)) return;
        var handlers = Volatile.Read(ref _filteredSubscribers);
        if (handlers.Length == 0) return;
        var e = new LidarPointEventArgs(point) { FilterSnapshot = snapshot };
        foreach (EventHandler<LidarPointEventArgs> handler in handlers)
        {
            try { handler(sender, e); }
            catch (Exception) { }
        }
    }
}

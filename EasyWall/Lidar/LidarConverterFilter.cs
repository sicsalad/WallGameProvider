namespace EasyWall.Lidar;

/// <summary>Négy, egymástól független tengelyreferencia tanításával lineáris X/Y koordinátaátalakítást végez.
/// A tanult adatok JSON-ban megmaradnak, az eredeti fizikai mérés változatlan.</summary>
public sealed class LidarConverterFilter : LidarConfiguredFilter
{
    public override string Name => "Converter";
    [System.Text.Json.Serialization.JsonInclude]
    public LidarConverterStatus Status { get => _status; private set => _status = value; }
    private volatile LidarConverterStatus _status;
    public int Tolerance { get; set; } = 10;
    // A tengelyenkénti lineáris együtthatók csak paramétermódosításkor számolódnak újra.
    private bool _coefficientsDirty = true;
    private double _scaleX, _scaleY;
    private double _refX1;
    public double RefX1 { get => _refX1; set { _refX1 = value; _coefficientsDirty = true; } }
    private double _refX2 = 1000;
    public double RefX2 { get => _refX2; set { _refX2 = value; _coefficientsDirty = true; } }
    private double _refY1;
    public double RefY1 { get => _refY1; set { _refY1 = value; _coefficientsDirty = true; } }
    private double _refY2 = 1000;
    public double RefY2 { get => _refY2; set { _refY2 = value; _coefficientsDirty = true; } }
    public Queue<double> SamplesX1 { get; set; } = new();
    public Queue<double> SamplesX2 { get; set; } = new();
    public Queue<double> SamplesY1 { get; set; } = new();
    public Queue<double> SamplesY2 { get; set; } = new();
    public long CountX1 { get; set; }
    public long CountX2 { get; set; }
    public long CountY1 { get; set; }
    public long CountY2 { get; set; }
    private double? _learnedX1;
    public double? LearnedX1 { get => _learnedX1; set { _learnedX1 = value; _coefficientsDirty = true; } }
    private double? _learnedX2;
    public double? LearnedX2 { get => _learnedX2; set { _learnedX2 = value; _coefficientsDirty = true; } }
    private double? _learnedY1;
    public double? LearnedY1 { get => _learnedY1; set { _learnedY1 = value; _coefficientsDirty = true; } }
    private double? _learnedY2;
    public double? LearnedY2 { get => _learnedY2; set { _learnedY2 = value; _coefficientsDirty = true; } }

    /// <summary>Az adott referencia utolsó 1000 érvényes mintáját őrzi. Új get mód választásakor a gyűjtés folytatódik.</summary>
    private static void Remember(Queue<double> samples, double coordinate)
    {
        if (samples.Count >= 1000) samples.Dequeue();
        samples.Enqueue(coordinate);
    }

    /// <summary>A tolerance szélességű [k*tolerance, (k+1)*tolerance) intervallumok közül
    /// a legnépesebb átlagát veszi. Döntetlennél a kisebb koordinátájú rekesz nyer.</summary>
    private double? Learn(Queue<double> samples) => samples.Count == 0 ? null
        : samples.GroupBy(x => Math.Floor(x / Tolerance)).OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key).First().Average();

    public void SetStatus(LidarConverterStatus status) => Edit(() =>
    {
        if (status == LidarConverterStatus.Empty)
        {
            SamplesX1.Clear(); SamplesX2.Clear(); SamplesY1.Clear(); SamplesY2.Clear();
            CountX1 = CountX2 = CountY1 = CountY2 = 0;
            LearnedX1 = LearnedX2 = LearnedY1 = LearnedY2 = null;
        }
        if (status == LidarConverterStatus.Stable)
        {
            if (Tolerance <= 0) throw new ArgumentException("A tolerance legyen pozitív.");
            LearnedX1 = Learn(SamplesX1); LearnedX2 = Learn(SamplesX2);
            LearnedY1 = Learn(SamplesY1); LearnedY2 = Learn(SamplesY2);
        }
        if (status == LidarConverterStatus.Active) ValidateActive();
        Status = status;
    });

    protected override bool Process(ref LidarPoint point)
    {
        if (Status is LidarConverterStatus.Empty or LidarConverterStatus.Stable) return true;
        var (x, y) = point.GetConvertedXY();
        if (Status == LidarConverterStatus.Active)
        {
            // Normalizálás a két megtanult tengelyvégpont közé (0...1), majd a megadott referencia-tartományra.
            // A képlet a tartományon kívüli pontokat is lineárisan extrapolálja; fordított tengely is megengedett.
            if (_coefficientsDirty)
            {
                ValidateActive();
                _scaleX = (RefX2 - RefX1) / (LearnedX2!.Value - LearnedX1!.Value);
                _scaleY = (RefY2 - RefY1) / (LearnedY2!.Value - LearnedY1!.Value);
                _coefficientsDirty = false;
            }
            point = point.WithConverted(RefX1 + (x - LearnedX1!.Value) * _scaleX,
                RefY1 + (y - LearnedY1!.Value) * _scaleY);
            return true;
        }
        if (point.DistanceMillimeters <= 0 || !double.IsFinite(x) || !double.IsFinite(y)) return true;
        switch (Status)
        {
            case LidarConverterStatus.GetX1: Remember(SamplesX1, x); CountX1++; break;
            case LidarConverterStatus.GetX2: Remember(SamplesX2, x); CountX2++; break;
            case LidarConverterStatus.GetY1: Remember(SamplesY1, y); CountY1++; break;
            case LidarConverterStatus.GetY2: Remember(SamplesY2, y); CountY2++; break;
        }
        return true;
    }

    internal (double X,double Y) TransformForDisplay(double x,double y)
    {
        lock (FilterGate)
        {
            if (Status!=LidarConverterStatus.Active || LearnedX1 is not double x1 || LearnedX2 is not double x2
                || LearnedY1 is not double y1 || LearnedY2 is not double y2
                || Math.Abs(x2-x1)<1e-9 || Math.Abs(y2-y1)<1e-9) return (x,y);
            return (RefX1+(x-x1)*(RefX2-RefX1)/(x2-x1),RefY1+(y-y1)*(RefY2-RefY1)/(y2-y1));
        }
    }

    private void ValidateActive()
    {
        if (LearnedX1 is not double x1 || LearnedX2 is not double x2 || LearnedY1 is not double y1 || LearnedY2 is not double y2
            || !double.IsFinite(x1) || !double.IsFinite(x2) || !double.IsFinite(y1) || !double.IsFinite(y2)
            || Math.Abs(x2 - x1) < 1e-9 || Math.Abs(y2 - y1) < 1e-9)
            throw new ArgumentException("Active előtt mind a négy referencia tanítása és két különböző tengelyvégpont szükséges.");
    }

    public override void Validate()
    {
        if (!Enum.IsDefined(Status) || Tolerance <= 0 || !new[] { RefX1, RefX2, RefY1, RefY2 }.All(double.IsFinite))
            throw new ArgumentException("Érvénytelen Converter paraméter.");
        foreach (var samples in new[] { SamplesX1, SamplesX2, SamplesY1, SamplesY2 })
            if (samples is null || samples.Count > 1000 || samples.Any(x => !double.IsFinite(x)))
                throw new ArgumentException("Érvénytelen Converter mintapuffer.");
        if (Status == LidarConverterStatus.Active) ValidateActive();
    }
    protected override string Describe() => $"{Status} · X1 {CountX1} ({LearnedX1?.ToString("F1") ?? "–"}) · X2 {CountX2} ({LearnedX2?.ToString("F1") ?? "–"}) · Y1 {CountY1} ({LearnedY1?.ToString("F1") ?? "–"}) · Y2 {CountY2} ({LearnedY2?.ToString("F1") ?? "–"})";
}

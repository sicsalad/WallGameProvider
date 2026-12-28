namespace EasyWall.Lidar;

/// <summary>A már konvertált koordinátarendszer tengelypárhuzamos téglalapján belüli
/// pontokat engedi tovább. Sem az eredeti, sem a konvertált koordinátát nem módosítja.</summary>
public sealed class LidarWindowFilter : LidarConfiguredFilter
{
    public override string Name => "Window";

    /// <summary>A megadható határértékek alsó határa milliméterben.</summary>
    public const int MinimumLimit = -12000;
    /// <summary>A megadható határértékek felső határa milliméterben.</summary>
    public const int MaximumLimit = 12000;

    /// <summary>A téglalap bal széle, beleértve a határt (mm).</summary>
    public int MinimumX { get; set; } = 100;
    /// <summary>A téglalap jobb széle, beleértve a határt (mm).</summary>
    public int MaximumX { get; set; } = 8000;
    /// <summary>A téglalap felső széle, beleértve a határt (mm).</summary>
    public int MinimumY { get; set; } = 100;
    /// <summary>A téglalap alsó széle, beleértve a határt (mm).</summary>
    public int MaximumY { get; set; } = 8000;

    /// <summary>Mindkét tengelyen a zárt intervallumon belüli pontok maradnak meg.
    /// A megelőző szűrők eredményét vizsgálja, nem a nyers X/Y-t.
    /// A nem véges koordináták is kiesnek.</summary>
    protected override bool Process(ref LidarPoint point)
    {
        double x = point.ConvertedX, y = point.ConvertedY;
        return x >= MinimumX && x <= MaximumX && y >= MinimumY && y <= MaximumY;
    }

    /// <summary>Mentés és betöltés előtt ellenőrzi a négy határt és az intervallumok sorrendjét.</summary>
    public override void Validate()
    {
        if (MinimumX < MinimumLimit || MaximumX > MaximumLimit || MinimumX > MaximumX
            || MinimumY < MinimumLimit || MaximumY > MaximumLimit || MinimumY > MaximumY)
            throw new ArgumentException("Window: a határok -12000 és +12000 mm között legyenek, tengelyenként minimum ≤ maximum.");
    }

    protected override string Describe() => $"X: {MinimumX}–{MaximumX} mm · Y: {MinimumY}–{MaximumY} mm";
}

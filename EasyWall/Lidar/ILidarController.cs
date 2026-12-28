namespace EasyWall.Lidar;

/// <summary>Az új LiDAR használati szerződése; nincs közvetlen kapcsolat a korábbi vezérlővel.</summary>
public interface ILidarController : IAsyncDisposable
{
    /// <summary>A kiválasztott vagy korábban csatlakoztatott eszköz információi.</summary>
    ILidarInfo? Info { get; }
    /// <summary>A jelenlegi állapot független pillanatképe.</summary>
    ILidarState State { get; }
    /// <summary>Minden dekódolt mérés eseménye a háttérszálról; az adatgyűjtéstől függetlenül.</summary>
    event EventHandler<LidarPointEventArgs>? PointReceived;
    /// <summary>A vezérlőhöz tartozó, dinamikusan szerkeszthető, sorrendtartó pontszűrőlánc.</summary>
    LidarPointFilterPipeline PointFilters { get; }
    /// <summary>Az összes szűrőn átjutott, X/Y koordinátával kiegészített pontok eseménye.
    /// A nyers PointReceived után fut, az adatgyűjtési üzemmódtól függetlenül.</summary>
    event EventHandler<LidarPointEventArgs>? FilteredPointReceived;
    /// <summary>Lezárja a régi munkamenetet, betölti a rendezett szűrőket, és a profil alapján újraindítja a hardvert.</summary>
    Task<IReadOnlyList<LidarCommandResult>> ApplyConfigAsync(LidarConfig config, CancellationToken cancellationToken = default);
    /// <summary>Végrehajt egy parancsot, visszaadja az eredményt, és az opcionális callbacket egyszer meghívja.
    /// A callback aszinkron, a vezérlési zároláson kívül fut. A megszakítás csak a parancs végrehajtására vonatkozik.</summary>
    Task<LidarCommandResult> Command(
        LidarCommand command,
        IReadOnlyDictionary<LidarCommandArgument, string>? arguments = null,
        Func<LidarCommandResult, Task>? onCompleted = null,
        CancellationToken cancellationToken = default);
}

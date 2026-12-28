namespace EasyWall.Lidar;

/// <summary>Az új LiDAR publikus vezérlője. A belső működést a LidarControllerBase biztosítja;
/// a külső felhasználó számára az eszközinformációt, állapotot, ponteseményt és a parancsfelületet teszi elérhetővé.</summary>
public sealed class LidarController : LidarControllerBase, ILidarController
{
    /// <summary>Az A1 standard soros kommunikációval létrehozott, kezdetben bontott vezérlő.</summary>
    public LidarController() { }

    /// <summary>Belső tesztelési konstruktor; a fizikai protokoll helyettesíthető hardver nélküli ellenőrzéshez.</summary>
    internal LidarController(ILidarTransport transport) : base(transport) { }

    /// <inheritdoc />
    public ILidarInfo? Info => InfoCore;

    /// <inheritdoc />
    public ILidarState State => StateCore;

    /// <inheritdoc />
    public event EventHandler<LidarPointEventArgs>? PointReceived
    {
        add => PointReceivedCore += value;
        remove => PointReceivedCore -= value;
    }

    /// <inheritdoc />
    public LidarPointFilterPipeline PointFilters => PointFiltersCore;

    /// <inheritdoc />
    public event EventHandler<LidarPointEventArgs>? FilteredPointReceived
    {
        add => PointFiltersCore.FilteredPointReceived += value;
        remove => PointFiltersCore.FilteredPointReceived -= value;
    }

    /// <inheritdoc />
    public Task<LidarCommandResult> Command(
        LidarCommand command,
        IReadOnlyDictionary<LidarCommandArgument, string>? arguments = null,
        Func<LidarCommandResult, Task>? onCompleted = null,
        CancellationToken cancellationToken = default)
        => CommandCoreAsync(command, arguments, onCompleted, cancellationToken);

    /// <inheritdoc />
    public Task<IReadOnlyList<LidarCommandResult>> ApplyConfigAsync(LidarConfig config, CancellationToken cancellationToken = default)
        => ApplyConfigCoreAsync(config, cancellationToken);

    /// <summary>Leállítja a szkennelést, a motort és végleg felszabadítja a fizikai kapcsolatot.</summary>
    public ValueTask DisposeAsync() => DisposeCoreAsync();
}

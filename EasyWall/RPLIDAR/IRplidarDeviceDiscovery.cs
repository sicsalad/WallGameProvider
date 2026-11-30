namespace EasyWall.RPLIDAR;

public interface IRplidarDeviceDiscovery
{
    Task<IReadOnlyList<RplidarDevice>> DiscoverAsync(CancellationToken cancellationToken = default);
}

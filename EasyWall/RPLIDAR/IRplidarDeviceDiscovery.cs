namespace EasyWall.RPLIDAR;

/// <summary>
/// A LiDAR-eszközök felderítésének platformtól független szerződése.
/// </summary>
public interface IRplidarDeviceDiscovery
{
    /// <summary>
    /// Megkeresi az elérhető és válasszal igazolt RPLIDAR eszközöket. A megszakítási jel megszüntetheti a keresést.
    /// </summary>
    Task<IReadOnlyList<RplidarDevice>> DiscoverAsync(CancellationToken cancellationToken = default);
}

namespace EasyWall.Lidar;

/// <summary>Egy befejezett parancs eredménye. A parancstól függően további típusos adatok is rendelkezésre állnak.</summary>
public sealed record LidarCommandResult(
    LidarCommand Command, bool Success, bool Cancelled, string Message,
    ILidarInfo? Info, ILidarState State,
    IReadOnlyList<LidarInfo>? Ports = null, IReadOnlyList<LidarPoint>? Points = null);

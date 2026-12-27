namespace EasyWall.Lidar;

/// <summary>Az utoljára lekért hardverállapot, hibakód és UTC időpont.</summary>
public sealed record LidarHealth(LidarHealthStatus Status, ushort ErrorCode, DateTimeOffset ReadAt);

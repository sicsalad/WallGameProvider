namespace EasyWall.Lidar;

/// <summary>A készülék GET_HEALTH válaszának állapotkódja.</summary>
public enum LidarHealthStatus : byte
{
    /// <summary>A készülék nem jelzett hibát.</summary>
    Good = 0,
    /// <summary>A készülék figyelmeztető állapotot jelzett.</summary>
    Warning = 1,
    /// <summary>A készülék hibát jelzett, nem indítunk scan-t.</summary>
    Error = 2
}

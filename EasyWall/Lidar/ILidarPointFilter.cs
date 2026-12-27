namespace EasyWall.Lidar;

/// <summary>Saját, akár állapotot is tároló pontszűrő osztályok szerződése.
/// A szűrés a nyers mérésből képzett X/Y koordinátás pontot kapja.</summary>
public interface ILidarPointFilter
{
    /// <summary>Igaz, ha a pont továbbengedhető; hamis esetén a következő szűrő már nem kapja meg.</summary>
    bool Accept(LidarPointXYEventArgs point);
}

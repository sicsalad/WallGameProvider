using EasyWall.Lidar;

/// <summary>Állapotot tároló osztályalapú szűrő tesztje.</summary>
sealed class TestPointFilter : ILidarPointFilter
{
    public int CallCount { get; private set; }

    public bool Accept(LidarPointXYEventArgs point)
    {
        CallCount++;
        return point.Point.DistanceMillimeters > 0;
    }
}

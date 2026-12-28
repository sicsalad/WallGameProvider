using EasyWall.Lidar;

/// <summary>Állapotot tároló osztályalapú szűrő tesztje.</summary>
sealed class TestPointFilter : ILidarPointFilter
{
    public int CallCount { get; private set; }

    public bool Accept(ref LidarPoint point)
    {
        CallCount++;
        return point.DistanceMillimeters > 0;
    }
}

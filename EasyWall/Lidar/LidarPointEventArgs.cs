namespace EasyWall.Lidar;

/// <summary>A mérőszál által közzétett egyedi pont eseményargumentuma.</summary>
public class LidarPointEventArgs(LidarPoint point) : EventArgs
{
    /// <summary>Az aktuális dekódolt mérés.</summary>
    public LidarPoint Point { get; } = point;
    /// <summary>A szűrt esemény pontos láncpillanatképe; a nyers eseménynél null.</summary>
    internal ILidarPointFilter[]? FilterSnapshot { get; init; }
}

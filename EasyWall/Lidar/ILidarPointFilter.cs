namespace EasyWall.Lidar;

/// <summary>Sorrendtartó pontszűrő; a konvertált koordinátákat módosíthatja, a nyers mérést nem.</summary>
public interface ILidarPointFilter
{
    /// <summary>Igaz esetén a (esetleg transzformált) pont továbbjut, hamis esetén kiesik.</summary>
    bool Accept(ref LidarPoint point);
}

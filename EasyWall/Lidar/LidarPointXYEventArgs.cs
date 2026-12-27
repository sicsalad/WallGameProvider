namespace EasyWall.Lidar;

/// <summary>A nyers mérési esemény X/Y koordinátákkal kiegészített, változtathatatlan változata.
/// Az origó a LiDAR középpontja: 0 fok a pozitív X, 90 fok a pozitív Y.
/// A koordináták milliméterben értendők, nem vetítési vagy kalibrált képernyőpixelek.</summary>
public sealed class LidarPointXYEventArgs : LidarPointEventArgs
{
    /// <summary>A mérés polárkoordinátájából derékszögű koordinátát számít.</summary>
    public LidarPointXYEventArgs(LidarPoint point) : base(point)
    {
        double radians = point.AngleDegrees * Math.PI / 180d;
        X = point.DistanceMillimeters * Math.Cos(radians);
        Y = point.DistanceMillimeters * Math.Sin(radians);
    }

    /// <summary>Az előjeles vízszintes LiDAR-koordináta milliméterben.</summary>
    public double X { get; }

    /// <summary>Az előjeles függőleges LiDAR-koordináta milliméterben.</summary>
    public double Y { get; }
}

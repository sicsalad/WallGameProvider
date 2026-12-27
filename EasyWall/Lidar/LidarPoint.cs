namespace EasyWall.Lidar;

/// <summary>Egy standard nyers mérés: szög fokban, távolság mm-ben, minőség, fordulatjel és UTC időbélyeg.
/// A nulla távolságú mérés is az adatfolyam része; nem bizonyít érvényes visszaverődést.</summary>
public readonly record struct LidarPoint(float AngleDegrees, float DistanceMillimeters, byte Quality,
    bool NewRevolution, DateTimeOffset Timestamp);

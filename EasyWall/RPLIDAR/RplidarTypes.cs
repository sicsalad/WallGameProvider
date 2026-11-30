namespace EasyWall.RPLIDAR;

public enum RplidarScanMode { Normal, Force, Express }
public enum RplidarConnectionState { Disconnected, Connected, Scanning, Disposed }
public enum RplidarHealthStatus : byte { Good = 0, Warning = 1, Error = 2 }
public sealed record RplidarHealth(RplidarHealthStatus Status, ushort ErrorCode, DateTimeOffset ReadAt);
public readonly record struct RplidarPoint(float AngleDegrees, float DistanceMillimeters, byte Quality, bool NewRevolution);

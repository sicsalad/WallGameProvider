namespace EasyWall.GameHost;

/// <summary>Egy fizikai poláris mintaközéppont és a hozzá tartozó vászonpixel (valamint a mintaszám).</summary>
public sealed record CalibrationMeasurement(int Number, double ScreenX, double ScreenY, float Angle, float Distance, int Samples);

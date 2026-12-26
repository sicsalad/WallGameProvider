namespace EasyWall.RPLIDAR;

/// <summary>
/// A mérőszál ponteseményének argumentuma, az egyetlen dekódolt mérési pontot csomagolja.
/// </summary>
/// <param name="point">Az eseményben közzétett dekódolt pont.</param>
public sealed class RplidarPointEventArgs(RplidarPoint point) : EventArgs
{
    /// <summary>
    /// Az eseményhez tartozó nyers távolságot, korrigált szöget, minőséget és fordulatjelzőt tartalmazó pont.
    /// </summary>
    public RplidarPoint Point { get; } = point;
}

/// <summary>Egy érvényes (pozitív távolságú) fordulatmérés: korrigált szög fokban, távolság milliméterben és UTC mérési idő. A teljes fordulat lezárásakor kerül a lekérdezhető pillanatképbe.</summary>
/// <param name="ActualAngle">A korrigált mérési szög fokban.</param>
/// <param name="DistanceMillimeters">Pozitív mért távolság milliméterben.</param>
/// <param name="Timestamp">A pont feldolgozásakor rögzített UTC időpont.</param>
public readonly record struct AngleMeasurement(
    float ActualAngle, float DistanceMillimeters, DateTimeOffset Timestamp);

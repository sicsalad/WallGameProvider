using EasyWall.RPLIDAR;

namespace EasyWall.GameHost;

/// <summary>Maps LiDAR Cartesian millimetres to screen pixels. 3 points: affine; 4 points: projective.
/// Reflection is encoded in the coefficients and must not be applied again.</summary>
public sealed class ProjectionCalibration
{
    private readonly double[] _x, _y;
    private readonly bool _projective;
    private ProjectionCalibration(double[] x, double[] y, bool projective)
    { _x = x; _y = y; _projective = projective; }
    public string Mode => _projective ? "Homográfia" : "Affin";
    public bool Mirrored => _x[0] * _y[1] - _x[1] * _y[0] < 0;
    public static ProjectionCalibration? TryCreate(IReadOnlyList<CalibrationMeasurement> points)
    {
        if (points.Count < 3) return null;
        var count = points.Count >= 4 ? 4 : 3;
        var rows = new List<(double[] A, double B)>();
        for (var i = 0; i < count; i++)
        {
            var p = points[i];
            var radians = p.Angle * Math.PI / 180d;
            var u = p.Distance * Math.Cos(radians);
            var v = p.Distance * Math.Sin(radians);
            if (count == 3)
            {
                rows.Add(([u, v, 1, 0, 0, 0], p.ScreenX));
                rows.Add(([0, 0, 0, u, v, 1], p.ScreenY));
            }
            else
            {
                rows.Add(([u, v, 1, 0, 0, 0, -p.ScreenX * u, -p.ScreenX * v], p.ScreenX));
                rows.Add(([0, 0, 0, u, v, 1, -p.ScreenY * u, -p.ScreenY * v], p.ScreenY));
            }
        }
        try
        {
            var solved = Solve(rows);
            return new ProjectionCalibration(solved[..3], solved[3..], count == 4);
        }
        catch (InvalidOperationException) { return null; }
    }
    public (double X, double Y)? Transform(float angle, float distance)
    {
        if (!float.IsFinite(angle) || !float.IsFinite(distance) || distance <= 0) return null;
        var rad = angle * Math.PI / 180d;
        var u = distance * Math.Cos(rad);
        var v = distance * Math.Sin(rad);
        var denominator = _projective ? _y[3] * u + _y[4] * v + 1 : 1;
        if (Math.Abs(denominator) < 1e-10) return null;
        var x = (_x[0] * u + _x[1] * v + _x[2]) / denominator;
        var y = (_y[0] * u + _y[1] * v + _y[2]) / denominator;
        return double.IsFinite(x) && double.IsFinite(y) ? (x, y) : null;
    }
    private static double[] Solve(List<(double[] A, double B)> rows)
    {
        var n = rows.Count;
        var m = new double[n, n + 1];
        for (var i = 0; i < n; i++)
        {
            for (var j = 0; j < n; j++) m[i, j] = rows[i].A[j];
            m[i, n] = rows[i].B;
        }
        for (var i = 0; i < n; i++)
        {
            var pivot = i;
            for (var k = i + 1; k < n; k++)
                if (Math.Abs(m[k, i]) > Math.Abs(m[pivot, i])) pivot = k;
            if (Math.Abs(m[pivot, i]) < 1e-9) throw new InvalidOperationException("Degenerate calibration.");
            for (var j = i; j <= n; j++) (m[i, j], m[pivot, j]) = (m[pivot, j], m[i, j]);
            var div = m[i, i];
            for (var j = i; j <= n; j++) m[i, j] /= div;
            for (var k = 0; k < n; k++)
            {
                if (k == i) continue;
                var factor = m[k, i];
                for (var j = i; j <= n; j++) m[k, j] -= factor * m[i, j];
            }
        }
        return Enumerable.Range(0, n).Select(i => m[i, n]).ToArray();
    }
}

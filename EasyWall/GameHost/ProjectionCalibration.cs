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
    /// <summary>Inverse screen pixel to LiDAR polar coordinate for sonar target preview.</summary>
    public (double Angle, double Distance)? Inverse(double screenX, double screenY)
    {
        var denominator = _projective
            ? (_x[0] - screenX * _y[3]) * (_y[1] - screenY * _y[4])
              - (_x[1] - screenX * _y[4]) * (_y[0] - screenY * _y[3])
            : _x[0] * _y[1] - _x[1] * _y[0];
        if (Math.Abs(denominator) < 1e-10) return null;
        var a = _x[0] - (_projective ? screenX * _y[3] : 0);
        var b = _x[1] - (_projective ? screenX * _y[4] : 0);
        var c = _y[0] - (_projective ? screenY * _y[3] : 0);
        var d = _y[1] - (_projective ? screenY * _y[4] : 0);
        var ex = screenX - _x[2];
        var ey = screenY - _y[2];
        var u = (ex * d - b * ey) / denominator;
        var v = (a * ey - ex * c) / denominator;
        var distance = Math.Sqrt(u * u + v * v);
        return double.IsFinite(distance) && distance > 0
            ? ((Math.Atan2(v, u) * 180 / Math.PI + 360) % 360, distance) : null;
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

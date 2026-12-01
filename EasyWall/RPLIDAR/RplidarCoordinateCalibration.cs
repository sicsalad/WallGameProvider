using System.IO;
using System.Text.Json;

namespace EasyWall.RPLIDAR;

/// <summary>Pairs a LiDAR polar hit with a user-supplied wall coordinate (in user units).</summary>
public sealed record RplidarCalibrationPoint(
    float AngleDegrees, float DistanceMillimeters, double X, double Y, int Number = 0);

public sealed record RplidarCalibrationProfile(
    string SerialNumber, int AngleDirection, float AngleOffsetDegrees,
    RplidarCalibrationPoint[] Points);

/// <summary>Least-squares affine mapping from LiDAR Cartesian millimetres to wall XY.</summary>
public sealed class RplidarCoordinateCalibration
{
    private readonly object _sync = new();
    private RplidarCalibrationPoint[] _points = [];
    private double[]? _xCoefficients, _yCoefficients;

    public bool IsCalibrated { get { lock (_sync) return _xCoefficients is not null; } }
    public IReadOnlyList<RplidarCalibrationPoint> GetPoints()
    {
        lock (_sync) return _points.ToArray();
    }

    public void Clear()
    {
        lock (_sync) { _points = []; _xCoefficients = _yCoefficients = null; }
    }

    public void SetPoints(IEnumerable<RplidarCalibrationPoint> points)
    {
        var list = points.ToArray();
        if (list.Length < 3) throw new ArgumentException("At least three reference points are required.");
        if (list.Any(p => !float.IsFinite(p.AngleDegrees) || !float.IsFinite(p.DistanceMillimeters)
            || p.DistanceMillimeters <= 0 || !double.IsFinite(p.X) || !double.IsFinite(p.Y)))
            throw new ArgumentException("Invalid reference point.");
        // Normal equations for x = a*u + b*v + c; y = d*u + e*v + f.
        var normal = new double[3, 3];
        var rhsX = new double[3];
        var rhsY = new double[3];
        foreach (var p in list)
        {
            var a = p.AngleDegrees * Math.PI / 180d;
            var vector = new[] { (double)p.DistanceMillimeters * Math.Cos(a),
                                 (double)p.DistanceMillimeters * Math.Sin(a), 1d };
            for (var i = 0; i < 3; i++)
            {
                rhsX[i] += vector[i] * p.X;
                rhsY[i] += vector[i] * p.Y;
                for (var j = 0; j < 3; j++) normal[i, j] += vector[i] * vector[j];
            }
        }
        var x = Solve(normal, rhsX);
        var y = Solve(normal, rhsY);
        lock (_sync) { _points = list; _xCoefficients = x; _yCoefficients = y; }
    }

    public (double X, double Y)? Transform(float angleDegrees, float distanceMillimeters)
    {
        if (!float.IsFinite(angleDegrees) || !float.IsFinite(distanceMillimeters) || distanceMillimeters <= 0)
            return null;
        lock (_sync)
        {
            if (_xCoefficients is null || _yCoefficients is null) return null;
            var radians = angleDegrees * Math.PI / 180d;
            var u = distanceMillimeters * Math.Cos(radians);
            var v = distanceMillimeters * Math.Sin(radians);
            return (_xCoefficients[0] * u + _xCoefficients[1] * v + _xCoefficients[2],
                    _yCoefficients[0] * u + _yCoefficients[1] * v + _yCoefficients[2]);
        }
    }

    private static double[] Solve(double[,] a, double[] b)
    {
        var m = new double[3, 4];
        for (var i = 0; i < 3; i++)
        {
            for (var j = 0; j < 3; j++) m[i, j] = a[i, j];
            m[i, 3] = b[i];
        }
        for (var i = 0; i < 3; i++)
        {
            var pivot = i;
            for (var k = i + 1; k < 3; k++)
                if (Math.Abs(m[k, i]) > Math.Abs(m[pivot, i])) pivot = k;
            if (Math.Abs(m[pivot, i]) < 1e-8)
                throw new InvalidOperationException("Reference points are collinear or too close together.");
            for (var j = i; j < 4; j++) (m[i, j], m[pivot, j]) = (m[pivot, j], m[i, j]);
            var factor = m[i, i];
            for (var j = i; j < 4; j++) m[i, j] /= factor;
            for (var k = 0; k < 3; k++)
            {
                if (k == i) continue;
                factor = m[k, i];
                for (var j = i; j < 4; j++) m[k, j] -= factor * m[i, j];
            }
        }
        return [m[0, 3], m[1, 3], m[2, 3]];
    }

    public static string ProfilePath(string serialNumber)
    {
        var safe = string.Concat(serialNumber.Where(char.IsLetterOrDigit));
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "EasyWall", "RPLIDAR", $"coordinates-{safe}.json");
    }

    public static void Save(string serialNumber, int direction, float offset,
        IReadOnlyList<RplidarCalibrationPoint> points)
    {
        var path = ProfilePath(serialNumber);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(new RplidarCalibrationProfile(
            serialNumber, direction, offset, points.ToArray())));
        File.Move(temp, path, true);
    }

    public static RplidarCalibrationProfile? TryLoad(string serialNumber)
    {
        var path = ProfilePath(serialNumber);
        return File.Exists(path)
            ? JsonSerializer.Deserialize<RplidarCalibrationProfile>(File.ReadAllText(path)) : null;
    }
}

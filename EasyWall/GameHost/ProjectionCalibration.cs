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
        if (points.Count < 3 || points.Any(p => !float.IsFinite(p.Angle) || !float.IsFinite(p.Distance)
            || p.Distance <= 0 || !double.IsFinite(p.ScreenX) || !double.IsFinite(p.ScreenY))) return null;
        // A négy sarkot leképező homográfia az első választás. Az ötödik ponttal
        // ellenőrizzük a hibát. A varázsló és a szűrő külön pontossági ellenőrzést végez.
        if (points.Count >= 4 && TrySolve(points.Take(4).ToArray(), true) is { } projective
            && IsUsable(projective, points)) return projective;

        // Elfajult négypontos modellnél még lehet érvényes affin leképezés.
        // Az összes nem kollineáris hármast kipróbáljuk, az összes ponton
        // legkisebb négyzetes hibát adó, invertálható modellt választjuk.
        ProjectionCalibration? best = null;
        var bestError = double.PositiveInfinity;
        for (int i=0; i<points.Count-2; i++)
        for (int j=i+1; j<points.Count-1; j++)
        for (int k=j+1; k<points.Count; k++)
        {
            var model = TrySolve([points[i],points[j],points[k]],false);
            if (model is null || !IsUsable(model,points)) continue;
            var error = points.Sum(p =>
            {
                var mapped = model.Transform(p.Angle,p.Distance)!.Value;
                return Math.Pow(mapped.X-p.ScreenX,2)+Math.Pow(mapped.Y-p.ScreenY,2);
            });
            if (double.IsFinite(error) && error < bestError) { best = model; bestError = error; }
        }
        return best;
    }
    // 30 pixel eltérés 1280×800 referenciaátlón, más felbontásnál arányosan.
    public static double MaximumAllowedError(int width,int height) =>
        30 * Math.Sqrt((double)width*width+(double)height*height) / Math.Sqrt(1280d*1280+800d*800);

    public double MaxError(IReadOnlyList<CalibrationMeasurement> points) =>
        points.Max(p => Transform(p.Angle,p.Distance) is { } mapped
            ? Math.Sqrt(Math.Pow(mapped.X-p.ScreenX,2)+Math.Pow(mapped.Y-p.ScreenY,2))
            : double.PositiveInfinity);

    public bool HasValidCanvas(int width,int height)
    {
        if (width<=0 || height<=0) return false;
        // A projektív szingularitás nem metszheti a teljes vetített téglalapot.
        double Denominator(double x,double y) =>
            (_x[0]-(_projective?x*_y[3]:0))*(_y[1]-(_projective?y*_y[4]:0))
            -(_x[1]-(_projective?x*_y[4]:0))*(_y[0]-(_projective?y*_y[3]:0));
        double first=Denominator(0,0);
        if (!double.IsFinite(first) || Math.Abs(first)<=1e-10) return false;
        bool Good(double x,double y)
        {
            double d=Denominator(x,y);
            return double.IsFinite(d) && Math.Abs(d)>1e-10 && Math.Sign(d)==Math.Sign(first)
                && Inverse(x,y) is not null;
        }
        return Good(0,0) && Good(width,0) && Good(width,height) && Good(0,height);
    }

    public bool IsAccurate(IReadOnlyList<CalibrationMeasurement> points,int width,int height) =>
        points.Count==5 && HasValidCanvas(width,height) && MaxError(points)<=MaximumAllowedError(width,height);

    private static bool IsUsable(ProjectionCalibration model, IReadOnlyList<CalibrationMeasurement> points)
    {
        var x = model._x; var y = model._y;
        // A teljes homográfia determinánsa: a projektív számláló és nevező
        // együtt alkotja a 3×3 mátrixot. Egy szinguláris modell nem képez síkot síkra.
        var det = model._projective
            ? x[0]*(y[1]-y[2]*y[4])-x[1]*(y[0]-y[2]*y[3])+x[2]*(y[0]*y[4]-y[1]*y[3])
            : x[0]*y[1]-x[1]*y[0];
        return double.IsFinite(det) && Math.Abs(det)>1e-12
            && points.All(p => model.Transform(p.Angle,p.Distance) is not null);
    }
    private static ProjectionCalibration? TrySolve(IReadOnlyList<CalibrationMeasurement> points, bool projective)
    {
        var rows = new List<(double[] A, double B)>();
        foreach (var p in points)
        {
            var radians=p.Angle*Math.PI/180d;
            var u=p.Distance*Math.Cos(radians); var v=p.Distance*Math.Sin(radians);
            if (projective)
            {
                rows.Add(([u,v,1,0,0,0,-p.ScreenX*u,-p.ScreenX*v],p.ScreenX));
                rows.Add(([0,0,0,u,v,1,-p.ScreenY*u,-p.ScreenY*v],p.ScreenY));
            }
            else
            {
                rows.Add(([u,v,1,0,0,0],p.ScreenX));
                rows.Add(([0,0,0,u,v,1],p.ScreenY));
            }
        }
        try
        {
            var solved=Solve(rows);
            return solved.All(double.IsFinite) ? new ProjectionCalibration(solved[..3],solved[3..],projective) : null;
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
        // The sensor origin is a valid geometric point even though it cannot produce a range hit.
        return double.IsFinite(distance)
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

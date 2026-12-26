using System.IO;
using System.Text.Json;

namespace EasyWall.RPLIDAR;

/// <summary>A mért LiDAR-szöget (fok) és távolságot (mm) a felhasználó által megadott X/Y koordinátával és opcionális sorszámmal párosítja.</summary>
/// <param name="AngleDegrees">A korrigált LiDAR-szög fokban.</param>
/// <param name="DistanceMillimeters">A referenciapont mért távolsága milliméterben.</param>
/// <param name="X">A referenciapont felhasználó által megadott X koordinátája.</param>
/// <param name="Y">A referenciapont felhasználó által megadott Y koordinátája.</param>
/// <param name="Number">A kézi pont sorszáma, nulla esetén nincs külön megadva.</param>
public sealed record RplidarCalibrationPoint(
    float AngleDegrees, float DistanceMillimeters, double X, double Y, int Number = 0);

/// <summary>
/// Az eszköz sorozatszáma, szögiránya és szögeltolása mellett a kézi referenciapontokat tárolja; betöltéskor ezekből újraszámolható az affin modell.
/// </summary>
/// <param name="SerialNumber">A fizikai LiDAR sorozatszáma.</param>
/// <param name="AngleDirection">A pontok rögzítésekor alkalmazott szögirány (+1 vagy -1).</param>
/// <param name="AngleOffsetDegrees">A pontok rögzítésekor alkalmazott szögeltolás fokban.</param>
/// <param name="Points">Az affin modell felépítéséhez szükséges referenciapontok.</param>
public sealed record RplidarCalibrationProfile(
    string SerialNumber, int AngleDirection, float AngleOffsetDegrees,
    RplidarCalibrationPoint[] Points);

/// <summary>Legkisebb négyzetes affin leképezés a LiDAR kartéziánus milliméteres koordinátáiból a kézzel megadott XY-egységekbe. Nem azonos az ötpontos GameHost vetítési homográfiájával.</summary>
public sealed class RplidarCoordinateCalibration
{
    /// <summary>
    /// A referenciapontok és a kész leképezési együtthatók közös zárolása.
    /// </summary>
    private readonly object _sync = new();
    /// <summary>
    /// Az utoljára elfogadott kézi referenciapontok, amelyeken az affin modell alapul.
    /// </summary>
    private RplidarCalibrationPoint[] _points = [];
    /// <summary>
    /// Az X és Y affin együtthatói (egyenként három szám); null esetén nincs aktív leképezés.
    /// </summary>
    private double[]? _xCoefficients, _yCoefficients;

    /// <summary>
    /// Igaz, ha előállt az affin modell X együtthatóvektora.
    /// </summary>
    public bool IsCalibrated { get { lock (_sync) return _xCoefficients is not null; } }
    /// <summary>
    /// A kézi referenciapontok tömbjének független másolatát adja.
    /// </summary>
    public IReadOnlyList<RplidarCalibrationPoint> GetPoints()
    {
        lock (_sync) return _points.ToArray();
    }

    /// <summary>
    /// Zárolás alatt törli az aktív pontokat és mindkét együtthatót.
    /// </summary>
    public void Clear()
    {
        lock (_sync) { _points = []; _xCoefficients = _yCoefficients = null; }
    }

    /// <summary>
    /// Legalább három érvényes, nem egy egyenesre eső referenciapontból legkisebb négyzetes affin illesztést számol. A két együtthatóvektort csak sikeres számítás után cseréli le.
    /// </summary>
    public void SetPoints(IEnumerable<RplidarCalibrationPoint> points)
    {
        var list = points.ToArray();
        if (list.Length < 3) throw new ArgumentException("At least three reference points are required.");
        if (list.Any(p => !float.IsFinite(p.AngleDegrees) || !float.IsFinite(p.DistanceMillimeters)
            || p.DistanceMillimeters <= 0 || !double.IsFinite(p.X) || !double.IsFinite(p.Y)))
            throw new ArgumentException("Invalid reference point.");
        // Az affin modell normálegyenletei: x = a*u + b*v + c; y = d*u + e*v + f, ahol u,v a LiDAR-koordináták.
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

    /// <summary>
    /// A korrigált szögből és milliméteres távolságból számított kartéziánus koordinátát a betanított felhasználói XY-rendszerbe alakítja. Érvénytelen mérés vagy hiányzó modell esetén null; a leképezés nem korlátozza az eredményt a referenciaalakzat belsejére.
    /// </summary>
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

    /// <summary>
    /// A 3×3-as lineáris egyenletrendszert Gauss–Jordan-eliminációval és parciális főelemkiválasztással oldja meg. Ha a főelem közel nulla, a pontelrendezés nem elegendő a stabil affin leképezéshez, ezért kivételt dob.
    /// </summary>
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
            // Az aktuális oszlop legnagyobb abszolút elemét használjuk főelemként a stabilabb eliminációhoz.
            var pivot = i;
            for (var k = i + 1; k < 3; k++)
                if (Math.Abs(m[k, i]) > Math.Abs(m[pivot, i])) pivot = k;
            if (Math.Abs(m[pivot, i]) < 1e-8)
                throw new InvalidOperationException("Reference points are collinear or too close together.");
            for (var j = i; j < 4; j++) (m[i, j], m[pivot, j]) = (m[pivot, j], m[i, j]);
            // A fősort egységnyire normáljuk, majd az oszlop többi elemét kinullázzuk.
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

    /// <summary>
    /// A sorozatszám alfanumerikus karaktereiből összeállítja a kézi koordinátaprofil LocalApplicationData alatti fájlútvonalát.
    /// </summary>
    public static string ProfilePath(string serialNumber)
    {
        var safe = string.Concat(serialNumber.Where(char.IsLetterOrDigit));
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "EasyWall", "RPLIDAR", $"coordinates-{safe}.json");
    }

    /// <summary>
    /// A kézi referenciapontokat és az adott szögbeállítást ideiglenes JSON-fájlba írja, majd lecseréli a végleges fájlt.
    /// </summary>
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

    /// <summary>
    /// Visszaolvassa az adott sorozatszámhoz mentett kézi koordinátaprofilt. Hiányzó fájlnál null; az illeszkedő szögbeállítást a hívó ellenőrzi.
    /// </summary>
    public static RplidarCalibrationProfile? TryLoad(string serialNumber)
    {
        var path = ProfilePath(serialNumber);
        return File.Exists(path)
            ? JsonSerializer.Deserialize<RplidarCalibrationProfile>(File.ReadAllText(path)) : null;
    }
}

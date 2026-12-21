using System.IO;
using System.Text.Json;

namespace EasyWall.RPLIDAR;

public sealed class RplidarDeviationEventArgs(
    float angleDegrees, float distanceMillimeters, float referenceDistanceMillimeters,
    float differenceMillimeters, float differencePercent) : EventArgs
{
    public float AngleDegrees { get; } = angleDegrees;
    public float DistanceMillimeters { get; } = distanceMillimeters;
    public float ReferenceDistanceMillimeters { get; } = referenceDistanceMillimeters;
    public float DifferenceMillimeters { get; } = differenceMillimeters;
    public float DifferencePercent { get; } = differencePercent;
    public double? X { get; init; }
    public double? Y { get; init; }
}

public sealed record RplidarLearnedProfile(
    string SerialNumber, int AngleDirection, float AngleOffsetDegrees,
    float?[] DistancesMillimeters);

/// <summary>Fresh one-degree background bins with robust far-distance boundaries and circular gap interpolation.</summary>
public sealed class RplidarLearning
{
    private readonly object _sync = new();
    private readonly List<float>[] _learningSamples = Enumerable.Range(0, 360).Select(_ => new List<float>(128)).ToArray();
    private readonly float?[] _reference = new float?[360];
    private bool _learning;
    private int _measuredAngleCount;
    private float _thresholdPercent = 5f;
    private float _minimumDistanceMm = 150f, _deviationThresholdMm = 40f;
    public float MinimumDistanceMm { get { lock (_sync) return _minimumDistanceMm; } set { if (!float.IsFinite(value) || value < 0 || value > 1000) throw new ArgumentOutOfRangeException(nameof(value)); lock (_sync) _minimumDistanceMm = value; } }
    public float DeviationThresholdMm { get { lock (_sync) return _deviationThresholdMm; } set { if (!float.IsFinite(value) || value < 0 || value > 1000) throw new ArgumentOutOfRangeException(nameof(value)); lock (_sync) _deviationThresholdMm = value; } }
    private int _rotationDegrees;
    private bool _mirrorX, _mirrorY;
    public void SetOrientation(int rotationDegrees, bool mirrorX, bool mirrorY)
    {
        if (rotationDegrees is not (0 or 90 or 180 or 270)) throw new ArgumentOutOfRangeException(nameof(rotationDegrees));
        lock (_sync) { _rotationDegrees = rotationDegrees; _mirrorX = mirrorX; _mirrorY = mirrorY; }
    }
    private float _leftLimit = -6000, _rightLimit = 6000, _topLimit = 6000, _bottomLimit = -6000;
    public void SetBoxLimits(float left, float right, float top, float bottom)
    {
        if (new[] { left, right, top, bottom }.Any(v => !float.IsFinite(v) || v < -10000 || v > 10000))
            throw new ArgumentOutOfRangeException(nameof(left));
        lock (_sync) { _leftLimit = left; _rightLimit = right; _topLimit = top; _bottomLimit = bottom; }
    }

    public bool IsLearning { get { lock (_sync) return _learning; } }
    public int MeasuredAngleCount { get { lock (_sync) return _measuredAngleCount; } }
    public int LearnedAngleCount { get { lock (_sync) return _reference.Count(v => v.HasValue); } }
    public float ThresholdPercent
    {
        get { lock (_sync) return _thresholdPercent; }
        set
        {
            if (!float.IsFinite(value) || value <= 0 || value > 100)
                throw new ArgumentOutOfRangeException(nameof(value), "Threshold must be > 0 and <= 100 percent.");
            lock (_sync) _thresholdPercent = value;
        }
    }

    public void Begin()
    {
        lock (_sync)
        {
            foreach (var samples in _learningSamples) samples.Clear();
            Array.Clear(_reference); // New learning must never mix old saved baselines with current measurements.
            _measuredAngleCount = 0;
            _learning = true;
        }
    }

    public void Finish()
    {
        lock (_sync)
        {
            if (!_learning) return;
            _learning = false;
            Array.Clear(_reference);
            for (var i = 0; i < 360; i++)
            {
                var samples = _learningSamples[i];
                if (samples.Count < 3) continue;
                samples.Sort();
                // Stable background: the median rejects both near and far transient reflections.
                // A maximum/90th percentile can create phantom foreground hits in an empty scene.
                _reference[i] = samples[samples.Count / 2];
                samples.Clear();
            }
            _measuredAngleCount = _reference.Count(v => v.HasValue);
            FillCircularGaps(_reference);
        }
    }

    /// <summary>Interpolate missing angle bins between real measurements, including the 359°→0° seam.</summary>
    private static void FillCircularGaps(float?[] values)
    {
        var known = Enumerable.Range(0, 360).Where(i => values[i] is > 0).ToArray();
        if (known.Length < 2) return;
        for (var k = 0; k < known.Length; k++)
        {
            var start = known[k];
            var end = known[(k + 1) % known.Length];
            var span = (end - start + 360) % 360;
            if (span == 0) continue;
            var a = values[start]!.Value;
            var b = values[end]!.Value;
            for (var step = 1; step < span; step++)
                values[(start + step) % 360] = a + (b - a) * step / span;
        }
    }

    public void Clear()
    {
        lock (_sync)
        {
            _learning = false;
            foreach (var samples in _learningSamples) samples.Clear();
            Array.Clear(_reference);
            _measuredAngleCount = 0;
        }
    }

    public RplidarDeviationEventArgs? Process(RplidarPoint point)
    {
        if (!float.IsFinite(point.DistanceMillimeters) || point.DistanceMillimeters <= 0) return null;
        var index = (int)MathF.Floor(point.AngleDegrees) % 360;
        if (index < 0) index += 360;
        lock (_sync)
        {
            if (_learning)
            {
                var samples = _learningSamples[index];
                if (samples.Count < 256) samples.Add(point.DistanceMillimeters);
                return null;
            }
            if (_reference[index] is not { } baseline || baseline <= 0) return null;
            // Signed Cartesian edges. The rectangle can be shifted across the LiDAR origin.
            var radians = point.AngleDegrees * Math.PI / 180d;
            var px = point.DistanceMillimeters * Math.Cos(radians);
            var py = point.DistanceMillimeters * Math.Sin(radians);
            for (int k = 0; k < _rotationDegrees / 90; k++) (px, py) = (-py, px);
            if (_mirrorX) px = -px;
            if (_mirrorY) py = -py;
            var minX = Math.Min(_leftLimit, _rightLimit);
            var maxX = Math.Max(_leftLimit, _rightLimit);
            var minY = Math.Min(_topLimit, _bottomLimit);
            var maxY = Math.Max(_topLimit, _bottomLimit);
            if (px < minX || px > maxX || py < minY || py > maxY) return null;
            // Keep the learned boundary and the rectangular outer limit independent.
            // If the origin is inside the box, its ray exit provides the stricter radial boundary.
            if (minX <= 0 && maxX >= 0 && minY <= 0 && maxY >= 0)
            {
                var cosine = px / point.DistanceMillimeters; var sine = py / point.DistanceMillimeters;
                var exit = double.PositiveInfinity;
                if (cosine > 1e-6) exit = Math.Min(exit, maxX / cosine);
                if (cosine < -1e-6) exit = Math.Min(exit, minX / cosine);
                if (sine > 1e-6) exit = Math.Min(exit, maxY / sine);
                if (sine < -1e-6) exit = Math.Min(exit, minY / sine);
                baseline = (float)Math.Min(baseline, exit);
            }
            var difference = point.DistanceMillimeters - baseline;
            var percent = difference / baseline * 100f;
            // A hit is an object closer than the learned minimum, not a farther return.
            // A foreground hit must be at least the configured percentage closer than the
            // measured/interpolated SonarMax contour at this exact angle.
            if (point.DistanceMillimeters < _minimumDistanceMm || baseline - point.DistanceMillimeters < _deviationThresholdMm) return null;
            return new RplidarDeviationEventArgs(point.AngleDegrees, point.DistanceMillimeters,
                baseline, difference, percent);
        }
    }

    public float?[] Snapshot() { lock (_sync) return (float?[])_reference.Clone(); }
    public float?[] LearningPreview() { lock (_sync) return _learningSamples.Select(s => s.Count == 0 ? (float?)null : s.OrderBy(x => x).ElementAt(s.Count / 2)).ToArray(); }
    public int LearningAngleCount { get { lock (_sync) return _learningSamples.Count(s => s.Count >= 3); } }

    public void Load(float?[] distances)
    {
        if (distances.Length != 360 || distances.Any(d => d.HasValue && (!float.IsFinite(d.Value) || d.Value <= 0)))
            throw new InvalidDataException("Invalid 360-degree reference profile.");
        lock (_sync)
        {
            _learning = false;
            foreach (var samples in _learningSamples) samples.Clear();
            Array.Copy(distances, _reference, 360);
        }
    }

    public static string ProfilePath(string serialNumber)
    {
        var safeSerial = string.Concat(serialNumber.Where(char.IsLetterOrDigit));
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "EasyWall", "RPLIDAR", $"baseline-{safeSerial}.json");
    }

    public static void Save(string serialNumber, int direction, float offset, float?[] distances)
    {
        var path = ProfilePath(serialNumber);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(new RplidarLearnedProfile(
            serialNumber, direction, offset, distances)));
        File.Move(temp, path, true);
    }

    public static RplidarLearnedProfile? TryLoad(string serialNumber)
    {
        var path = ProfilePath(serialNumber);
        return File.Exists(path) ? JsonSerializer.Deserialize<RplidarLearnedProfile>(File.ReadAllText(path)) : null;
    }
}

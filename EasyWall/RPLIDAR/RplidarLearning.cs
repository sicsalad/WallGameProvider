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

/// <summary>One-degree bins; the minimum valid distance observed during learning is retained.</summary>
public sealed class RplidarLearning
{
    private readonly object _sync = new();
    private readonly float?[] _learningMinima = new float?[360];
    private readonly float?[] _reference = new float?[360];
    private bool _learning;
    private float _thresholdPercent = 1f;

    public bool IsLearning { get { lock (_sync) return _learning; } }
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
            Array.Clear(_learningMinima);
            _learning = true;
        }
    }

    public void Finish()
    {
        lock (_sync)
        {
            if (!_learning) return;
            _learning = false;
            for (var i = 0; i < 360; i++)
            {
                if (_learningMinima[i] is { } minimum)
                    _reference[i] = minimum;
            }
            Array.Clear(_learningMinima);
        }
    }

    public void Clear()
    {
        lock (_sync)
        {
            _learning = false;
            Array.Clear(_learningMinima);
            Array.Clear(_reference);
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
                if (_learningMinima[index] is not { } current || point.DistanceMillimeters < current)
                    _learningMinima[index] = point.DistanceMillimeters;
                return null;
            }
            if (_reference[index] is not { } baseline || baseline <= 0) return null;
            var difference = point.DistanceMillimeters - baseline;
            var percent = difference / baseline * 100f;
            // A hit is an object closer than the learned minimum, not a farther return.
            if (percent > -_thresholdPercent) return null;
            return new RplidarDeviationEventArgs(point.AngleDegrees, point.DistanceMillimeters,
                baseline, difference, percent);
        }
    }

    public float?[] Snapshot() { lock (_sync) return (float?[])_reference.Clone(); }

    public void Load(float?[] distances)
    {
        if (distances.Length != 360 || distances.Any(d => d.HasValue && (!float.IsFinite(d.Value) || d.Value <= 0)))
            throw new InvalidDataException("Invalid 360-degree reference profile.");
        lock (_sync)
        {
            _learning = false;
            Array.Clear(_learningMinima);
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

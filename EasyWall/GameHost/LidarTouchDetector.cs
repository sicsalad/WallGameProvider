using EasyWall.RPLIDAR;

namespace EasyWall.GameHost;

/// <summary>
/// Single-touch detector. Collects foreground returns into a spatial cluster and emits
/// one click only after the finger is removed. Never click for calibration measurements.
/// </summary>
public sealed class LidarTouchDetector
{
    private readonly object _gate = new();
    private readonly List<(double X, double Y)> _samples = [];
    private DateTimeOffset _lastHit;
    private bool _collecting;
    private const int MinimumSamples = 3;
    public void Reset()
    {
        lock (_gate) { _collecting = false; _samples.Clear(); }
    }
    public void Observe(RplidarDeviationEventArgs e)
    {
        if (!float.IsFinite(e.AngleDegrees) || !float.IsFinite(e.DistanceMillimeters)
            || e.DistanceMillimeters <= 0) return;
        var angle = e.AngleDegrees * Math.PI / 180d;
        var x = e.DistanceMillimeters * Math.Cos(angle);
        var y = e.DistanceMillimeters * Math.Sin(angle);
        lock (_gate)
        {
            if (!_collecting) { _collecting = true; _samples.Clear(); }
            if (_samples.Count > 0)
            {
                var cx = _samples.Average(p => p.X);
                var cy = _samples.Average(p => p.Y);
                var dx = x - cx;
                var dy = y - cy;
                if (dx * dx + dy * dy > 90 * 90) return;
            }
            _samples.Add((x, y));
            if (_samples.Count > 200) _samples.RemoveAt(0);
            _lastHit = DateTimeOffset.UtcNow;
        }
    }
    public (float Angle, float Distance)? PollReleased()
    {
        lock (_gate)
        {
            if (!_collecting || DateTimeOffset.UtcNow - _lastHit < TimeSpan.FromMilliseconds(450))
                return null;
            _collecting = false;
            if (_samples.Count < MinimumSamples) { _samples.Clear(); return null; }
            var orderedX = _samples.Select(p => p.X).OrderBy(x => x).ToArray();
            var orderedY = _samples.Select(p => p.Y).OrderBy(y => y).ToArray();
            var x = orderedX[orderedX.Length / 2];
            var y = orderedY[orderedY.Length / 2];
            _samples.Clear();
            return ((float)((Math.Atan2(y, x) * 180 / Math.PI + 360) % 360),
                (float)Math.Sqrt(x * x + y * y));
        }
    }
}

namespace EasyWall.GameHost;

/// <summary>Single LiDAR pointer: immediate hit, then optional continued drag.</summary>
public sealed class BuiltInGameInputTracker
{
    private static readonly TimeSpan LostAfter = TimeSpan.FromMilliseconds(240);
    private bool _active, _dragging;
    private long _nextId, _id;
    private double _startX, _startY, _lastX, _lastY, _sentX, _sentY;
    private DateTimeOffset _lastSeen;
    private GameInputEvent Make(GameInputAction action, double x, double y, DateTimeOffset now)
        => new(action, _id, x, y, now, "lidar");
    private static double Distance(double x, double y, double u, double v, int width, int height)
        => Math.Sqrt(Math.Pow((x - u) * width, 2) + Math.Pow((y - v) * height, 2));
    private void End(DateTimeOffset now, List<GameInputEvent> output)
    {
        if (_active && _dragging) output.Add(Make(GameInputAction.PointerUp, _lastX, _lastY, now));
        _active = _dragging = false;
    }
    public IReadOnlyList<GameInputEvent> Observe(double x, double y, int width, int height, DateTimeOffset now)
    {
        var output = new List<GameInputEvent>(3);
        if (!double.IsFinite(x) || !double.IsFinite(y) || x < 0 || x > 1 || y < 0 || y > 1
            || width <= 0 || height <= 0) return output;
        if (_active && (now - _lastSeen > LostAfter ||
            Distance(x, y, _lastX, _lastY, width, height) > 140))
            End(now, output);
        if (!_active)
        {
            _active = true;
            _dragging = false;
            _id = ++_nextId;
            _startX = _lastX = _sentX = x;
            _startY = _lastY = _sentY = y;
            _lastSeen = now;
            output.Add(Make(GameInputAction.Hit, x, y, now));
            return output;
        }
        _lastSeen = now;
        _lastX = x; _lastY = y;
        if (!_dragging && Distance(x, y, _startX, _startY, width, height) >= 14)
        {
            _dragging = true;
            output.Add(Make(GameInputAction.PointerDown, _startX, _startY, now));
        }
        if (_dragging && Distance(x, y, _sentX, _sentY, width, height) >= 3)
        {
            output.Add(Make(GameInputAction.PointerMove, x, y, now));
            _sentX = x; _sentY = y;
        }
        return output;
    }
    public IReadOnlyList<GameInputEvent> PollExpired(DateTimeOffset now)
    {
        if (!_active || now - _lastSeen <= LostAfter) return Array.Empty<GameInputEvent>();
        var output = new List<GameInputEvent>(1);
        End(now, output);
        return output;
    }
    /// <summary>A folyamatban lévő LiDAR-húzás felengedése, új találat generálása nélkül.</summary>
    public IReadOnlyList<GameInputEvent> Release(DateTimeOffset now)
    {
        var output=new List<GameInputEvent>(1);
        End(now,output);
        return output;
    }
    public void Reset() => _active = _dragging = false;
}

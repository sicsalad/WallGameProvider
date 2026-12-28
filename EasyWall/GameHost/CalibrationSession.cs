using System.IO;
using System.Text.Json;

namespace EasyWall.GameHost;

public sealed record CalibrationTarget(int Number, string Label, double X, double Y, bool Done);
public sealed record CalibrationSnapshot(bool Completed, string Description, IReadOnlyList<CalibrationTarget> Points, double? CenterErrorPixels = null, bool Touching = false, bool Ready = false, int SampleCount = 0, float? LiveAngle = null, float? LiveDistance = null, double? EstimatedX = null, double? EstimatedY = null, IReadOnlyList<CalibrationMeasurement>? Recorded = null);
public sealed record CalibrationMeasurement(int Number, double ScreenX, double ScreenY, float Angle, float Distance, int Samples);
public sealed record CalibrationProfile(string LidarSerial, string DisplayId, DateTimeOffset SavedAt, CalibrationMeasurement[] Points, float?[]? LearnedDistances = null, int ProjectionWidth = 0, int ProjectionHeight = 0,
    float LeftLimit = -6000, float RightLimit = 6000, float TopLimit = 6000, float BottomLimit = -6000,
    bool UseDisplayScaling = true, float MinimumDistanceMm = 150, float DeviationThresholdMm = 40, int RotationDegrees = 0, bool MirrorX = false, bool MirrorY = false, string? LidarConfigJson = null, int? ProjectionOffsetX = null, int? ProjectionOffsetY = null, string? Name = null);

/// <summary>Collects learned-background deviations for as long as a finger remains in the scan plane.
/// The controller supplies only real foreground deviations; the session owns release debouncing.</summary>
public sealed class CalibrationSession
{
    private static readonly (string Label, double X, double Y)[] DefaultTargets =
    [
        ("Bal felső", .07, .07), ("Jobb felső", .93, .07),
        ("Jobb alsó", .93, .93), ("Bal alsó", .07, .93), ("Közép", .5, .5)
    ];
    private (string Label, double X, double Y)[] _targets = DefaultTargets;
    private readonly object _gate = new();
    private readonly List<CalibrationMeasurement> _completed = [];
    private readonly List<(double X, double Y)> _samples = [];
    private DateTimeOffset _lastHit;
    private DateTimeOffset _contactStarted;
    private DateTimeOffset _contactLastAccepted;
    private bool _contactStable;
    private bool _collecting;
    private DateTimeOffset _ignoreUntil;
    private bool _waitingForFreshContact;
    private int _width, _height;
    private bool _active;
    private bool _armed;
    private bool _ready;
    private DateTimeOffset _lastRawHit;
    private float _rawAngle, _rawDistance;
    private int _requiredSamples = 5;
    public int RequiredSamples { get { lock (_gate) return _requiredSamples; } set { if (value < 1 || value > 100) throw new ArgumentOutOfRangeException(nameof(value)); lock (_gate) { _requiredSamples = value; _ready = CountNearLast() >= _requiredSamples; } } }
    private int CountNearLast()
    {
        if (_samples.Count == 0) return 0;
        var last = _samples[^1];
        var allowed = Math.Max(30d, Math.Sqrt(last.X * last.X + last.Y * last.Y) * .10);
        return _samples.Count(p => (p.X-last.X)*(p.X-last.X)+(p.Y-last.Y)*(p.Y-last.Y) <= allowed*allowed);
    }
    public bool Active { get { lock (_gate) return _active; } }
    public void Begin(int width, int height, PixelRect? visibleLocal = null)
    {
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        lock (_gate)
        {
            _width = width; _height = height; _completed.Clear(); _samples.Clear();
            // A látható metszetbe kerül az öt célpont, de a teljes vászon pixelkoordinátáit mentjük.
            var r = visibleLocal ?? new PixelRect(0, 0, width, height);
            if (r.Width <= 0 || r.Height <= 0) throw new ArgumentOutOfRangeException(nameof(visibleLocal));
            _targets = DefaultTargets.Select(t => (t.Label, (r.X + t.X * r.Width) / width, (r.Y + t.Y * r.Height) / height)).ToArray();
            _collecting = false; _active = true; _armed = false; _ready = false;
            _ignoreUntil = DateTimeOffset.UtcNow; _waitingForFreshContact = false;
        }
    }
    public bool ArmNextPoint()
    {
        lock (_gate)
        {
            if (!_active || _completed.Count >= _targets.Length) return false;
            _samples.Clear(); _collecting = false; _ready = false;
            _armed = true;
            _ignoreUntil = DateTimeOffset.UtcNow.AddMilliseconds(450);
            return true;
        }
    }
    public bool ConfirmPoint()
    {
        lock (_gate)
        {
            if (!_active || !_armed || !_ready || _completed.Count >= _targets.Length || CountNearLast() < _requiredSamples || DateTimeOffset.UtcNow - _lastRawHit < TimeSpan.FromMilliseconds(350))
                return false;
            // Keep only samples near the LAST accepted observation, not the oldest or the centroid.
            var last = _samples[^1];
            var allowed = Math.Max(30d, Math.Sqrt(last.X * last.X + last.Y * last.Y) * .10);
            var nearby = _samples.Where(p => (p.X-last.X)*(p.X-last.X)+(p.Y-last.Y)*(p.Y-last.Y) <= allowed*allowed).ToArray();
            if (nearby.Length < _requiredSamples) return false;
            var x = Median(nearby.Select(p => p.X));
            var y = Median(nearby.Select(p => p.Y));
            var target = _targets[_completed.Count];
            _completed.Add(new CalibrationMeasurement(_completed.Count + 1,
                target.X * _width, target.Y * _height,
                (float)((Math.Atan2(y, x) * 180 / Math.PI + 360) % 360),
                (float)Math.Sqrt(x * x + y * y), nearby.Length));
            _armed = false; _ready = false; _collecting = false; _samples.Clear();
            return true;
        }
    }
    public bool IsArmed { get { lock (_gate) return _armed; } }
    public bool RetryLastPoint()
    {
        lock (_gate)
        {
            if (!_active) return false;
            if (_completed.Count > 0) _completed.RemoveAt(_completed.Count - 1);
            _collecting = false;
            _samples.Clear();
            _ready = false;
            _armed = false;
            _waitingForFreshContact = false;
            _ignoreUntil = DateTimeOffset.UtcNow.AddMilliseconds(450);
            return true;
        }
    }
    public void Cancel() { lock (_gate) { _active = false; _collecting = false; _samples.Clear(); } }
    public void Observe(float angleDegrees, float distanceMillimeters)
    {
        lock (_gate)
        {
            if (!_active || !_armed || _completed.Count >= _targets.Length) return;
            if (!float.IsFinite(angleDegrees) || !float.IsFinite(distanceMillimeters)
                || distanceMillimeters <= 0) return;
            var angle = angleDegrees * Math.PI / 180d;
            var x = distanceMillimeters * Math.Cos(angle);
            var y = distanceMillimeters * Math.Sin(angle);
            var now = DateTimeOffset.UtcNow;
            _lastRawHit = now;
            _rawAngle = angleDegrees;
            _rawDistance = distanceMillimeters;
            if (now < _ignoreUntil) return;
            // Do not accept a touch close to any already calibrated point.
            // A new target requires a genuinely different physical LiDAR position.
            foreach (var previous in _completed)
            {
                var oldAngle = previous.Angle * Math.PI / 180d;
                var oldX = previous.Distance * Math.Cos(oldAngle);
                var oldY = previous.Distance * Math.Sin(oldAngle);
                var dx = x - oldX; var dy = y - oldY;
                if (dx * dx + dy * dy < 120d * 120d) return;
            }
            if (_waitingForFreshContact) return;
            if (!_collecting)
            {
                _collecting = true;
                _contactStarted = now;
                _contactStable = false;
            }
            // Accumulate across interruptions. Ignore outliers relative to the most recent accepted hit.
            if (_samples.Count > 0)
            {
                var last = _samples[^1];
                var allowed = Math.Max(30d, Math.Sqrt(last.X * last.X + last.Y * last.Y) * .10);
                var dx = x - last.X; var dy = y - last.Y;
                if (dx * dx + dy * dy > allowed * allowed) return;
            }
            _samples.Add((x, y));
            _contactLastAccepted = now;
            _ready = CountNearLast() >= _requiredSamples;
            _contactStable = _ready;
            if (_samples.Count > 10000) _samples.RemoveRange(0, 1000);
            _lastHit = now;
        }
    }
    public CalibrationSnapshot Snapshot()
    {
        lock (_gate)
        {
            // Release changes the visual state but never auto-accepts a calibration point.
            if (_active && _collecting && DateTimeOffset.UtcNow - _lastHit > TimeSpan.FromMilliseconds(350))
                _collecting = false;
            var completed = _completed.Count == _targets.Length;
            var targets = _targets.Select((t, i) => new CalibrationTarget(i + 1, t.Label, t.X, t.Y, i < _completed.Count)).ToArray();
            var model = ProjectionCalibration.TryCreate(_completed);
            string message;
            if (completed) message = "Mind az öt pont rögzítve.";
            else if (_collecting)
            {
                var x = Median(_samples.Select(p => p.X));
                var y = Median(_samples.Select(p => p.Y));
                var angle = (float)((Math.Atan2(y, x) * 180 / Math.PI + 360) % 360);
                var distance = (float)Math.Sqrt(x * x + y * y);
                var mapped = model?.Transform(angle, distance);
                var estimate = mapped is { } pos ? $"({pos.X:0}, {pos.Y:0}) px [{model!.Mode}]" : "még nem számítható";
                message = $"Pont {_completed.Count + 1}: {(_ready ? "KÉSZ – vedd el az ujjad és nyomd meg a Rendben gombot" : "mérés folyamatban")} ({CountNearLast()}/{_requiredSamples} gyűjtött minta) | cél ({_targets[_completed.Count].X * _width:0}, {_targets[_completed.Count].Y * _height:0}) px | LiDAR ({x:0}, {y:0}) mm, {angle:0.0}°, {distance:0} mm | becsült képernyő: {estimate} | minták: {_samples.Count}";
            }
            else message = completed ? "Mind az öt pont rögzítve." : !_armed ? $"Pont {_completed.Count + 1}/5: kattints a Pont mérésének indítása gombra." : _ready ? $"Pont {_completed.Count + 1}/5: {_samples.Count} minta kész. Vedd el az ujjad, majd nyomd meg a Rendben gombot." : $"Pont {_completed.Count + 1}/5: {_samples.Count}/{RequiredSamples} minta; érintsd meg a célpontot.";
            double? centerError = null;
            if (model is not null)
            {
                message += $" | Leképezés: {model.Mode}; tükrözés: {(model.Mirrored ? "igen" : "nem")}";
                if (completed)
                {
                    var c = _completed[4];
                    var projected = model.Transform(c.Angle, c.Distance);
                    if (projected is { } p)
                    {
                        centerError = Math.Sqrt(Math.Pow(p.X - c.ScreenX, 2) + Math.Pow(p.Y - c.ScreenY, 2));
                        message += $" | Középponti hiba: {centerError:0.0} px";
                    }
                }
            }
            float? liveAngle = null, liveDistance = null;
            double? estimatedX = null, estimatedY = null;
            if (_samples.Count > 0)
            {
                var sx = Median(_samples.Select(p => p.X));
                var sy = Median(_samples.Select(p => p.Y));
                liveAngle = (float)((Math.Atan2(sy, sx) * 180 / Math.PI + 360) % 360);
                liveDistance = (float)Math.Sqrt(sx * sx + sy * sy);
                if (model?.Transform(liveAngle.Value, liveDistance.Value) is { } pos)
                {
                    estimatedX = pos.X; estimatedY = pos.Y;
                }
            }
            var rawTouch = _armed && DateTimeOffset.UtcNow - _lastRawHit < TimeSpan.FromMilliseconds(350);
            if (rawTouch)
            {
                liveAngle = _rawAngle;
                liveDistance = _rawDistance;
                if (model?.Transform(_rawAngle, _rawDistance) is { } rawPos)
                {
                    estimatedX = rawPos.X; estimatedY = rawPos.Y;
                }
            }
            return new CalibrationSnapshot(completed, message, targets, centerError,
                rawTouch, _ready, CountNearLast(), liveAngle, liveDistance, estimatedX, estimatedY, _completed.ToArray());
        }
    }
    private static double Median(IEnumerable<double> values)
    {
        var sorted = values.OrderBy(x => x).ToArray();
        if (sorted.Length == 0) return 0;
        var mid = sorted.Length / 2;
        return sorted.Length % 2 == 0 ? (sorted[mid - 1] + sorted[mid]) / 2 : sorted[mid];
    }
    private static string DisplayKey(string displayId)
    {
        var bytes = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(displayId));
        return Convert.ToHexString(bytes.AsSpan(0, 12));
    }
    public static CalibrationProfile? Load(string serial, string displayId)
    {
        if (string.IsNullOrWhiteSpace(serial) || string.IsNullOrWhiteSpace(displayId)) return null;
        var safe = string.Concat(serial.Where(char.IsLetterOrDigit));
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "EasyWall", "GameHost", "Calibrations");
        var path = Path.Combine(folder, safe + "_" + DisplayKey(displayId) + ".json");
        if (!File.Exists(path))
        {
            // Backward compatibility: legacy calibration was saved once per LiDAR.
            path = Path.Combine(folder, safe + ".json");
            if (!File.Exists(path)) return null;
        }
        CalibrationProfile? profile;
        try { profile = JsonSerializer.Deserialize<CalibrationProfile>(File.ReadAllText(path)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        { return null; }
        if (profile is null || profile.LidarSerial != serial || profile.DisplayId != displayId
            || profile.Points is not { Length: 5 }) return null;
        var model = ProjectionCalibration.TryCreate(profile.Points);
        if (model is null) return null;
        var center = profile.Points[4];
        var mapped = model.Transform(center.Angle, center.Distance);
        if (mapped is null || !double.IsFinite(mapped.Value.X) || !double.IsFinite(mapped.Value.Y)
            || Math.Sqrt(Math.Pow(mapped.Value.X - center.ScreenX, 2)
            + Math.Pow(mapped.Value.Y - center.ScreenY, 2)) > 50) return null;
        return profile;
    }
    public static IReadOnlyList<(string Path, CalibrationProfile Profile)> ListSaved(string serial, string displayId)
    {
        if (string.IsNullOrWhiteSpace(serial) || string.IsNullOrWhiteSpace(displayId))
            return Array.Empty<(string, CalibrationProfile)>();
        var safe = string.Concat(serial.Where(char.IsLetterOrDigit));
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "EasyWall", "GameHost", "Calibrations");
        if (!Directory.Exists(folder)) return Array.Empty<(string, CalibrationProfile)>();
        var prefix = safe + "_" + DisplayKey(displayId);
        var results = new List<(string Path, CalibrationProfile Profile)>();
        foreach (var file in Directory.EnumerateFiles(folder, prefix + "*.json"))
        {
            try
            {
                var profile = JsonSerializer.Deserialize<CalibrationProfile>(File.ReadAllText(file));
                if (profile is { Points.Length: 5 } && profile.LidarSerial == serial && profile.DisplayId == displayId)
                    results.Add((file, profile));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
        }
        return results.OrderByDescending(p => p.Profile.SavedAt).ToArray();
    }
    public void Save(string serial, string displayId, float?[]? learnedDistances = null,
        float leftLimit = -6000, float rightLimit = 6000, float topLimit = 6000, float bottomLimit = -6000,
        bool useDisplayScaling = true, float minimumDistanceMm = 150, float deviationThresholdMm = 40, int rotationDegrees = 0, bool mirrorX = false, bool mirrorY = false, string? lidarConfigJson = null, int? projectionOffsetX = null, int? projectionOffsetY = null, string? name = null)
    {
        CalibrationMeasurement[] points;
        lock (_gate)
        {
            if (_completed.Count != _targets.Length) throw new InvalidOperationException("Öt mérési pont szükséges.");
            points = _completed.ToArray();
        }
        // User may explicitly save even an inaccurate or degenerate calibration.
        // Preserve the five raw measurements; runtime mapping is enabled only if solvable.
        if (learnedDistances is not null && learnedDistances.Length != 360)
            throw new ArgumentException("A tanult távolságoknak 360 eleműnek kell lenniük.", nameof(learnedDistances));
        if (string.IsNullOrWhiteSpace(serial) || string.IsNullOrWhiteSpace(displayId))
            throw new ArgumentException("LiDAR sorozatszám és kijelzőazonosító szükséges.");
        var safe = string.Concat(serial.Where(char.IsLetterOrDigit));
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EasyWall", "GameHost", "Calibrations");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, safe + "_" + DisplayKey(displayId) + "_" + DateTimeOffset.UtcNow.ToString("yyyyMMdd_HHmmss_fff") + ".json");
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(new CalibrationProfile(serial, displayId, DateTimeOffset.UtcNow, points, learnedDistances, _width, _height,
            leftLimit, rightLimit, topLimit, bottomLimit, useDisplayScaling, minimumDistanceMm, deviationThresholdMm, rotationDegrees, mirrorX, mirrorY, lidarConfigJson, projectionOffsetX, projectionOffsetY, name),
            new JsonSerializerOptions { WriteIndented = true }));
        File.Move(tmp, path, true);
    }
}

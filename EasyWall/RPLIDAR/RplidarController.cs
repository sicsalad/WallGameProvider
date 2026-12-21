using System.IO;
using System.IO.Ports;

namespace EasyWall.RPLIDAR;

/// <summary>
/// A1 standard scan implementation. Express requires a separate capsule decoder and is
/// intentionally rejected rather than silently using the wrong binary format.
/// </summary>
public sealed class RplidarController : IRplidarController
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly object _pointsLock = new();
    private readonly List<RplidarPoint> _points = new();
    private readonly string _expectedSerial;
    private readonly RplidarLearning _learning = new();
    private readonly RplidarCoordinateCalibration _coordinates = new();
    public bool HasCoordinateCalibration => _coordinates.IsCalibrated;
    public IReadOnlyList<RplidarCalibrationPoint> GetCalibrationPoints() => _coordinates.GetPoints();
    public void SetCalibrationPoints(IEnumerable<RplidarCalibrationPoint> points)
    {
        ThrowIfDisposed();
        _coordinates.SetPoints(points);
        RplidarCoordinateCalibration.Save(_expectedSerial, AngleDirection, AngleOffsetDegrees, _coordinates.GetPoints());
    }
    public void ClearCalibrationPoints() { ThrowIfDisposed(); _coordinates.Clear(); }
    public event EventHandler<RplidarDeviationEventArgs>? DeviationDetected;
    public bool IsLearning => _learning.IsLearning;
    public int LearnedAngleCount => _learning.LearnedAngleCount;
    public float DeviationThresholdPercent { get => _learning.ThresholdPercent; set => _learning.ThresholdPercent = value; }
    public float MinimumDistanceMm { get => _learning.MinimumDistanceMm; set => _learning.MinimumDistanceMm = value; }
    public float DeviationThresholdMm { get => _learning.DeviationThresholdMm; set => _learning.DeviationThresholdMm = value; }
    public float?[] GetLearnedDistances() => _learning.Snapshot();
    public float?[] GetLearningPreview() => _learning.LearningPreview();
    public int LearningAngleCount => _learning.LearningAngleCount;
    public int MeasuredAngleCount => _learning.MeasuredAngleCount;
    public void SetOrientation(int rotationDegrees, bool mirrorX, bool mirrorY) => _learning.SetOrientation(rotationDegrees, mirrorX, mirrorY);
    public void SetBoxLimits(float left, float right, float top, float bottom) => _learning.SetBoxLimits(left, right, top, bottom);
    public void LoadLearnedDistances(float?[] distances)
    {
        ThrowIfDisposed();
        _learning.Load(distances);
    }
    public void StartLearning() { ThrowIfDisposed(); _learning.Begin(); }
    public void StopLearning()
    {
        ThrowIfDisposed();
        if (!_learning.IsLearning) return;
        _learning.Finish();
        RplidarLearning.Save(_expectedSerial, AngleDirection, AngleOffsetDegrees, _learning.Snapshot());
    }
    public void ClearLearnedDistances() { ThrowIfDisposed(); _learning.Clear(); }

    private readonly List<AngleMeasurement> _currentRevolution = new();
    private AngleMeasurement[] _lastCompleteRevolution = Array.Empty<AngleMeasurement>();
    private bool _enableDistanceMap;
    private int _angleDirection = 1;
    private float _angleOffsetDegrees;

    /// <summary>+1 keeps the original direction, -1 mirrors it.</summary>
    public int AngleDirection
    {
        get { lock (_pointsLock) return _angleDirection; }
        set
        {
            if (value != 1 && value != -1) throw new ArgumentOutOfRangeException(nameof(value));
            lock (_pointsLock)
            {
                if (_angleDirection == value) return;
                _angleDirection = value;
                ClearMeasurements();
                RestoreMatchingProfile();
                RestoreMatchingCoordinates();
            }
        }
    }

    /// <summary>Offset in degrees, applied after direction; result wraps to [0,360).</summary>
    public float AngleOffsetDegrees
    {
        get { lock (_pointsLock) return _angleOffsetDegrees; }
        set
        {
            if (!float.IsFinite(value)) throw new ArgumentOutOfRangeException(nameof(value));
            lock (_pointsLock)
            {
                if (_angleOffsetDegrees == value) return;
                _angleOffsetDegrees = value;
                ClearMeasurements();
                RestoreMatchingProfile();
                RestoreMatchingCoordinates();
            }
        }
    }

    private void RestoreMatchingProfile()
    {
        _learning.Clear();
        var profile = RplidarLearning.TryLoad(_expectedSerial);
        if (profile is not null && profile.SerialNumber == _expectedSerial &&
            profile.AngleDirection == _angleDirection && profile.AngleOffsetDegrees == _angleOffsetDegrees)
            _learning.Load(profile.DistancesMillimeters);
    }

    private void RestoreMatchingCoordinates()
    {
        _coordinates.Clear();
        var profile = RplidarCoordinateCalibration.TryLoad(_expectedSerial);
        if (profile is not null && profile.SerialNumber == _expectedSerial &&
            profile.AngleDirection == _angleDirection && profile.AngleOffsetDegrees == _angleOffsetDegrees)
            _coordinates.SetPoints(profile.Points);
    }

    private void ClearMeasurements()
    {
        _points.Clear();
        _currentRevolution.Clear();
        _lastCompleteRevolution = Array.Empty<AngleMeasurement>();
    }

    private static float NormalizeAngle(float degrees)
    {
        degrees %= 360f;
        return degrees < 0 ? degrees + 360f : degrees;
    }

    public event EventHandler<RplidarPointEventArgs>? PointReceived;

    public bool EnableDistanceMap
    {
        get { lock (_pointsLock) return _enableDistanceMap; }
        set
        {
            lock (_pointsLock)
            {
                _enableDistanceMap = value;
                _currentRevolution.Clear();
                _lastCompleteRevolution = Array.Empty<AngleMeasurement>();
            }
        }
    }

    public AngleMeasurement? GetDistanceAtAngle(float angleDegrees, float toleranceDegrees = 0.5f)
    {
        if (!float.IsFinite(angleDegrees) || !float.IsFinite(toleranceDegrees) ||
            toleranceDegrees < 0 || toleranceDegrees > 180)
            throw new ArgumentOutOfRangeException(nameof(angleDegrees));
        angleDegrees = ((angleDegrees % 360f) + 360f) % 360f;
        lock (_pointsLock)
        {
            if (!_enableDistanceMap) return null;
            AngleMeasurement? nearest = null;
            var minDelta = toleranceDegrees;
            foreach (var m in _lastCompleteRevolution)
            {
                var delta = MathF.Abs(m.ActualAngle - angleDegrees);
                delta = MathF.Min(delta, 360f - delta);
                if (delta <= minDelta)
                {
                    minDelta = delta;
                    nearest = m;
                }
            }
            return nearest;
        }
    }

    public IReadOnlyList<AngleMeasurement> GetLastCompleteRevolution()
    {
        lock (_pointsLock) return _lastCompleteRevolution.ToArray();
    }

    private SerialPort? _port;
    private CancellationTokenSource? _scanCancel;
    private Task? _scanTask;
    private bool _disposed;
    public string SerialNumber => _expectedSerial;
    public string? PortName { get; private set; }
    public RplidarInfo? Info { get; private set; }
    public RplidarHealth? Health { get; private set; }
    public RplidarConnectionState State { get; private set; } = RplidarConnectionState.Disconnected;
    public bool IsMotorRunning { get; private set; }

    public RplidarController(RplidarDevice discovered)
    {
        if (discovered.Info is null) throw new ArgumentException("Only confirmed RPLIDAR devices can be opened.", nameof(discovered));
        _expectedSerial = discovered.Info.SerialNumber;
        Info = discovered.Info;
        PortName = discovered.PortName;
        RestoreMatchingProfile();
        RestoreMatchingCoordinates();
    }

    public async Task ConnectAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            ThrowIfDisposed();
            if (_port is { IsOpen: true }) return;
            if (_port is not null) { _port.Dispose(); _port = null; }
            // COM numbers may change. Resolve the same physical LiDAR by its GET_INFO serial.
            var found = (await new WindowsRplidarDeviceDiscovery().DiscoverAsync(cancellationToken))
                .FirstOrDefault(d => string.Equals(d.Info?.SerialNumber, _expectedSerial, StringComparison.OrdinalIgnoreCase));
            if (found is null) throw new IOException("The selected RPLIDAR serial number was not found.");
            var port = new SerialPort(found.PortName, 115200, Parity.None, 8, StopBits.One)
            { ReadTimeout = 500, WriteTimeout = 500, DtrEnable = false, RtsEnable = false };
            try
            {
                port.Open();
                _port = port;
                PortName = found.PortName;
                Info = found.Info;
                State = RplidarConnectionState.Connected;
                await RefreshHealthCoreAsync(cancellationToken);
            }
            catch
            {
                port.Dispose();
                _port = null;
                State = RplidarConnectionState.Disconnected;
                throw;
            }
        }
        finally { _gate.Release(); }
    }

    public async Task<RplidarHealth> RefreshHealthAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            ThrowIfDisposed();
            if (_port is not { IsOpen: true })
                throw new InvalidOperationException("A LiDAR nincs csatlakoztatva. Előbb csatlakozz az eszközhöz; ha az EasyWall már használja, ne nyiss második COM-kapcsolatot.");
            if (State == RplidarConnectionState.Scanning)
                throw new InvalidOperationException("Stop scanning before querying health.");
            return await RefreshHealthCoreAsync(cancellationToken);
        }
        finally { _gate.Release(); }
    }

    private Task<RplidarHealth> RefreshHealthCoreAsync(CancellationToken ct) => Task.Run(() =>
    {
        var port = RequirePort();
        port.DiscardInBuffer();
        port.Write(new byte[] { 0xA5, 0x52 }, 0, 2);
        var descriptor = ReadExactly(port, 7, ct, 2500);
        if (descriptor[0] != 0xA5 || descriptor[1] != 0x5A || descriptor[2] != 3 ||
            descriptor[3] != 0 || descriptor[4] != 0 || descriptor[5] != 0 || descriptor[6] != 6)
            throw new InvalidDataException("Invalid GET_HEALTH response descriptor.");
        var payload = ReadExactly(port, 3, ct, 2500);
        var status = payload[0] switch
        {
            0 => RplidarHealthStatus.Good,
            1 => RplidarHealthStatus.Warning,
            2 => RplidarHealthStatus.Error,
            _ => throw new InvalidDataException("Unknown health status.")
        };
        return Health = new RplidarHealth(status, (ushort)(payload[1] | payload[2] << 8), DateTimeOffset.UtcNow);
    }, ct);

    public async Task StartMotorAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            ThrowIfDisposed();
            var port = RequirePort();
            // The common CP2102 adapter uses active-low DTR motor control.
            port.DtrEnable = false;
            IsMotorRunning = true;
        }
        finally { _gate.Release(); }
    }

    public async Task StopMotorAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            ThrowIfDisposed();
            if (State == RplidarConnectionState.Scanning)
                throw new InvalidOperationException("Stop scan before stopping the motor.");
            if (_port is not null) _port.DtrEnable = true;
            IsMotorRunning = false;
        }
        finally { _gate.Release(); }
    }

    public async Task StartScanAsync(RplidarScanMode mode = RplidarScanMode.Normal, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            ThrowIfDisposed();
            if (mode == RplidarScanMode.Express)
                throw new NotSupportedException("Express scan capsule decoding is not implemented yet.");
            if (State == RplidarConnectionState.Scanning) throw new InvalidOperationException("Already scanning.");
            if (!IsMotorRunning) throw new InvalidOperationException("Start the motor first.");
            var port = RequirePort();
            port.DiscardInBuffer();
            port.Write(new byte[] { 0xA5, mode == RplidarScanMode.Force ? (byte)0x21 : (byte)0x20 }, 0, 2);
            var descriptor = await Task.Run(() => ReadExactly(port, 7, cancellationToken, 2500), cancellationToken);
            if (descriptor[0] != 0xA5 || descriptor[1] != 0x5A || descriptor[2] != 5 ||
                descriptor[3] != 0 || descriptor[4] != 0 || descriptor[5] != 0x40 || descriptor[6] != 0x81)
                throw new InvalidDataException("Invalid SCAN response descriptor.");
            lock (_pointsLock)
            {
                _points.Clear();
                _currentRevolution.Clear();
                _lastCompleteRevolution = Array.Empty<AngleMeasurement>();
            }
            _scanCancel = new CancellationTokenSource();
            State = RplidarConnectionState.Scanning;
            _scanTask = Task.Run(() => ReadScanLoop(port, _scanCancel.Token));
        }
        finally { _gate.Release(); }
    }

    private void ReadScanLoop(SerialPort port, CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var b = ReadExactly(port, 5, ct);
                var start = (b[0] & 1) != 0;
                if (((b[0] >> 1) & 1) == (start ? 1 : 0) || (b[1] & 1) == 0) continue;
                RplidarPoint point;
                lock (_pointsLock)
                {
                    var rawAngle = ((b[1] >> 1) | (b[2] << 7)) / 64f;
                    point = new RplidarPoint(
                        NormalizeAngle(rawAngle * _angleDirection + _angleOffsetDegrees),
                        (b[3] | (b[4] << 8)) / 4f,
                        (byte)(b[0] >> 2), start);
                    if (start)
                    {
                        if (_enableDistanceMap && _currentRevolution.Count > 0)
                            _lastCompleteRevolution = _currentRevolution.ToArray();
                        _currentRevolution.Clear();
                        _points.Clear();
                    }
                    _points.Add(point);
                    if (_points.Count > 8192) _points.Clear();
                    if (_enableDistanceMap && point.DistanceMillimeters > 0)
                        _currentRevolution.Add(new AngleMeasurement(
                            point.AngleDegrees, point.DistanceMillimeters, DateTimeOffset.UtcNow));
                    if (_currentRevolution.Count > 8192) _currentRevolution.Clear();
                }
                var deviation = _learning.Process(point);
                if (deviation is not null)
                {
                    var xy = _coordinates.Transform(deviation.AngleDegrees, deviation.DistanceMillimeters);
                    if (xy is { } position)
                        deviation = new RplidarDeviationEventArgs(deviation.AngleDegrees, deviation.DistanceMillimeters,
                            deviation.ReferenceDistanceMillimeters, deviation.DifferenceMillimeters, deviation.DifferencePercent)
                        { X = position.X, Y = position.Y };
                    try { DeviationDetected?.Invoke(this, deviation); }
                    catch (Exception) { /* Subscriber exceptions must not stop acquisition. */ }
                }
                try { PointReceived?.Invoke(this, new RplidarPointEventArgs(point)); }
                catch (Exception) { /* A subscriber must not terminate acquisition. */ }
            }
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or InvalidOperationException or OperationCanceledException)
        {
            // The caller can detect connection loss at the next operation.
        }
    }

    public IReadOnlyList<RplidarPoint> GetLatestPoints()
    {
        lock (_pointsLock) return _points.ToArray();
    }

    public async Task StopScanAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            ThrowIfDisposed();
            await StopScanCoreAsync();
        }
        finally { _gate.Release(); }
    }

    private async Task StopScanCoreAsync()
    {
        if (State != RplidarConnectionState.Scanning) return;
        _scanCancel?.Cancel();
        if (_scanTask is not null) await _scanTask;
        _scanCancel?.Dispose();
        _scanCancel = null;
        _scanTask = null;
        if (_port?.IsOpen == true)
        {
            _port.Write(new byte[] { 0xA5, 0x25 }, 0, 2);
            _port.DiscardInBuffer();
        }
        State = RplidarConnectionState.Connected;
    }

    public async Task DisconnectAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_disposed) return;
            await DisconnectCoreAsync();
        }
        finally { _gate.Release(); }
    }

    private async Task DisconnectCoreAsync()
    {
        try { await StopScanCoreAsync(); }
        finally
        {
            if (_port is not null)
            {
                try { if (_port.IsOpen) _port.DtrEnable = true; }
                catch (Exception ex) when (ex is IOException or InvalidOperationException) { }
                _port.Dispose();
                _port = null;
            }
            IsMotorRunning = false;
            State = RplidarConnectionState.Disconnected;
        }
    }

    private SerialPort RequirePort() => _port is { IsOpen: true } p ? p :
        throw new InvalidOperationException("RPLIDAR is not connected.");

    private void ThrowIfDisposed()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(RplidarController));
    }

    private static byte[] ReadExactly(SerialPort port, int count, CancellationToken ct, int timeoutMilliseconds = 0)
    {
        var deadline = timeoutMilliseconds > 0 ? DateTime.UtcNow.AddMilliseconds(timeoutMilliseconds) : DateTime.MaxValue;
        var data = new byte[count];
        for (var i = 0; i < count; i++)
        {
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                try { data[i] = (byte)port.ReadByte(); break; }
                catch (TimeoutException)
                {
                    if (!port.IsOpen || DateTime.UtcNow >= deadline) throw;
                }
            }
        }
        return data;
    }

    public async ValueTask DisposeAsync()
    {
        await _gate.WaitAsync();
        try
        {
            if (_disposed) return;
            await DisconnectCoreAsync();
            _disposed = true;
            State = RplidarConnectionState.Disposed;
        }
        finally { _gate.Release(); }
    }

    public void Dispose() => DisposeAsync().AsTask().GetAwaiter().GetResult();
}

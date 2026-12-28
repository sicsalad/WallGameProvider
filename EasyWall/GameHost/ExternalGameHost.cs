using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows;
using System.Drawing;

namespace EasyWall.GameHost;

/// <summary>Starts a windowed external game and places its top-level window on a physical display.
/// The game remains a native process; no duplicate game instance is created.</summary>
public sealed class ExternalGameHost : IDisposable
{
    private Process? _process;
    private IntPtr _attachedWindow;
    private bool _ownsProcess;
    public bool IsRunning => _process is { HasExited: false } && (_ownsProcess || (_attachedWindow != IntPtr.Zero && IsWindow(_attachedWindow)));
    public bool IsProcessAlive => _process is { HasExited: false };
    // Fullscreen transitions can recreate a Unity HWND without terminating the executable.
    public bool TryRefreshAttachedWindow()
    {
        if (!IsProcessAlive || _ownsProcess) return false;
        if (_attachedWindow != IntPtr.Zero && IsWindow(_attachedWindow)) return true;
        var replacement = RunningGameWindows.Discover().FirstOrDefault(w => w.ProcessId == _process!.Id);
        if (replacement is null) return false;
        _attachedWindow = replacement.Handle;
        return true;
    }

    public bool HasExited => _process is not null && (_process.HasExited || (!_ownsProcess && !IsWindow(_attachedWindow)));
    public void ReleaseExitedProcess()
    {
        if (!HasExited) return;
        ReleasePointer();
        _process?.Dispose();
        _process = null;
        _attachedWindow = IntPtr.Zero;
        _ownsProcess = false;
    }
    public int? ProcessId => IsRunning ? _process!.Id : null;
    public IntPtr WindowHandle => IsRunning ? (_ownsProcess ? _process!.MainWindowHandle : _attachedWindow) : IntPtr.Zero;
    public bool IsAttached => IsRunning && !_ownsProcess;

    public void Attach(RunningGameWindow window)
    {
        if (IsRunning) throw new InvalidOperationException("Előbb válaszd le vagy zárd be a jelenlegi játékot.");
        ReleaseExitedProcess();
        if (!IsWindow(window.Handle) || !IsWindowVisible(window.Handle))
            throw new InvalidOperationException("A kiválasztott játékablak már nem érhető el.");
        GetWindowThreadProcessId(window.Handle, out var currentPid);
        if (currentPid != (uint)window.ProcessId || currentPid == (uint)Environment.ProcessId)
            throw new InvalidOperationException("A játékablak azonosítója megváltozott. Frissítsd a listát.");
        var process = Process.GetProcessById(window.ProcessId);
        if (process.HasExited) { process.Dispose(); throw new InvalidOperationException("A folyamat időközben leállt."); }
        _process = process;
        _attachedWindow = window.Handle;
        _ownsProcess = false;
    }

    public void Detach()
    {
        ReleasePointer();
        if (!_ownsProcess)
        {
            _process?.Dispose();
            _process = null;
            _attachedWindow = IntPtr.Zero;
        }
    }

    // Screen capture requires the source window to remain visible and unobstructed.
    public PixelRect? ClientRectangle()
    {
        var hwnd = WindowHandle;
        if (hwnd == IntPtr.Zero || IsIconic(hwnd) || !GetClientRect(hwnd, out var rect)) return null;
        var origin = new NativePoint();
        if (!ClientToScreen(hwnd, ref origin)) return null;
        return new PixelRect(origin.X, origin.Y, rect.Right - rect.Left, rect.Bottom - rect.Top);
    }

    public BitmapSource? CaptureVisibleClient(bool allowDesktopFallback = true, bool nativeDesktopOnly = false)
    {
        var hwnd = WindowHandle;
        if (hwnd == IntPtr.Zero || IsIconic(hwnd) || !GetClientRect(hwnd, out var rect))
            return null;
        var width = rect.Right - rect.Left;
        var height = rect.Bottom - rect.Top;
        if (width <= 0 || height <= 0 || width > 8192 || height > 8192) return null;
        var origin = new NativePoint();
        if (!ClientToScreen(hwnd, ref origin)) return null;
        using var bitmap = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            // A directly displayed fullscreen Unity client is already on the desktop.
            // Avoid synchronous PrintWindow messages to that process (especially while it exits).
            if (nativeDesktopOnly)
                graphics.CopyFromScreen(origin.X, origin.Y, 0, 0, new System.Drawing.Size(width, height));
            else
            {
            // PrintWindow can capture many covered HWNDs without bringing them to the foreground.
            // Games using protected/exclusive GPU surfaces may still return blank frames.
            var hdc = graphics.GetHdc();
            bool captured;
            try { captured = PrintWindow(hwnd, hdc, 0x00000002); } // PW_CLIENTONLY
            finally { graphics.ReleaseHdc(hdc); }
            if (!captured && !allowDesktopFallback) return null;
            if (!captured)
                graphics.CopyFromScreen(origin.X, origin.Y, 0, 0, new System.Drawing.Size(width, height));
            }
        }
        var hbitmap = bitmap.GetHbitmap();
        try
        {
            var source = Imaging.CreateBitmapSourceFromHBitmap(hbitmap, IntPtr.Zero,
                Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();
            return source;
        }
        finally { DeleteObject(hbitmap); }
    }

    private bool _mouseDown;
    private IntPtr _pressedWindow;
    private ExternalMouseMode _mouseMode = ExternalMouseMode.Background;
    public ExternalMouseMode MouseMode
    {
        get => _mouseMode;
        set
        {
            if (_mouseMode == value) return;
            ReleasePointer();
            _mouseMode = value;
        }
    }

    public string TestClick(double normalizedX, double normalizedY)
    {
        var hwnd = WindowHandle;
        if (hwnd == IntPtr.Zero) return "Teszt: nincs aktív célablak.";
        var mode = MouseMode;
        ReleasePointer();
        bool down = PointerClient(normalizedX, normalizedY, "down");
        bool up = down && PointerClient(normalizedX, normalizedY, "up");
        return $"Tesztkattintás középen | PID {ProcessId} | HWND 0x{hwnd.ToInt64():X} | mód: {mode} | lenyomás: {(down ? "elküldve" : "hiba")} | felengedés: {(up ? "elküldve" : "hiba")}. A fogadó program reakcióját külön ellenőrizd.";
    }

    public bool ClickClient(double normalizedX, double normalizedY)
    {
        if (!PointerClient(normalizedX, normalizedY, "down")) return false;
        return PointerClient(normalizedX, normalizedY, "up");
    }

    public bool PointerClient(double normalizedX, double normalizedY, string action)
    {
        var hwnd = WindowHandle;
        if (hwnd == IntPtr.Zero || IsIconic(hwnd) || !GetClientRect(hwnd, out var rect)) return false;
        if (!double.IsFinite(normalizedX) || !double.IsFinite(normalizedY)
            || normalizedX < 0 || normalizedX > 1 || normalizedY < 0 || normalizedY > 1) return false;
        if (action is not ("down" or "move" or "up")) return false;

        int x = (int)Math.Round(normalizedX * Math.Max(0, rect.Right - rect.Left - 1));
        int y = (int)Math.Round(normalizedY * Math.Max(0, rect.Bottom - rect.Top - 1));
        if (_mouseMode == ExternalMouseMode.Background)
        {
            // WM_MOUSE* messages use CLIENT coordinates and never move the real system pointer.
            // Raw Input / DirectInput games may ignore these posted messages.
            // Route to the child control under the pointer when the application uses child HWNDs.
            // ChildWindowFromPointEx coordinates are relative to the parent CLIENT area.
            var target = _mouseDown && _pressedWindow != IntPtr.Zero ? _pressedWindow
                : ChildWindowFromPointEx(hwnd, new NativePoint { X = x, Y = y }, 0x0001 | 0x0002);
            if (target == IntPtr.Zero) target = hwnd;
            var targetPoint = new NativePoint { X = x, Y = y };
            if (target != hwnd) MapWindowPoints(hwnd, target, ref targetPoint, 1);
            var lParam = (IntPtr)(((targetPoint.Y & 0xFFFF) << 16) | (targetPoint.X & 0xFFFF));
            uint message = action switch
            {
                "down" => 0x0201, // WM_LBUTTONDOWN
                "up" => 0x0202,   // WM_LBUTTONUP
                _ => 0x0200       // WM_MOUSEMOVE
            };
            if (action == "up" && !_mouseDown) return true;
            if (action == "down" && _mouseDown) return true;
            var wParam = (IntPtr)(action == "up" ? 0 : (_mouseDown || action == "down" ? 0x0001 : 0));
            if (!PostMessage(target, message, wParam, lParam)) return false;
            if (action == "down") { _mouseDown = true; _pressedWindow = target; }
            if (action == "up") { _mouseDown = false; _pressedWindow = IntPtr.Zero; }
            return true;
        }

        var point = new NativePoint { X = x, Y = y };
        if (!ClientToScreen(hwnd, ref point)) return false;
        // Real mouse coordinates are signed desktop pixels, not primary-screen normalized values.
        // Never allow Windows to clamp an off-monitor point and click a different application.
        if (!System.Windows.Forms.Screen.AllScreens.Any(screen=>screen.Bounds.Contains(point.X,point.Y))) return false;
        SetForegroundWindow(hwnd);
        if (!SetCursorPos(point.X, point.Y)) return false;
        if (action == "down" && !_mouseDown)
        {
            if (!GetCursorPos(out var actual) || actual.X!=point.X || actual.Y!=point.Y) return false;
            var hitWindow=WindowFromPoint(actual);
            var root=GetAncestor(hwnd,2);
            if (hitWindow==IntPtr.Zero || root==IntPtr.Zero || GetAncestor(hitWindow,2)!=root) return false;
        }
        if (action == "down" && !_mouseDown)
        {
            mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero);
            _mouseDown = true;
        }
        else if (action == "up" && _mouseDown)
        {
            mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero);
            _mouseDown = false;
        }
        return true;
    }

    public bool Relocate(DisplayProfile display, int width, int height, int offsetX, int offsetY)
    {
        var hwnd = WindowHandle;
        if (hwnd == IntPtr.Zero) return false;
        var r = ProjectionGeometry.Placement(display, width, height, offsetX, offsetY);
        return SetWindowPos(hwnd, IntPtr.Zero, r.X, r.Y, r.Width, r.Height,
            SetWindowPosFlags.NOZORDER | SetWindowPosFlags.SHOWWINDOW);
    }

    public void Stop()
    {
        ReleasePointer();
        if (_process is null) return;
        if (!_ownsProcess) { Detach(); return; }
        if (!_process.HasExited && !_process.CloseMainWindow())
            throw new InvalidOperationException("A játék nem fogadta a bezárási kérést. Zárd be a saját ablakában.");
        ReleaseExitedProcess();
    }

    public void ReleasePointer()
    {
        if (!_mouseDown) return;
        if (_mouseMode == ExternalMouseMode.Background)
        {
            if (_pressedWindow != IntPtr.Zero && IsWindow(_pressedWindow))
                PostMessage(_pressedWindow, 0x0202, IntPtr.Zero, IntPtr.Zero);
        }
        else mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero);
        _mouseDown = false;
        _pressedWindow = IntPtr.Zero;
    }
    public void Dispose()
    {
        ReleasePointer();
        _process?.Dispose();
        _process = null;
        _attachedWindow = IntPtr.Zero;
        _ownsProcess = false;
    }

    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindow(IntPtr hwnd);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")]
    private static extern IntPtr ChildWindowFromPointEx(IntPtr hwndParent, NativePoint point, uint flags);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern int MapWindowPoints(IntPtr from, IntPtr to, ref NativePoint point, uint count);
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessage(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint { public int X, Y; }
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdcBlt, uint flags);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetClientRect(IntPtr hwnd, out NativeRect rect);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ClientToScreen(IntPtr hwnd, ref NativePoint point);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out NativePoint point);
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(NativePoint point);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr hwnd,uint flags);
    [DllImport("user32.dll")]
    private static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extraInfo);
    [DllImport("gdi32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(IntPtr hObject);

    [Flags]
    private enum SetWindowPosFlags : uint
    {
        NOZORDER = 0x0004,
        NOACTIVATE = 0x0010,
        SHOWWINDOW = 0x0040
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter,
        int x, int y, int width, int height, SetWindowPosFlags flags);
}

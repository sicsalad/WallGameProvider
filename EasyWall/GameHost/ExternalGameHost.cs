using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace EasyWall.GameHost;

/// <summary>Starts a windowed external game and places its top-level window on a physical display.
/// The game remains a native process; no duplicate game instance is created.</summary>
public sealed class ExternalGameHost : IDisposable
{
    private Process? _process;
    public bool IsRunning => _process is { HasExited: false };
    public int? ProcessId => IsRunning ? _process!.Id : null;

    public async Task StartAsync(string executable, DisplayProfile display, int width, int height, bool unityMode,
        CancellationToken cancellationToken = default)
    {
        if (!File.Exists(executable) || !string.Equals(Path.GetExtension(executable), ".exe", StringComparison.OrdinalIgnoreCase))
            throw new FileNotFoundException("Válassz létező Windows EXE-fájlt.", executable);
        if (!display.Online) throw new InvalidOperationException("A célkijelző jelenleg nincs csatlakoztatva.");
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        if (IsRunning) throw new InvalidOperationException("Már fut egy külső játék.");

        var args = unityMode ? $"-screen-fullscreen 0 -screen-width {width} -screen-height {height}" : "";
        var process = Process.Start(new ProcessStartInfo(executable)
        {
            WorkingDirectory = Path.GetDirectoryName(Path.GetFullPath(executable))!,
            Arguments = args,
            UseShellExecute = false
        }) ?? throw new InvalidOperationException("Nem sikerült elindítani a programot.");
        _process = process;
        try
        {
            var until = DateTime.UtcNow.AddSeconds(15);
            IntPtr hwnd = IntPtr.Zero;
            while (DateTime.UtcNow < until && !cancellationToken.IsCancellationRequested)
            {
                process.Refresh();
                if (process.HasExited) throw new InvalidOperationException("A külső program ablaknyitás előtt kilépett.");
                hwnd = process.MainWindowHandle;
                if (hwnd != IntPtr.Zero) break;
                await Task.Delay(150, cancellationToken);
            }
            cancellationToken.ThrowIfCancellationRequested();
            if (hwnd == IntPtr.Zero) throw new TimeoutException("15 másodpercen belül nem jelent meg a program főablaka.");
            var x = display.X + Math.Max(0, (display.Width - width) / 2);
            var y = display.Y + Math.Max(0, (display.Height - height) / 2);
            if (!SetWindowPos(hwnd, IntPtr.Zero, x, y, width, height,
                SetWindowPosFlags.NOZORDER | SetWindowPosFlags.NOACTIVATE | SetWindowPosFlags.SHOWWINDOW))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        }
        catch
        {
            // The launched program is left running if positioning fails, so the user can close it safely.
            throw;
        }
    }

    public void Stop()
    {
        if (_process is null) return;
        try
        {
            if (!_process.HasExited) _process.CloseMainWindow();
        }
        finally
        {
            _process.Dispose();
            _process = null;
        }
    }

    public void Dispose()
    {
        _process?.Dispose();
        _process = null;
    }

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

using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace EasyWall.GameHost;

/// <summary>Visible, top-level windows suitable for attaching to an already-running game.</summary>
public sealed record RunningGameWindow(int ProcessId, IntPtr Handle, string ProcessName, string Title)
{
    public string DisplayName => $"{ProcessName} (PID {ProcessId}) — {Title}";
    public override string ToString() => DisplayName;
}

public static class RunningGameWindows
{
    public static IReadOnlyList<RunningGameWindow> Discover()
    {
        var result = new List<RunningGameWindow>();
        var ownPid = Environment.ProcessId;
        EnumWindows((hwnd, _) =>
        {
            if (!IsWindowVisible(hwnd) || GetWindow(hwnd, 4) != IntPtr.Zero) return true; // GW_OWNER
            GetWindowThreadProcessId(hwnd, out var pid);
            if (pid == 0 || pid == ownPid) return true;
            var length = GetWindowTextLength(hwnd);
            if (length <= 0) return true;
            var title = new StringBuilder(Math.Min(length + 1, 2048));
            GetWindowText(hwnd, title, title.Capacity);
            if (string.IsNullOrWhiteSpace(title.ToString())) return true;
            try
            {
                using var process = Process.GetProcessById((int)pid);
                if (process.HasExited) return true;
                result.Add(new RunningGameWindow((int)pid, hwnd, process.ProcessName, title.ToString()));
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
            { /* Processes may exit or be protected while enumerating. */ }
            return true;
        }, IntPtr.Zero);
        return result.OrderBy(x => x.ProcessName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(x => x.Title, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(EnumWindowsCallback callback, IntPtr parameter);
    private delegate bool EnumWindowsCallback(IntPtr hwnd, IntPtr parameter);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, uint command);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int maxCount);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextLength(IntPtr hwnd);
}

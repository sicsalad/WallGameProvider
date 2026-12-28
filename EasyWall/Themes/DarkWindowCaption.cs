using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace EasyWall.Themes;

/// <summary>A natív Windows-címsor sötét megjelenése; a rendszer átméretezése,
/// maximalizálása, Snap és ablakkezelése változatlanul megmarad.</summary>
internal static class DarkWindowCaption
{
    internal static void Attach(Window window)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763)) return;

        void Apply()
        {
            var handle = new WindowInteropHelper(window).Handle;
            if (handle == IntPtr.Zero) return;
            int enabled = 1;
            // Windows 11 / újabb Windows 10: 20; korábbi Windows 10 buildek: 19.
            if (DwmSetWindowAttribute(handle, 20, ref enabled, sizeof(int)) != 0)
                _ = DwmSetWindowAttribute(handle, 19, ref enabled, sizeof(int));
        }

        if (new WindowInteropHelper(window).Handle != IntPtr.Zero) Apply();
        else window.SourceInitialized += (_, _) => Apply();
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}

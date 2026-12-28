using System.ComponentModel;
using System.Runtime.InteropServices;

namespace EasyWall.GameHost;

/// <summary>Ablak fizikai elhelyezése és a célmonitoron kívüli rész natív levágása.
/// A teljes játékfelület koordinátái változatlanok: a régió csak a megjelenítést vágja le.</summary>
internal static class ProjectionWindowPlacement
{
    public static void Apply(IntPtr hwnd, DisplayProfile display, PixelRect full)
    {
        var visible = ProjectionGeometry.VisiblePart(display, full);
        // A monitoron kívüli pixelek ne kerülhessenek másik monitorra.
        IntPtr region = IntPtr.Zero;
        if (visible != full)
        {
            if (visible.Width == 0 || visible.Height == 0)
                region = CreateRectRgn(0, 0, 0, 0);
            else
                region = CreateRectRgn(visible.X - full.X, visible.Y - full.Y,
                    visible.X - full.X + visible.Width, visible.Y - full.Y + visible.Height);
            if (region == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
        }
        if (SetWindowRgn(hwnd, region, true) == 0)
        {
            if (region != IntPtr.Zero) DeleteObject(region);
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }
        // Sikeres SetWindowRgn esetén a régió tulajdonjoga a Windowsé.
        if (!SetWindowPos(hwnd, IntPtr.Zero, full.X, full.Y, full.Width, full.Height, 0x0004 | 0x0010))
            throw new Win32Exception(Marshal.GetLastWin32Error());
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int SetWindowRgn(IntPtr hwnd, IntPtr region, [MarshalAs(UnmanagedType.Bool)] bool redraw);
    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern IntPtr CreateRectRgn(int left, int top, int right, int bottom);
    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr handle);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
}

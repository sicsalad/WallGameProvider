using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media.Imaging;
using Microsoft.Web.WebView2.Core;

namespace EasyWall.GameHost;

/// <summary>One live WebView2 game on the target display; the controller sees its screenshots.</summary>
public partial class WebProjectionWindow : Window
{
    private bool _capturing;
    public WebProjectionWindow(DisplayProfile display, int width, int height)
    {
        if (!display.Online) throw new InvalidOperationException("A kijelző nincs csatlakoztatva.");
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        InitializeComponent();
        WindowStartupLocation = WindowStartupLocation.Manual;
        // WPF window coordinates are DIPs; screen geometry is in physical pixels.
        // Set the actual native window rectangle after the HWND is created.
        SourceInitialized += (_, _) =>
        {
            var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            var x = display.PhysicalX + (display.PhysicalWidth - width) / 2;
            var y = display.PhysicalY + (display.PhysicalHeight - height) / 2;
            if (!SetWindowPos(hwnd, IntPtr.Zero, x, y, width, height, 0x0004 | 0x0040))
                throw new System.ComponentModel.Win32Exception(System.Runtime.InteropServices.Marshal.GetLastWin32Error());
        };
    }
    public async Task NavigateAsync(string url)
    {
        await ProjectionBrowser.EnsureCoreWebView2Async();
        ProjectionBrowser.CoreWebView2.Navigate(url);
    }
    public async Task<BitmapSource?> CaptureAsync()
    {
        if (_capturing || ProjectionBrowser.CoreWebView2 is null) return null;
        _capturing = true;
        try
        {
            using var stream = new MemoryStream();
            await ProjectionBrowser.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, stream);
            stream.Position = 0;
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            return image;
        }
        finally { _capturing = false; }
    }
    public async Task ClickAsync(double x, double y)
    {
        if (ProjectionBrowser.CoreWebView2 is null) return;
        var width = ProjectionBrowser.ActualWidth;
        var height = ProjectionBrowser.ActualHeight;
        if (width <= 0 || height <= 0 || x < 0 || x > 1 || y < 0 || y > 1) return;
        var px = x * width;
        var py = y * height;
        var core = ProjectionBrowser.CoreWebView2;
        await core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",
            JsonSerializer.Serialize(new { type = "mousePressed", x = px, y = py, button = "left", clickCount = 1 }));
        await core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",
            JsonSerializer.Serialize(new { type = "mouseReleased", x = px, y = py, button = "left", clickCount = 1 }));
    }
    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
}

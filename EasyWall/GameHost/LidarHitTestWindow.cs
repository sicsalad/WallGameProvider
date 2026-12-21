using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace EasyWall.GameHost;

/// <summary>Projected calibration-coordinate test: origin (0,0), bottom-right (max,max).</summary>
public sealed class LidarHitTestWindow : Window
{
    private readonly Canvas _canvas = new() { Background = Brushes.Black, ClipToBounds = true };
    private readonly List<(int Number, double X, double Y)> _hits = new();
    private readonly int _width, _height;
    public LidarHitTestWindow(DisplayProfile display, int width, int height, int offsetX, int offsetY)
    {
        _width = width; _height = height;
        Title = "EasyWall – LiDAR találat teszt";
        Background = Brushes.Black;
        Content = _canvas;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        var placement = ProjectionGeometry.Placement(display, width, height, offsetX, offsetY);
        // Physical display coordinates are pixels, WPF Window.Left/Width are DIPs.
        // Match the calibration projection's per-monitor positioning exactly.
        SourceInitialized += (_, _) =>
        {
            var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            if (!SetWindowPos(hwnd, IntPtr.Zero, placement.X, placement.Y,
                placement.Width, placement.Height, 0x0004 | 0x0040))
                throw new System.ComponentModel.Win32Exception(System.Runtime.InteropServices.Marshal.GetLastWin32Error());
        };
        _canvas.SizeChanged += (_, _) => Redraw();
        Loaded += (_, _) => Redraw();
        ContentRendered += (_, _) => Redraw();
    }
    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
    public void AddHit(int number, double x, double y)
    {
        _hits.Add((number, x, y));
        Redraw();
    }
    public void ClearHits() { _hits.Clear(); Redraw(); }
    private void Redraw()
    {
        _canvas.Children.Clear();
        var w = _canvas.ActualWidth; var h = _canvas.ActualHeight;
        if (w <= 0 || h <= 0 || _width <= 0 || _height <= 0) return;
        // The entire window is the calibrated rectangle: no title strip or margin.
        // A hit at (0,0) belongs to the top-left; (max,max) to the bottom-right.
        var border = new System.Windows.Shapes.Rectangle
        {
            Width = Math.Max(0, w - 2), Height = Math.Max(0, h - 2),
            Stroke = Brushes.Gray, StrokeThickness = 2, IsHitTestVisible = false
        };
        Canvas.SetLeft(border, 1); Canvas.SetTop(border, 1); _canvas.Children.Add(border);
        var info = new TextBlock
        {
            Text = $"LiDAR teszt | {_hits.Count} találat | {_width} × {_height} px",
            Foreground = Brushes.White, Background = Brushes.Black, FontSize = 13,
            IsHitTestVisible = false
        };
        Canvas.SetLeft(info, 10); Canvas.SetTop(info, 10); _canvas.Children.Add(info);
        foreach (var hit in _hits)
        {
            if (!double.IsFinite(hit.X) || !double.IsFinite(hit.Y)) continue;
            // Do not clamp out-of-bounds hits onto the canvas: that would fake their position.
            if (hit.X < 0 || hit.X > _width || hit.Y < 0 || hit.Y > _height) continue;
            double x = hit.X / _width * w, y = hit.Y / _height * h;
            var circle = new Ellipse { Width = 16, Height = 16, Stroke = Brushes.Yellow,
                StrokeThickness = 2, Fill = Brushes.Red, IsHitTestVisible = false };
            Canvas.SetLeft(circle, Math.Clamp(x - 8, 0, Math.Max(0, w - 16)));
            Canvas.SetTop(circle, Math.Clamp(y - 8, 0, Math.Max(0, h - 16)));
            _canvas.Children.Add(circle);
            var label = new TextBlock { Text = $"#{hit.Number}",
                Foreground = Brushes.Yellow, Background = Brushes.Black,
                FontSize = 14, IsHitTestVisible = false };
            Canvas.SetLeft(label, Math.Clamp(x + 9, 0, Math.Max(0, w - 45)));
            Canvas.SetTop(label, Math.Clamp(y + 9, 0, Math.Max(0, h - 24)));
            _canvas.Children.Add(label);
        }
    }
}

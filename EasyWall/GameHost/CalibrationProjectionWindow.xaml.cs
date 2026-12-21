using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace EasyWall.GameHost;

/// <summary>Shows the very same calibration target sequence on the physical display.
/// It is an overlay, not a second game instance.</summary>
public partial class CalibrationProjectionWindow : Window
{
    private CalibrationSnapshot? _snapshot;
    private bool _learning;
    private int _seconds;
    private readonly int _projectionWidth;
    private readonly int _projectionHeight;
    private double _targetDpiScaleX = 1, _targetDpiScaleY = 1;
    private readonly bool _useDisplayScaling;
    public CalibrationProjectionWindow(DisplayProfile display, int projectionWidth, int projectionHeight, int offsetX = 0, int offsetY = 0, bool useDisplayScaling = true)
    {
        if (!display.Online) throw new InvalidOperationException("A kijelző nincs csatlakoztatva.");
        if (projectionWidth <= 0 || projectionHeight <= 0) throw new ArgumentOutOfRangeException(nameof(projectionWidth));
        _useDisplayScaling = useDisplayScaling;
        _projectionWidth = projectionWidth;
        _projectionHeight = projectionHeight;
        InitializeComponent();
        var rect = ProjectionGeometry.Placement(display, projectionWidth, projectionHeight, offsetX, offsetY);
        WindowStartupLocation = WindowStartupLocation.Manual;
        SourceInitialized += (_, _) =>
        {
            var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            var dpi = GetDpiForWindow(hwnd);
            if (dpi > 0) _targetDpiScaleX = _targetDpiScaleY = dpi / 96d;
            if (!SetWindowPos(hwnd, IntPtr.Zero, rect.X, rect.Y, rect.Width, rect.Height, 0x0004 | 0x0040))
                throw new System.ComponentModel.Win32Exception(System.Runtime.InteropServices.Marshal.GetLastWin32Error());
            var visualDpi = VisualTreeHelper.GetDpi(this);
            _targetDpiScaleX = visualDpi.DpiScaleX;
            _targetDpiScaleY = visualDpi.DpiScaleY;
            // WPF positions targets in DIPs; actual canvas dimensions are used so
            // per-monitor scaling is applied once by WPF, not multiplied again.
        };
    }
    public void Update(CalibrationSnapshot? snapshot, bool learning, int seconds = 0)
    {
        _snapshot = snapshot;
        _learning = learning;
        _seconds = seconds;
        Draw();
    }
    public void ShowOrientation(IReadOnlyList<(double X, double Y)> scan, float?[] background,
        double left, double right, double top, double bottom, double range)
    {
        if (TargetsCanvas is null) return;
        _learning = false;
        TargetsCanvas.Children.Clear();
        ProgressText.Text = "1. szakasz – LiDAR tájolás és határok | Folytatás a vezérlőablakban";
        var w = TargetsCanvas.ActualWidth; var h = TargetsCanvas.ActualHeight;
        if (w < 10 || h < 10 || range <= 0) return;
        var radius = Math.Min(w, h) * .42;
        var cx = w / 2; var cy = h / 2;
        double X(double mm) => cx + mm / range * radius;
        double Y(double mm) => cy - mm / range * radius;
        var rect = new System.Windows.Shapes.Rectangle { Width = Math.Abs(X(right)-X(left)), Height = Math.Abs(Y(bottom)-Y(top)),
            Stroke = Brushes.Orange, StrokeThickness = 3, StrokeDashArray = new DoubleCollection { 6, 4 } };
        Canvas.SetLeft(rect, Math.Min(X(left), X(right))); Canvas.SetTop(rect, Math.Min(Y(top), Y(bottom)));
        TargetsCanvas.Children.Add(rect);
        var contour = new Polyline { Stroke = Brushes.White, StrokeThickness = 2 };
        for (int i = 0; i < background.Length; i++)
            if (background[i] is > 0)
            {
                var a = (i + .5) * Math.PI / 180d;
                contour.Points.Add(new Point(X(Math.Cos(a)*background[i]!.Value), Y(Math.Sin(a)*background[i]!.Value)));
            }
        TargetsCanvas.Children.Add(contour);
        foreach (var p in scan.Take(2000))
        {
            var dot = new Ellipse { Width = 3, Height = 3, Fill = Brushes.LightGreen };
            Canvas.SetLeft(dot, X(p.X)-1.5); Canvas.SetTop(dot, Y(p.Y)-1.5);
            TargetsCanvas.Children.Add(dot);
        }
        var center = new Ellipse { Width = 10, Height = 10, Fill = Brushes.DodgerBlue };
        Canvas.SetLeft(center, cx-5); Canvas.SetTop(center, cy-5); TargetsCanvas.Children.Add(center);
        void Label(string value, double x, double y)
        {
            var t = new TextBlock { Text = value, Foreground = Brushes.Yellow, FontSize = 17,
                Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(190, 12, 22, 36)) };
            Canvas.SetLeft(t, Math.Clamp(x, 0, Math.Max(0,w-150)));
            Canvas.SetTop(t, Math.Clamp(y, 45, Math.Max(45,h-30)));
            TargetsCanvas.Children.Add(t);
        }
        Label($"Bal {left:0} mm", X(left), Y((top+bottom)/2));
        Label($"Jobb {right:0} mm", X(right), Y((top+bottom)/2));
        Label($"Fent {top:0} mm", X((left+right)/2), Y(top));
        Label($"Lent {bottom:0} mm", X((left+right)/2), Y(bottom));
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);
    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
    private void TargetsCanvas_SizeChanged(object sender, SizeChangedEventArgs e) => Draw();
    private void Draw()
    {
        if (TargetsCanvas is null) return;
        TargetsCanvas.Children.Clear();
        if (_learning)
        {
            ProgressText.Text = $"Háttértanulás – {_seconds} mp. Ne érj a falhoz!";
            return;
        }
        ProgressText.Text = _snapshot?.Completed == true
            ? $"Kalibráció kész – jóváhagyás a vezérlőablakban | DPI {_targetDpiScaleX * 100:0}% | korrekció {(_useDisplayScaling ? "BE" : "KI")}"
            : _snapshot?.Ready == true ? "SÁRGA: elegendő minta. Vedd el az ujjad, majd nyomd meg a Rendben gombot!" : $"PIROS: várakozik | KÉK: érintés | SÁRGA: elegendő minta | DPI {_targetDpiScaleX * 100:0}% | korrekció {(_useDisplayScaling ? "BE" : "KI")}";
        if (_snapshot is null) return;
        var width = TargetsCanvas.ActualWidth;
        var height = TargetsCanvas.ActualHeight;
        if (width <= 0 || height <= 0) return;
        // The target area is centred inside the selected display. Never stretch calibration
        // geometry to the full display if the configured projection is smaller.
        // Normal mode uses WPF's per-monitor DIP conversion. Diagnostic mode
        // treats physical projection pixels as logical units to test DPI mismatch.
        var targetWidth = _useDisplayScaling ? width : _projectionWidth;
        var targetHeight = _useDisplayScaling ? height : _projectionHeight;
        var offsetX = _useDisplayScaling ? 0d : (width - targetWidth) / 2;
        var offsetY = _useDisplayScaling ? 0d : (height - targetHeight) / 2;
        var current = _snapshot.Points.FirstOrDefault(p => !p.Done);
        foreach (var point in _snapshot.Points)
        {
            if (!point.Done && point.Number != current?.Number) continue;
            var dot = new Ellipse
            {
                Width = point.Done ? 26 : 40,
                Height = point.Done ? 26 : 40,
                Fill = point.Done ? Brushes.LimeGreen : _snapshot.Ready ? Brushes.Gold : _snapshot.Touching ? Brushes.DodgerBlue : Brushes.Red,
                Stroke = Brushes.White,
                StrokeThickness = 3
            };
            Canvas.SetLeft(dot, offsetX + point.X * targetWidth - dot.Width / 2);
            Canvas.SetTop(dot, offsetY + point.Y * targetHeight - dot.Height / 2);
            TargetsCanvas.Children.Add(dot);
            var live = !point.Done && point.Number == current?.Number && _snapshot.LiveAngle.HasValue;
            var details = live
                ? $"\\nLiDAR: {_snapshot.LiveAngle:0.0}° | {_snapshot.LiveDistance:0} mm | {_snapshot.SampleCount} minta"
                  + (_snapshot.EstimatedX is { } sx && _snapshot.EstimatedY is { } sy ? $"\\nBecsült: {sx:0} × {sy:0} px" : "")
                : "";
            var label = new TextBlock {
                Text = $"{point.Number}. {point.Label}\\n{point.X * _projectionWidth:0} × {point.Y * _projectionHeight:0} px" + details,
                Foreground = Brushes.White, FontSize = 20, Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(190, 12, 22, 36)),
                Padding = new Thickness(7)
            };
            Canvas.SetLeft(label, offsetX + point.X * targetWidth + 24);
            Canvas.SetTop(label, offsetY + point.Y * targetHeight + 18);
            TargetsCanvas.Children.Add(label);
        }
    }
}

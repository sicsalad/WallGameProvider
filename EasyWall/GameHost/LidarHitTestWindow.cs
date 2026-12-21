using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace EasyWall.GameHost;

/// <summary>Persistent, projected hit diagnostics. Only Clear removes recorded points.</summary>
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
        WindowStartupLocation = WindowStartupLocation.Manual;
        var placement = ProjectionGeometry.Placement(display, width, height, offsetX, offsetY);
        Left = placement.X; Top = placement.Y; Width = placement.Width; Height = placement.Height;
        _canvas.SizeChanged += (_, _) => Redraw();
        Redraw();
    }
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
        var title = new TextBlock { Text = $"LiDAR TESZT – {_hits.Count} találat (törlés az EasyWall vezérlőablakban)",
            Foreground = Brushes.White, FontSize = 20, IsHitTestVisible = false };
        Canvas.SetLeft(title, 20); Canvas.SetTop(title, 12); _canvas.Children.Add(title);
        foreach (var hit in _hits)
        {
            double x = hit.X / _width * w, y = hit.Y / _height * h;
            var circle = new Ellipse { Width = 22, Height = 22, Stroke = Brushes.Yellow,
                StrokeThickness = 2, Fill = Brushes.Red, IsHitTestVisible = false };
            Canvas.SetLeft(circle, x - 11); Canvas.SetTop(circle, y - 11); _canvas.Children.Add(circle);
            var label = new TextBlock { Text = $"#{hit.Number}  X={hit.X:0} Y={hit.Y:0} px",
                Foreground = Brushes.Yellow, Background = Brushes.Black, FontSize = 14, IsHitTestVisible = false };
            Canvas.SetLeft(label, Math.Clamp(x + 13, 0, Math.Max(0, w - 190)));
            Canvas.SetTop(label, Math.Clamp(y + 12, 0, Math.Max(0, h - 25)));
            _canvas.Children.Add(label);
        }
    }
}

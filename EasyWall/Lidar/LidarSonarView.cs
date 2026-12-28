using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;
using Pen = System.Windows.Media.Pen;

namespace EasyWall.Lidar;

/// <summary>A fizikai és transzformált pontok egy közös, izotrop (azonos X/Y léptékű) vásznon.
/// Az eltolás az egész nézetet mozgatja, a pontokat nem szorítjuk sem körbe, sem a vászon szélére.</summary>
public sealed class LidarSonarView : FrameworkElement
{
    private LidarPoint[] _previous = [], _current = [], _filteredPrevious = [], _filteredCurrent = [];
    private const double BaseRange = 6000;
    private double _zoom = 1, _panX, _panY;
    private bool _showPoints = true, _showFilteredPoints, _showConverted = true;
    private static readonly Brush BackgroundBrush = FrozenBrush(0x0B, 0x17, 0x22);
    private static readonly Brush ScaleBrush = FrozenBrush(0x92, 0xA8, 0xBA);
    private static readonly Brush RawPrevious = FrozenBrush(0x35, 0x6A, 0x9E);
    private static readonly Brush RawCurrent = FrozenBrush(0x80, 0xC9, 0xFF);
    private static readonly Brush FilteredPrevious = FrozenBrush(0xB5, 0x71, 0x2D);
    private static readonly Brush FilteredCurrent = FrozenBrush(0xFF, 0xBF, 0x62);
    private static readonly Brush ConvertedPrevious = FrozenBrush(0x25, 0x86, 0x72);
    private static readonly Brush ConvertedCurrent = FrozenBrush(0x57, 0xFD, 0xA9);
    private static readonly Pen GridPen = FrozenPen(FrozenBrush(0x2A, 0x43, 0x55), 1);
    private static readonly Pen OriginPen = FrozenPen(Brushes.White, 2);

    /// <summary>A UI-szálról átvett változtathatatlan pillanatképek, eltolás mm-ben.</summary>
    internal void Update(LidarPoint[] previous, LidarPoint[] current, LidarPoint[] filteredPrevious,
        LidarPoint[] filteredCurrent, double zoom, double panX, double panY, bool showPoints, bool showFilteredPoints, bool showConverted)
    {
        _previous = previous; _current = current; _filteredPrevious = filteredPrevious; _filteredCurrent = filteredCurrent;
        _zoom = Math.Clamp(zoom, .1, 20); _panX = panX; _panY = panY;
        _showPoints = showPoints; _showFilteredPoints = showFilteredPoints; _showConverted = showConverted;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double width = ActualWidth, height = ActualHeight;
        if (width <= 0 || height <= 0) return;
        var bounds = new Rect(0, 0, width, height);
        dc.DrawRectangle(BackgroundBrush, null, bounds);
        double scale = Math.Max(1, Math.Min(width, height) / 2 - 20) / BaseRange * _zoom;
        // A fizikai origo és a teljes rács ugyanazzal a közös eltolással mozog.
        var center = new Point(width / 2 + _panX * scale, height / 2 + _panY * scale);
        dc.PushClip(new RectangleGeometry(bounds));
        // Állandó 1500 mm beosztás; zoomoláskor a körök mérete nő, nem deformálódik.
        for (int i = 1; i <= 16; i++)
        {
            double r = i * 1500 * scale;
            dc.DrawEllipse(null, GridPen, center, r, r);
            DrawText(dc, $"{i * 1500}", new Point(center.X + 5, center.Y - r + 2));
        }
        dc.DrawLine(GridPen, new Point(0, center.Y), new Point(width, center.Y));
        dc.DrawLine(GridPen, new Point(center.X, 0), new Point(center.X, height));
        DrawText(dc, "0° →", new Point(width - 43, center.Y + 4));
        DrawText(dc, "180°", new Point(3, center.Y + 4));
        DrawText(dc, "270° ↑", new Point(center.X + 5, 3));
        DrawText(dc, "90°", new Point(center.X + 5, height - 19));
        if (_showPoints)
        {
            DrawPoints(dc, _previous, center, scale, RawPrevious, 1.65, false, bounds);
            DrawPoints(dc, _current, center, scale, RawCurrent, 2.15, false, bounds);
        }
        if (_showFilteredPoints)
        {
            DrawPoints(dc, _filteredPrevious, center, scale, FilteredPrevious, 2, false, bounds);
            DrawPoints(dc, _filteredCurrent, center, scale, FilteredCurrent, 2.7, false, bounds);
        }
        if (_showConverted)
        {
            DrawPoints(dc, _filteredPrevious, center, scale, ConvertedPrevious, 2, true, bounds);
            DrawPoints(dc, _filteredCurrent, center, scale, ConvertedCurrent, 2.7, true, bounds);
        }
        // Ez mindig a hardver (0,0) pontja, nem a konvertált koordinátarendszer kezdőpontja.
        dc.DrawLine(OriginPen, new Point(center.X - 8, center.Y), new Point(center.X + 8, center.Y));
        dc.DrawLine(OriginPen, new Point(center.X, center.Y - 8), new Point(center.X, center.Y + 8));
        DrawText(dc, "LiDAR (0,0)", new Point(center.X + 10, center.Y + 8));
        dc.Pop();
    }

    private static void DrawPoints(DrawingContext dc, IEnumerable<LidarPoint> points, Point center,
        double scale, Brush brush, double dotRadius, bool converted, Rect bounds)
    {
        foreach (var p in points)
        {
            if (p.DistanceMillimeters <= 0) continue;
            double x = converted ? p.ConvertedX : p.X, y = converted ? p.ConvertedY : p.Y;
            if (!double.IsFinite(x) || !double.IsFinite(y)) continue;
            var at = new Point(center.X + x * scale, center.Y + y * scale);
            // Csak valóban kilógó pontot hagyunk ki; semmilyen koordinátát nem clampelünk.
            if (at.X < -dotRadius || at.Y < -dotRadius || at.X > bounds.Width + dotRadius || at.Y > bounds.Height + dotRadius) continue;
            dc.DrawEllipse(brush, null, at, dotRadius, dotRadius);
        }
    }

    private void DrawText(DrawingContext dc, string text, Point position)
    {
        dc.DrawText(new FormattedText(text, CultureInfo.CurrentCulture, System.Windows.FlowDirection.LeftToRight,
            new Typeface("Segoe UI"), 11, ScaleBrush, VisualTreeHelper.GetDpi(this).PixelsPerDip), position);
    }
    private static Brush FrozenBrush(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b)); brush.Freeze(); return brush;
    }
    private static Pen FrozenPen(Brush brush, double width)
    {
        var pen = new Pen(brush, width); pen.Freeze(); return pen;
    }
}

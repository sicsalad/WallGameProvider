using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;
using Pen = System.Windows.Media.Pen;

namespace EasyWall.Lidar;

/// <summary>Hatékony WPF rajzfelület: pontonként nem hoz létre külön vezérlőt, hanem egyetlen rajzolási menetben jeleníti meg a szonárt.</summary>
public sealed class LidarSonarView : FrameworkElement
{
    /// <summary>A legutóbbi teljes és a jelenlegi fordulat nyers mérései.</summary>
    private LidarPoint[] _previous = [], _current = [];
    /// <summary>A szűrőláncon átjutott előző és aktuális fordulat koordinátás pontjai.</summary>
    private LidarPointXYEventArgs[] _filteredPrevious = [], _filteredCurrent = [];
    /// <summary>A nagyítás nélküli milliméteres sugár.</summary>
    private const double BaseRange = 6000;
    /// <summary>A felületen állított optikai nagyítás (a LiDAR mérését nem változtatja meg).</summary>
    private double _zoom = 1;
    /// <summary>A nyers pontok megjelenítésének kapcsolója.</summary>
    private bool _showPoints = true;
    /// <summary>A szűrt X/Y réteg független megjelenítési kapcsolója.</summary>
    private bool _showFilteredPoints;
    /// <summary>A radar sötét háttere, a skála és a pontok rajzeszközei.</summary>
    private static readonly Brush BackgroundBrush = FrozenBrush(0x0B, 0x17, 0x22);
    /// <summary>A skálafeliratok színe.</summary>
    private static readonly Brush ScaleBrush = FrozenBrush(0x92, 0xA8, 0xBA);
    /// <summary>Az előző kör mérési pontjainak színe.</summary>
    private static readonly Brush PreviousBrush = FrozenBrush(0x25, 0x86, 0x72);
    /// <summary>Az aktuális fordulat új mérési pontjainak színe.</summary>
    private static readonly Brush CurrentBrush = FrozenBrush(0x57, 0xFD, 0xA9);
    /// <summary>Az előző kör szűrt pontjainak sötétebb narancssárga színe.</summary>
    private static readonly Brush FilteredPreviousBrush = FrozenBrush(0xB5, 0x71, 0x2D);
    /// <summary>Az aktuális szűrt pontok jól megkülönböztethető világos narancssárga színe.</summary>
    private static readonly Brush FilteredCurrentBrush = FrozenBrush(0xFF, 0xBF, 0x62);
    /// <summary>A szonárrács vonalainak rajzeszköze.</summary>
    private static readonly Pen GridPen = FrozenPen(FrozenBrush(0x2A, 0x43, 0x55), 1);

    /// <summary>A jelenlegi szonár-pillanatkép és megjelenítési beállítások alkalmazása az UI-szálról.</summary>
    internal void Update(LidarPoint[] previous, LidarPoint[] current,
        LidarPointXYEventArgs[] filteredPrevious, LidarPointXYEventArgs[] filteredCurrent,
        double zoom, bool showPoints, bool showFilteredPoints)
    {
        _previous = previous;
        _current = current;
        _filteredPrevious = filteredPrevious;
        _filteredCurrent = filteredCurrent;
        _zoom = Math.Clamp(zoom, .5, 8);
        _showPoints = showPoints;
        _showFilteredPoints = showFilteredPoints;
        InvalidateVisual();
    }

    /// <summary>A háttér, milliméteres körskála, tengelyek és valós polárkoordinátájú pontok megrajzolása.</summary>
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double width = ActualWidth, height = ActualHeight;
        if (width <= 0 || height <= 0) return;
        dc.DrawRectangle(BackgroundBrush, null, new Rect(0, 0, width, height));
        double radius = Math.Min(width, height) / 2 - 31;
        if (radius < 15) return;
        var center = new Point(width / 2, height / 2);
        double range = BaseRange / _zoom;
        for (int i = 1; i <= 4; i++)
        {
            double r = radius * i / 4;
            dc.DrawEllipse(null, GridPen, center, r, r);
            DrawText(dc, $"{range * i / 4:0}", new Point(center.X + 5, center.Y - r + 2));
        }
        dc.DrawLine(GridPen, new Point(center.X - radius, center.Y), new Point(center.X + radius, center.Y));
        dc.DrawLine(GridPen, new Point(center.X, center.Y - radius), new Point(center.X, center.Y + radius));
        DrawText(dc, "0°", new Point(center.X + radius + 4, center.Y - 19));
        DrawText(dc, "90°", new Point(center.X - 12, center.Y - radius - 23));
        DrawText(dc, "180°", new Point(Math.Max(1, center.X - radius - 33), center.Y - 19));
        DrawText(dc, "270°", new Point(center.X - 15, center.Y + radius + 5));

        if (_showPoints || _showFilteredPoints)
        {
            dc.PushClip(new EllipseGeometry(center, radius, radius));
            if (_showPoints)
            {
                DrawPoints(dc, _previous, center, radius / range, range, PreviousBrush, 1.65);
                DrawPoints(dc, _current, center, radius / range, range, CurrentBrush, 2.15);
            }
            if (_showFilteredPoints)
            {
                DrawFilteredPoints(dc, _filteredPrevious, center, radius / range, range, FilteredPreviousBrush, 2.0);
                DrawFilteredPoints(dc, _filteredCurrent, center, radius / range, range, FilteredCurrentBrush, 2.7);
            }
            dc.Pop();
        }
        dc.DrawEllipse(Brushes.White, null, center, 3.5, 3.5);
    }

    /// <summary>Nyers polárpontok rajzolása; az érvénytelen nulla távolságok és a zoomkörön kívüli pontok nem kerülnek a vászonra.</summary>
    private static void DrawPoints(DrawingContext dc, IEnumerable<LidarPoint> points, Point center,
        double scale, double range, Brush brush, double dotRadius)
    {
        foreach (var p in points)
        {
            if (p.DistanceMillimeters <= 0 || p.DistanceMillimeters > range) continue;
            double radians = p.AngleDegrees * Math.PI / 180;
            double distance = p.DistanceMillimeters * scale;
            var at = new Point(center.X + Math.Cos(radians) * distance, center.Y - Math.Sin(radians) * distance);
            dc.DrawEllipse(brush, null, at, dotRadius, dotRadius);
        }
    }

    /// <summary>A szűrt eseményben kapott X/Y koordinátákat közvetlenül rajzolja;
    /// a matematikai pozitív Y felfelé, a WPF pozitív Y lefelé mutat. Érvénytelen vagy skálán kívüli pontot kihagy.</summary>
    private static void DrawFilteredPoints(DrawingContext dc, IEnumerable<LidarPointXYEventArgs> points,
        Point center, double scale, double range, Brush brush, double dotRadius)
    {
        foreach (var p in points)
        {
            if (p.Point.DistanceMillimeters <= 0 || !double.IsFinite(p.X) || !double.IsFinite(p.Y)
                || p.X * p.X + p.Y * p.Y > range * range) continue;
            var at = new Point(center.X + p.X * scale, center.Y - p.Y * scale);
            dc.DrawEllipse(brush, null, at, dotRadius, dotRadius);
        }
    }

    /// <summary>Skálafelirat a kijelző aktuális DPI-jával.</summary>
    private void DrawText(DrawingContext dc, string text, Point position)
    {
        dc.DrawText(new FormattedText(text, CultureInfo.CurrentCulture, System.Windows.FlowDirection.LeftToRight,
            new Typeface("Segoe UI"), 11, ScaleBrush, VisualTreeHelper.GetDpi(this).PixelsPerDip), position);
    }

    /// <summary>Megosztható, változtathatatlan ecset készítése.</summary>
    private static Brush FrozenBrush(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    /// <summary>Megosztható, változtathatatlan toll készítése.</summary>
    private static Pen FrozenPen(Brush brush, double width)
    {
        var pen = new Pen(brush, width);
        pen.Freeze();
        return pen;
    }
}

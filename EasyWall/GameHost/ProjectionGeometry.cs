namespace EasyWall.GameHost;

/// <summary>Physical pixel rectangle and source-content mapping for a target display.</summary>
public readonly record struct PixelRect(int X, int Y, int Width, int Height);
public readonly record struct ContentRect(double X, double Y, double Width, double Height);

public static class ProjectionGeometry
{
    public static PixelRect Placement(DisplayProfile display, int width, int height, int offsetX = 0, int offsetY = 0)
    {
        if (!display.Online || display.PhysicalWidth <= 0 || display.PhysicalHeight <= 0)
            throw new InvalidOperationException("A célkijelző nem érhető el.");
        if (width <= 0 || height <= 0 || width > display.PhysicalWidth || height > display.PhysicalHeight)
            throw new ArgumentOutOfRangeException(nameof(width), "A vetítési terület nem lehet nagyobb a fizikai kijelzőnél.");
        var x = checked(display.PhysicalX + (display.PhysicalWidth - width) / 2 + offsetX);
        var y = checked(display.PhysicalY + (display.PhysicalHeight - height) / 2 + offsetY);
        if (x < display.PhysicalX || y < display.PhysicalY ||
            (long)x + width > (long)display.PhysicalX + display.PhysicalWidth ||
            (long)y + height > (long)display.PhysicalY + display.PhysicalHeight)
            throw new ArgumentOutOfRangeException(nameof(offsetX), "A vetítési téglalap kilóg a kijelzőről.");
        return new PixelRect(x, y, width, height);
    }

    public static ContentRect Content(int sourceWidth, int sourceHeight, int targetWidth, int targetHeight, ImageFitMode mode)
    {
        if (sourceWidth <= 0 || sourceHeight <= 0 || targetWidth <= 0 || targetHeight <= 0)
            throw new ArgumentOutOfRangeException(nameof(sourceWidth));
        if (mode == ImageFitMode.Stretch) return new ContentRect(0, 0, targetWidth, targetHeight);
        var factor = mode == ImageFitMode.Fill
            ? Math.Max((double)targetWidth / sourceWidth, (double)targetHeight / sourceHeight)
            : Math.Min((double)targetWidth / sourceWidth, (double)targetHeight / sourceHeight);
        var w = sourceWidth * factor;
        var h = sourceHeight * factor;
        return new ContentRect((targetWidth - w) / 2, (targetHeight - h) / 2, w, h);
    }

    // Target-normalized point to source-normalized point. False means a Fit letterbox bar.
    public static bool TryTargetToSource(double x, double y, int sourceWidth, int sourceHeight,
        int targetWidth, int targetHeight, ImageFitMode mode, out double sx, out double sy)
    {
        sx = sy = 0;
        if (!double.IsFinite(x) || !double.IsFinite(y) || x < 0 || x > 1 || y < 0 || y > 1) return false;
        var r = Content(sourceWidth, sourceHeight, targetWidth, targetHeight, mode);
        sx = (x * targetWidth - r.X) / r.Width;
        sy = (y * targetHeight - r.Y) / r.Height;
        return sx >= 0 && sx <= 1 && sy >= 0 && sy <= 1;
    }
}

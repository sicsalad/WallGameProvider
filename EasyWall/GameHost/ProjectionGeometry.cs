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
        if (width <= 0 || height <= 0)
            throw new ArgumentOutOfRangeException(nameof(width), "A vetítési méret legyen pozitív.");
        var x = checked((int)((long)display.PhysicalX + ((long)display.PhysicalWidth - width) / 2 + offsetX));
        var y = checked((int)((long)display.PhysicalY + ((long)display.PhysicalHeight - height) / 2 + offsetY));
        return new PixelRect(x, y, width, height);
    }

    /// <summary>A teljes vetítési téglalap és a kijelző metszete fizikai pixelekben.</summary>
    public static PixelRect VisiblePart(DisplayProfile display, PixelRect placement) =>
        Intersection(placement, new PixelRect(display.PhysicalX, display.PhysicalY, display.PhysicalWidth, display.PhysicalHeight));

    public static PixelRect Intersection(PixelRect a, PixelRect b)
    {
        var x = Math.Max(a.X, b.X); var y = Math.Max(a.Y, b.Y);
        var right = Math.Min((long)a.X + a.Width, (long)b.X + b.Width);
        var bottom = Math.Min((long)a.Y + a.Height, (long)b.Y + b.Height);
        return new PixelRect(x, y, (int)Math.Max(0, right - x), (int)Math.Max(0, bottom - y));
    }

    public static bool Contains(PixelRect r, double x, double y) =>
        x >= r.X && y >= r.Y && x < (long)r.X + r.Width && y < (long)r.Y + r.Height;

    /// <summary>Physical local pixels are unsigned inside the canvas; the desktop origin is signed.
    /// Reject points on other displays or outside even a partially visible projection.</summary>
    public static bool TryLocalToDesktop(DisplayProfile display,PixelRect projection,double localX,double localY,
        out double desktopX,out double desktopY)
    {
        desktopX=desktopY=0;
        if (!display.Online || !Contains(new PixelRect(0,0,projection.Width,projection.Height),localX,localY))
            return false;
        double x=projection.X+localX,y=projection.Y+localY;
        if (!Contains(VisiblePart(display,projection),x,y)) return false;
        desktopX=x; desktopY=y; return true;
    }

    /// <summary>Maps a calibrated physical projection point into the actual native game client.
    /// No aspect-fit transformation is used for a native, non-mirrored window.</summary>
    public static bool TryProjectionToClient(PixelRect projection, double localX, double localY,
        PixelRect client, out double normalizedX, out double normalizedY)
    {
        normalizedX = normalizedY = 0;
        if (projection.Width <= 0 || projection.Height <= 0 || client.Width <= 0 || client.Height <= 0 ||
            !double.IsFinite(localX) || !double.IsFinite(localY) ||
            localX < 0 || localY < 0 || localX >= projection.Width || localY >= projection.Height)
            return false;
        var x = projection.X + localX;
        var y = projection.Y + localY;
        if (!Contains(client, x, y)) return false;
        normalizedX = (x - client.X) / client.Width;
        normalizedY = (y - client.Y) / client.Height;
        return true;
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

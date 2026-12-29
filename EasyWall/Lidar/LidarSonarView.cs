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
    private LidarPoint[] _previous = [], _current = [];
    private IReadOnlyList<LidarSonarLayer> _layers = [];
    private const double BaseRange = 6000;
    private double _zoom = 1, _panX, _panY;
    private bool _showPoints = true;
    private static readonly Brush BackgroundBrush = FrozenBrush(0x0B, 0x17, 0x22);
    private static readonly Brush ScaleBrush = FrozenBrush(0x92, 0xA8, 0xBA);
    private static readonly Brush RawPrevious = FrozenBrush(0x35, 0x6A, 0x9E);
    private static readonly Brush InterpolatedBackground = FrozenBrush(0xFF,0xA6,0x35);
    private static readonly Brush OpenBackground = FrozenBrush(0x4A,0xDC,0xD5);
    private static readonly Brush RawCurrent = FrozenBrush(0x80, 0xC9, 0xFF);
    private static readonly Pen GridPen = FrozenPen(FrozenBrush(0x2A, 0x43, 0x55), 1);
    private static readonly Pen OriginPen = FrozenPen(Brushes.White, 2);

    /// <summary>A UI-szálról átvett változtathatatlan pillanatképek, eltolás mm-ben.</summary>
    internal void Update(LidarPoint[] previous, LidarPoint[] current, IReadOnlyList<LidarSonarLayer> layers,
        double zoom, double panX, double panY, bool showPoints)
    {
        _previous = previous; _current = current; _layers = layers;
        _zoom = Math.Clamp(zoom, .1, 20); _panX = panX; _panY = panY;
        _showPoints = showPoints;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double fullWidth = ActualWidth, height = ActualHeight;
        if (fullWidth <= 0 || height <= 0) return;
        var projections=_layers.Where(l=>l.ShowPoints && l.ProjectionSize.HasValue).ToArray();
        // A vászon pixelpanelek nem használhatják a fizikai milliméteres skálát.
        double width=projections.Length==0 ? fullWidth : fullWidth*.62;
        var bounds = new Rect(0, 0, width, height);
        dc.DrawRectangle(BackgroundBrush, null, new Rect(0,0,fullWidth,height));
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
        // A Window kerete a saját (előző szűrők utáni) koordinátarendszerében látszik,
        // ugyanazzal a nagyítással és eltolással, mint a pontok. A későbbi Converter
        // nem torzítja visszamenőleg a megjelenített határt.
        foreach (var layer in _layers)
            if (layer.WindowBounds is Rect window)
            {
                var outline = FrozenBrush(layer.Color.R, layer.Color.G, layer.Color.B);
                var pen = new Pen(outline, 1.6) { DashStyle = DashStyles.Dash };
                pen.Freeze();
                var rect = new Rect(center.X + window.X * scale, center.Y + window.Y * scale,
                    window.Width * scale, window.Height * scale);
                dc.DrawRectangle(null, pen, rect);
                DrawText(dc, layer.Name + " határa", new Point(rect.Left + 5, rect.Top + 4), outline);
            }

        // A Threshold nyers poláris határa a hardver origója körül rajzolódik.
        // Folytonos a 359°/0° átmenet is, tanuláskor a hiányzó szektorok nyitva maradnak.
        foreach (var layer in _layers)
        {
            if (layer.ThresholdDistances is not { Length:360 } distances) continue;
            var brush=FrozenBrush(layer.Color.R,layer.Color.G,layer.Color.B);
            DrawPolarCurve(dc,distances,0,center,scale,FrozenPen(brush,1.8),layer.PhysicalTransform,
                layer.ThresholdInterpolated, FrozenPen(InterpolatedBackground,1.8));
            // Nyitott irány jelölése a 1500 mm-es rácskörön, kizárólag irányjelzőként,
            // nem mért távolságként. Az ismeretlen szögön nincs fiktív görbe.
            if (layer.ThresholdOpen is { Length:360 } open)
                for(int i=0;i<360;i++)
                {
                    if(!open[i]) continue;
                    var (sin,cos)=Math.SinCos(i*Math.PI/180);
                    var xy=layer.PhysicalTransform?.Invoke(1500*cos,1500*sin) ?? (1500*cos,1500*sin);
                    if(double.IsFinite(xy.Item1)&&double.IsFinite(xy.Item2))
                        dc.DrawEllipse(OpenBackground,null,new Point(center.X+xy.Item1*scale,center.Y+xy.Item2*scale),1.5,1.5);
                }
            if (layer.ThresholdActive)
            {
                var pen=new Pen(brush,1.3) { DashStyle=DashStyles.Dash }; pen.Freeze();
                var estimatePen=new Pen(InterpolatedBackground,1.3) { DashStyle=DashStyles.Dash }; estimatePen.Freeze();
                DrawPolarCurve(dc,distances,layer.ThresholdMargin,center,scale,pen,layer.PhysicalTransform,
                    layer.ThresholdInterpolated,estimatePen);
                if (layer.ThresholdMinimum>0)
                    DrawPolarCurve(dc,Enumerable.Repeat<float?>(layer.ThresholdMinimum,360).ToArray(),
                        0,center,scale,pen,layer.PhysicalTransform);
            }
        }

        foreach(var layer in _layers)
        {
            if(layer.GeometricBackground is not { } geometry) continue;
            Point At(double x,double y)
            {
                var p=layer.PhysicalTransform?.Invoke(x,y)??(x,y);
                return new Point(center.X+p.Item1*scale,center.Y+p.Item2*scale);
            }
            var segmentPen=FrozenPen(InterpolatedBackground,1.3);
            var marginPen=FrozenPen(Brushes.Gold,1.6);
            foreach(var segment in geometry.Segments)
            {
                var (ax,ay)=segment.A.XY;var (bx,by)=segment.B.XY;
                dc.DrawLine(segmentPen,At(ax,ay),At(bx,by));
                if(!layer.ThresholdActive || layer.ThresholdMargin<=0) continue;
                double dx=bx-ax,dy=by-ay,length=Math.Sqrt(dx*dx+dy*dy);
                if(length<=0) continue;
                double nx=-dy/length,ny=dx/length;
                // A látható térrész irányába mutató egységnormális, nem radiális levonás.
                if(nx*ax+ny*ay>0) {nx=-nx;ny=-ny;}
                double m=layer.ThresholdMargin;
                dc.DrawLine(marginPen,At(ax+nx*m,ay+ny*m),At(bx+nx*m,by+ny*m));
            }
            foreach(var p in geometry.Samples)
            {
                var (x,y)=p.XY;dc.DrawEllipse(Brushes.White,null,At(x,y),1.2,1.2);
            }
            for(int i=0;i<geometry.Open.Length;i++)
                if(geometry.Open[i])
                {
                    var (sin,cos)=Math.SinCos(i*.1*Math.PI/180);
                    dc.DrawEllipse(OpenBackground,null,At(1500*cos,1500*sin),1,1);
                }
            if(layer.ThresholdActive && layer.ThresholdMinimum>0)
                DrawPolarCurve(dc,Enumerable.Repeat<float?>(layer.ThresholdMinimum,360).ToArray(),0,center,scale,marginPen,layer.PhysicalTransform);
        }

        // Show the actual calibrated picture footprint around the sensor, in millimetres.
        foreach (var layer in _layers)
        {
            if (layer.PhysicalOutline is not { Length:4 } physical) continue;
            var brush=FrozenBrush(layer.Color.R,layer.Color.G,layer.Color.B);
            var pen=FrozenPen(brush,2);
            var corners=physical.Select(p=>new Point(center.X+p.X*scale,center.Y+p.Y*scale)).ToArray();
            for(int i=0;i<4;i++) dc.DrawLine(pen,corners[i],corners[(i+1)%4]);
            DrawText(dc,"Kalibrált kép",corners[0],brush);
            if (layer.PhysicalTransform?.Invoke(0,0) is { } origin &&
                double.IsFinite(origin.X)&&double.IsFinite(origin.Y) &&
                (Math.Abs(origin.X)>0.01 || Math.Abs(origin.Y)>0.01))
            {
                var sensor=new Point(center.X+origin.X*scale,center.Y+origin.Y*scale);
                dc.DrawEllipse(null,pen,sensor,5,5);
                DrawText(dc,"LiDAR (tájolt)",new Point(sensor.X+8,sensor.Y+4),brush);
            }
        }

        // Az egymásra eső rétegek színei is látszanak: a korábbi pontok
        // nagyobb, a későbbi pontok kisebb koncentrikus korongokat kapnak.
        var visible = _layers.Where(l=>l.ShowPoints && !l.ProjectionSize.HasValue).ToArray();
        for (int pass=0; pass<2; pass++)
        {
            bool current = pass==1;
            if (_showPoints)
                DrawPoints(dc, current ? _current : _previous, center, scale,
                    current ? RawCurrent : RawPrevious,
                    (current ? 2.4 : 1.8) + Math.Min(6, visible.Length * 1.4), false, bounds);
            for (int i=0; i<visible.Length; i++)
            {
                var layer=visible[i];
                var c=layer.Color;
                var brush=current ? FrozenBrush(c.R,c.G,c.B)
                    : FrozenBrush((byte)((c.R+0x0B)/2), (byte)((c.G+0x17)/2), (byte)((c.B+0x22)/2));
                double radius=(current ? 2.4 : 1.8) + Math.Min(6,(visible.Length-1-i)*1.4);
                DrawPoints(dc, current ? layer.Current : layer.Previous, center, scale, brush, radius, true, bounds);
            }
        }
        // Ez mindig a hardver (0,0) pontja, nem a konvertált koordinátarendszer kezdőpontja.
        dc.DrawLine(OriginPen, new Point(center.X - 8, center.Y), new Point(center.X + 8, center.Y));
        dc.DrawLine(OriginPen, new Point(center.X, center.Y - 8), new Point(center.X, center.Y + 8));
        DrawText(dc, "LiDAR (0,0)", new Point(center.X + 10, center.Y + 8));
        int legendY=5;
        foreach(var layer in _layers.Where(l=>l.ThresholdDistances is not null))
        {
            var interpolated=layer.ThresholdInterpolated;
            int estimated=interpolated?.Count(x=>x) ?? 0;
            int measured=layer.ThresholdDistances!.Count(d=>d.HasValue)-estimated;
            int open=layer.ThresholdOpen?.Count(x=>x) ?? 0;
            DrawText(dc,$"{layer.Name} · {measured} mért",new Point(5,legendY),FrozenBrush(layer.Color.R,layer.Color.G,layer.Color.B));
            legendY+=17;
            DrawText(dc,$"{estimated} interpolált (narancs)",new Point(5,legendY),InterpolatedBackground);
            legendY+=17;
            DrawText(dc,$"{open} nyitott (cián irányjel) · {360-measured-estimated-open} ismeretlen",new Point(5,legendY),OpenBackground);
            legendY+=17;
            if(layer.ThresholdActive)
            {
                DrawText(dc,$"Szaggatott = határ − {layer.ThresholdMargin} mm; minimum {layer.ThresholdMinimum:0} mm",new Point(5,legendY));
                legendY+=17;
            }
        }
        foreach(var layer in _layers.Where(l=>l.GeometricBackground is not null))
        {
            var g=layer.GeometricBackground!;
            DrawText(dc,$"Mért: {g.Samples.Length} pont (fehér)",new Point(5,legendY),Brushes.White);legendY+=17;
            DrawText(dc,$"Összekötés: {g.Segments.Length} (narancs)",new Point(5,legendY),InterpolatedBackground);legendY+=17;
            DrawText(dc,$"Belső margin: {layer.ThresholdMargin} mm (sárga)",new Point(5,legendY),Brushes.Gold);legendY+=17;
            DrawText(dc,"Nyitott: cián · ismeretlen: nincs görbe",new Point(5,legendY),OpenBackground);legendY+=17;
        }
        if(_layers.LastOrDefault(l=>l.ShowPoints) is { } last)
            DrawText(dc,$"{last.Name}: {last.Previous.Length} pont / fordulat",new Point(5,Math.Max(legendY,height-20)),FrozenBrush(last.Color.R,last.Color.G,last.Color.B));
        dc.Pop();
        if (projections.Length!=0)
            DrawProjectionLayers(dc,projections,new Rect(width,0,fullWidth-width,height));
    }

    private static void DrawPolarCurve(DrawingContext dc,float?[] values,int subtract,Point center,double scale,Pen pen,Func<double,double,(double X,double Y)>? transform,
        bool[]? interpolated=null,Pen? estimatePen=null)
    {
        Point? At(int i)
        {
            if (values[i] is not float value || value<=0 || !float.IsFinite(value)) return null;
            var (sin,cos)=Math.SinCos(i*Math.PI/180);
            double radius=Math.Max(0,value-subtract);
            var xy=transform?.Invoke(cos*radius,sin*radius) ?? (cos*radius,sin*radius);
            if (!double.IsFinite(xy.Item1)||!double.IsFinite(xy.Item2)) return null;
            return new Point(center.X+xy.Item1*scale,center.Y+xy.Item2*scale);
        }
        for(int i=0;i<360;i++)
        {
            if(At(i) is not Point a) continue;
            int next=(i+1)%360;
            bool estimated=interpolated is { Length:360 } && interpolated[i];
            var ownPen=estimated?estimatePen??pen:pen;
            if(At(next) is Point b)
            {
                bool nextEstimated=interpolated is { Length:360 } && interpolated[next];
                dc.DrawLine(estimated||nextEstimated?estimatePen??pen:pen,a,b);
            }
            // A mért horgony akkor is saját színű, ha interpolált szakasz határolja.
            if(interpolated is not null && subtract==0 || At((i+359)%360) is null && At(next) is null)
                dc.DrawEllipse(ownPen.Brush,null,a,1.5,1.5);
        }
    }

    /// <summary>A tényleges pixelpozíciók aránytartó, 0,0-tól a referenciafelbontásig terjedő előnézete.</summary>
    private void DrawProjectionLayers(DrawingContext dc,LidarSonarLayer[] layers,Rect area)
    {
        dc.PushClip(new RectangleGeometry(area));
        dc.DrawLine(GridPen,area.TopLeft,area.BottomLeft);
        double h=area.Height/layers.Length;
        for(int i=0;i<layers.Length;i++)
        {
            var layer=layers[i]; var size=layer.ProjectionSize!.Value;
            var brush=FrozenBrush(layer.Color.R,layer.Color.G,layer.Color.B);
            double top=area.Top+i*h;
            DrawText(dc,layer.Name+$" · {size.Width:0}×{size.Height:0} px",new Point(area.Left+8,top+6),brush);
            double scale=Math.Min((area.Width-16)/size.Width,(h-40)/size.Height);
            if(scale<=0) continue;
            var frame=new Rect(area.Left+(area.Width-size.Width*scale)/2,top+25+(h-40-size.Height*scale)/2,
                size.Width*scale,size.Height*scale);
            dc.DrawRectangle(null,FrozenPen(brush,1.3),frame);
            DrawText(dc,"(0,0)",new Point(frame.Left,frame.Top-15));
            dc.PushClip(new RectangleGeometry(frame));
            void Draw(IEnumerable<LidarPoint> points,Brush color,double radius)
            {
                foreach(var point in points)
                    if(point.GetScreenXY() is {} p && p.X>=0 && p.Y>=0 && p.X<=size.Width && p.Y<=size.Height)
                        dc.DrawEllipse(color,null,new Point(frame.Left+p.X*scale,frame.Top+p.Y*scale),radius,radius);
            }
            Draw(layer.Previous,FrozenBrush((byte)((layer.Color.R+11)/2),(byte)((layer.Color.G+23)/2),(byte)((layer.Color.B+34)/2)),1.6);
            Draw(layer.Current,brush,2.1);
            // A célpontok friss méréstől függetlenül megmutatják a kalibráció referenciahelyeit.
            if (layer.CalibrationTargets is { } targets)
            {
                var markerPen=FrozenPen(brush,1.3);
                foreach (var target in targets)
                {
                    if (!double.IsFinite(target.X) || !double.IsFinite(target.Y) || target.X<0 || target.Y<0 || target.X>size.Width || target.Y>size.Height) continue;
                    var at=new Point(frame.Left+target.X*scale,frame.Top+target.Y*scale);
                    dc.DrawEllipse(null,markerPen,at,5,5);
                    dc.DrawLine(markerPen,new Point(at.X-7,at.Y),new Point(at.X+7,at.Y));
                    dc.DrawLine(markerPen,new Point(at.X,at.Y-7),new Point(at.X,at.Y+7));
                }
            }
            dc.Pop();
            DrawText(dc,$"({size.Width:0},{size.Height:0})",new Point(frame.Left,frame.Bottom+2));
        }
        dc.Pop();
    }

    private static void DrawPoints(DrawingContext dc, IEnumerable<LidarPoint> points, Point center,
        double scale, Brush brush, double dotRadius, bool converted, Rect bounds)
    {
        foreach (var p in points)
        {
            if (p.DistanceMillimeters <= 0) continue;
            var (x, y) = converted ? p.GetConvertedXY() : p.GetRawXY();
            if (!double.IsFinite(x) || !double.IsFinite(y)) continue;
            var at = new Point(center.X + x * scale, center.Y + y * scale);
            // Csak valóban kilógó pontot hagyunk ki; semmilyen koordinátát nem clampelünk.
            if (at.X < -dotRadius || at.Y < -dotRadius || at.X > bounds.Width + dotRadius || at.Y > bounds.Height + dotRadius) continue;
            dc.DrawEllipse(brush, null, at, dotRadius, dotRadius);
        }
    }

    private void DrawText(DrawingContext dc, string text, Point position, Brush? brush = null)
    {
        dc.DrawText(new FormattedText(text, CultureInfo.CurrentCulture, System.Windows.FlowDirection.LeftToRight,
            new Typeface("Segoe UI"), 11, brush ?? ScaleBrush, VisualTreeHelper.GetDpi(this).PixelsPerDip), position);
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

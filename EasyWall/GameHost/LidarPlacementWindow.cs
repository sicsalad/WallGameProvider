using System.Windows;
using System.Windows.Input;
using EasyWall.Lidar;
using Wpf = System.Windows.Controls;
using Media = System.Windows.Media;
using Shapes = System.Windows.Shapes;
using Point = System.Windows.Point;

namespace EasyWall.GameHost;

/// <summary>Közelítő elhelyezés: a rajz nem mér millimétert, a szenzor origója nem változik.</summary>
internal sealed class LidarPlacementWindow : Window
{
    private readonly Wpf.Canvas _canvas = new() { Height=320, Background=Media.Brushes.MidnightBlue, ClipToBounds=true };
    private readonly Wpf.CheckBox _reverse = new() { Content="Fordított forgásirány (90° a lila nyíl irányában)" };
    private readonly Wpf.CheckBox _quality = new() { Content="Quality filter használata (opcionális)" };
    private readonly Wpf.CheckBox _window = new() { Content="Window filter használata (opcionális)" };
    private readonly double _aspect;
    private double _x=1.22, _y=1.22, _angle=180;
    private bool _dragging, _aiming;
    private Rect Frame
    {
        get
        {
            double w=Math.Min(_canvas.ActualWidth*.45,_canvas.ActualHeight*.45*_aspect);
            double h=w/_aspect;
            return new Rect((_canvas.ActualWidth-w)/2,(_canvas.ActualHeight-h)/2,w,h);
        }
    }
    public LidarOrientationFilter Placement => LidarOrientationFilter.FromPlacement(_x,_y,_angle,_reverse.IsChecked==true);
    public bool UseQuality => _quality.IsChecked==true;
    public bool UseWindow => _window.IsChecked==true;

    public LidarPlacementWindow(int width,int height,LidarOrientationFilter? previous,bool hadQuality,bool hadWindow)
    {
        _aspect=(double)width/height;
        Title="LiDAR elhelyezése"; Width=620; SizeToContent=System.Windows.SizeToContent.Height;
        ResizeMode=ResizeMode.NoResize; WindowStartupLocation=WindowStartupLocation.CenterOwner;
        if(previous is not null)
        {
            _x=previous.PlacementX ?? _x; _y=previous.PlacementY ?? _y;
            // A régi tükrözésekből is a tényleges 0° és 90° irányát jelenítjük meg.
            var origin=previous.Transform(0,0); var zero=previous.Transform(1,0); var ninety=previous.Transform(0,1);
            double zx=zero.X-origin.X, zy=zero.Y-origin.Y, nx=ninety.X-origin.X, ny=ninety.Y-origin.Y;
            _angle=LidarOrientationFilter.CardinalAngle(Math.Atan2(zy,zx)*180/Math.PI);
            _reverse.IsChecked=zx*ny-zy*nx<0;
            if(previous.PlacementX.HasValue) { _quality.IsChecked=hadQuality; _window.IsChecked=hadWindow; }
        }
        var root=new Wpf.StackPanel { Margin=new Thickness(16) };
        root.Children.Add(new Wpf.TextBlock { Text="Húzd a LiDAR-t a vetített képhez képest a tényleges helyére. A sárga nyilat húzva vagy a nyílgombokkal állítsd be a 0° irányát. A pozíció csak közelítő; a kép pontos méretét az öt mért pont adja.", TextWrapping=TextWrapping.Wrap, Margin=new Thickness(0,0,0,12) });
        root.Children.Add(_canvas);
        _canvas.SizeChanged+=(_,_)=>Draw();
        _canvas.MouseLeftButtonDown+=(_,e)=>
        {
            var f=Frame; if(f.Width<=0 || f.Height<=0 || _canvas.ActualWidth<108 || _canvas.ActualHeight<108) return;
            var p=e.GetPosition(_canvas);
            var sensor=new Point(f.X+_x*f.Width,f.Y+_y*f.Height);
            double rad=_angle*Math.PI/180;
            var tip=new Point(sensor.X+42*Math.Cos(rad),sensor.Y+42*Math.Sin(rad));
            _aiming=(p-tip).Length<=18;
            _dragging=true;
            _canvas.CaptureMouse(); Change(p);
        };
        _canvas.MouseMove+=(_,e)=> { if(_dragging && e.LeftButton==MouseButtonState.Pressed) Change(e.GetPosition(_canvas)); };
        _canvas.MouseLeftButtonUp+=(_,_)=> { _dragging=false; _canvas.ReleaseMouseCapture(); };
        _canvas.LostMouseCapture+=(_,_)=>_dragging=false;
        var directions=new Wpf.WrapPanel { Margin=new Thickness(0,8,0,8) };
        directions.Children.Add(new Wpf.TextBlock { Text="0° iránya: ", VerticalAlignment=VerticalAlignment.Center });
        foreach(var (label,angle) in new[]{("→",0),("↓",90),("←",180),("↑",270)})
        {
            var b=new Wpf.Button { Content=label, Width=48, Margin=new Thickness(3) };
            b.Click+=(_,_)=> { _angle=angle; Draw(); }; directions.Children.Add(b);
        }
        root.Children.Add(directions);
        _reverse.Checked+=(_,_)=>Draw(); _reverse.Unchecked+=(_,_)=>Draw();
        root.Children.Add(_reverse); root.Children.Add(_quality); root.Children.Add(_window);
        root.Children.Add(new Wpf.TextBlock { Text="Az új kalibráció egyszerű láncot hoz létre: Orientáció, Threshold, Kalibráció és a bejelölt opcionális szűrők. A korábbi Converter/CutCount és további példányok nem kerülnek az új láncba. Megszakításkor a régi lánc visszaáll.", TextWrapping=TextWrapping.Wrap, Margin=new Thickness(0,10,0,8) });
        var buttons=new Wpf.StackPanel { Orientation=Wpf.Orientation.Horizontal, HorizontalAlignment=System.Windows.HorizontalAlignment.Right };
        var cancel=new Wpf.Button { Content="Mégse", IsCancel=true, Padding=new Thickness(14,6,14,6), Margin=new Thickness(4) };
        var next=new Wpf.Button { Content="Háttértanulás indítása", IsDefault=true, Padding=new Thickness(14,6,14,6), Margin=new Thickness(4) };
        next.Click+=(_,_)=>DialogResult=true; buttons.Children.Add(cancel); buttons.Children.Add(next); root.Children.Add(buttons);
        Content=root;
    }
    private void Change(Point p)
    {
        var f=Frame;
        if(_aiming)
            _angle=LidarOrientationFilter.CardinalAngle(Math.Atan2(p.Y-(f.Y+_y*f.Height),p.X-(f.X+_x*f.Width))*180/Math.PI);
        else
        {
            _x=(Math.Clamp(p.X,54,_canvas.ActualWidth-54)-f.X)/f.Width;
            _y=(Math.Clamp(p.Y,54,_canvas.ActualHeight-54)-f.Y)/f.Height;
        }
        Draw();
    }
    private void Draw()
    {
        _canvas.Children.Clear();
        var f=Frame;
        if(f.Width<=0 || f.Height<=0 || _canvas.ActualWidth<108 || _canvas.ActualHeight<108) return;
        _x=(Math.Clamp(f.X+_x*f.Width,54,_canvas.ActualWidth-54)-f.X)/f.Width;
        _y=(Math.Clamp(f.Y+_y*f.Height,54,_canvas.ActualHeight-54)-f.Y)/f.Height;
        void Add(UIElement el,double x,double y)
        { Wpf.Canvas.SetLeft(el,x); Wpf.Canvas.SetTop(el,y); _canvas.Children.Add(el); }
        var rectangle=new Shapes.Rectangle { Width=f.Width,Height=f.Height,Fill=Media.Brushes.DarkSlateBlue,Stroke=Media.Brushes.LightSkyBlue,StrokeThickness=2 };
        Add(rectangle,f.X,f.Y);
        Add(new Wpf.TextBlock { Text="Vetített kép",Foreground=Media.Brushes.White },f.X+6,f.Y+6);
        var sensor=new Point(f.X+_x*f.Width,f.Y+_y*f.Height);
        void Arrow(double angle,double length,Media.Brush brush,string label)
        {
            var r=angle*Math.PI/180; double dx=Math.Cos(r),dy=Math.Sin(r);
            double tx=sensor.X+length*dx,ty=sensor.Y+length*dy;
            _canvas.Children.Add(new Shapes.Line { X1=sensor.X,Y1=sensor.Y,X2=tx,Y2=ty,Stroke=brush,StrokeThickness=3 });
            _canvas.Children.Add(new Shapes.Polygon { Fill=brush,Points=new Media.PointCollection {
                new Point(tx,ty),new Point(tx-9*dx+5*dy,ty-9*dy-5*dx),new Point(tx-9*dx-5*dy,ty-9*dy+5*dx) } });
            Add(new Wpf.TextBlock { Text=label,Foreground=brush },Math.Clamp(tx+4,0,_canvas.ActualWidth-25),Math.Clamp(ty-16,0,_canvas.ActualHeight-18));
        }
        Arrow(_angle+(_reverse.IsChecked==true?-90:90),30,Media.Brushes.Violet,"90°");
        Arrow(_angle,42,Media.Brushes.Gold,"0°");
        Add(new Shapes.Ellipse { Width=18,Height=18,Fill=Media.Brushes.Cyan,Stroke=Media.Brushes.White,StrokeThickness=2 },sensor.X-9,sensor.Y-9);
        Add(new Wpf.TextBlock { Text="LiDAR",Foreground=Media.Brushes.White },sensor.X-18,sensor.Y+12);
    }
}

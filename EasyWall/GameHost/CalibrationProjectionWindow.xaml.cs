using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using EasyWall.Lidar;

namespace EasyWall.GameHost;

/// <summary>A fizikai kijelzőn megjelenített kalibráció. Nem futtat második játékpéldányt;
/// az éppen mért pont helye a teljes vetítési vászonra számított koordináta.</summary>
public partial class CalibrationProjectionWindow : Window
{
    private CalibrationSnapshot? _snapshot;
    private double _margin;
    internal event Action? ContinueRequested;
    internal event Action<int>? MarginChanged;
    private void Continue_Click(object sender,RoutedEventArgs e)=>ContinueRequested?.Invoke();
    private void DecreaseMargin_Click(object sender,RoutedEventArgs e)=>MarginChanged?.Invoke(-10);
    private void IncreaseMargin_Click(object sender,RoutedEventArgs e)=>MarginChanged?.Invoke(10);
    private readonly PixelRect _placement, _visible;
    private readonly int _projectionWidth,_projectionHeight;
    private readonly bool _useDisplayScaling;

    public CalibrationProjectionWindow(DisplayProfile display,int projectionWidth,int projectionHeight,
        int offsetX=0,int offsetY=0,bool useDisplayScaling=true)
    {
        if (!display.Online) throw new InvalidOperationException("A kijelző nincs csatlakoztatva.");
        _projectionWidth=projectionWidth; _projectionHeight=projectionHeight; _useDisplayScaling=useDisplayScaling;
        _placement=ProjectionGeometry.Placement(display,projectionWidth,projectionHeight,offsetX,offsetY);
        _visible=ProjectionGeometry.VisiblePart(display,_placement);
        InitializeComponent();
        WindowStartupLocation=WindowStartupLocation.Manual;
        SourceInitialized+=(_,_)=>ProjectionWindowPlacement.Apply(new System.Windows.Interop.WindowInteropHelper(this).Handle,display,_placement);
        Loaded+=(_,_)=>ProjectionWindowPlacement.Apply(new System.Windows.Interop.WindowInteropHelper(this).Handle,display,_placement);
    }

    internal void Update(CalibrationSnapshot snapshot,LidarPoint[] previous,LidarPoint[] current,
        IReadOnlyList<LidarSonarLayer> layers,double margin)
    {
        _snapshot=snapshot;_margin=margin;
        Topmost=!snapshot.IsPaused;
        // Az utolsó szűrő utáni pontok látszanak, nem a föléjük rajzolt nyers háttér.
        ProjectionSonar.Update(previous,current,layers,1,0,0,layers.Count==0);
        Draw();
    }

    private void TargetsCanvas_SizeChanged(object sender,SizeChangedEventArgs e)=>Draw();

    private void Draw()
    {
        if (TargetsCanvas is null) return;
        TargetsCanvas.Children.Clear();
        if (_snapshot is not { } snap) return;
        var width=TargetsCanvas.ActualWidth; var height=TargetsCanvas.ActualHeight;
        if (width<=0 || height<=0) return;
        var actualScaleX=width/_projectionWidth; var actualScaleY=height/_projectionHeight;
        var visibleLeft=(_visible.X-_placement.X)*actualScaleX;
        var visibleTop=(_visible.Y-_placement.Y)*actualScaleY;
        var visibleWidth=_visible.Width*actualScaleX;
        var visibleHeight=_visible.Height*actualScaleY;
        if (visibleWidth<=0 || visibleHeight<=0) return;
        // The small sonar uses physical millimetres with identical X/Y scale.
        // Leave 10% at the left and 10% before the horizontal midpoint.
        SonarFrame.Width=visibleWidth*.30;
        SonarFrame.Height=Math.Min(visibleWidth*.30,visibleHeight*.40);
        Canvas.SetLeft(SonarFrame,visibleLeft+visibleWidth*.10);
        Canvas.SetTop(SonarFrame,visibleTop+visibleHeight*.90-SonarFrame.Height);
        bool filterReview=snap.IsFilterReview;
        bool thresholdReview=snap.Stage is CalibrationStage.ThresholdReview or CalibrationStage.RefinedThresholdReview;
        ReviewControls.Visibility=filterReview?Visibility.Visible:Visibility.Collapsed;
        MarginControls.Visibility=MarginLabel.Visibility=thresholdReview?Visibility.Visible:Visibility.Collapsed;
        MarginLabel.Text=$"Belső margin: {_margin:0} mm";
        ContinueButton.IsEnabled=MarginControls.IsEnabled=!snap.IsPaused;
        ReviewControls.Measure(new System.Windows.Size(visibleWidth*.55,double.PositiveInfinity));
        Canvas.SetLeft(ReviewControls,visibleLeft+visibleWidth*.70-ReviewControls.DesiredSize.Width/2);
        Canvas.SetTop(ReviewControls,visibleTop+visibleHeight*.65);

        var targetWidth=_useDisplayScaling ? width : _projectionWidth;
        var targetHeight=_useDisplayScaling ? height : _projectionHeight;
        var offsetX=_useDisplayScaling ? 0d : (width-targetWidth)/2;
        var offsetY=_useDisplayScaling ? 0d : (height-targetHeight)/2;

        void PutLabel(string text,double x,double y,double size,System.Windows.Media.Brush color,bool center=false)
        {
            var label=new TextBlock
            {
                Text=text, Foreground=color, FontSize=size, TextWrapping=TextWrapping.Wrap,
                FontWeight=FontWeights.SemiBold, Background= new SolidColorBrush(System.Windows.Media.Color.FromArgb(205,16,25,35)),
                Padding=new Thickness(5), MaxWidth=Math.Max(1,visibleWidth-8)
            };
            label.Measure(new System.Windows.Size(Math.Max(1,visibleWidth-8),double.PositiveInfinity));
            var w=label.DesiredSize.Width; var h=label.DesiredSize.Height;
            if (center) { x-=w/2; y-=h/2; }
            Canvas.SetLeft(label,Math.Clamp(x,visibleLeft,Math.Max(visibleLeft,visibleLeft+visibleWidth-w)));
            Canvas.SetTop(label,Math.Clamp(y,visibleTop,Math.Max(visibleTop,visibleTop+visibleHeight-h)));
            TargetsCanvas.Children.Add(label);
        }

        if (snap.IsFilterReview || snap.Stage is CalibrationStage.Background or CalibrationStage.BackgroundFailed or CalibrationStage.RefineBackground or CalibrationStage.RefineBackgroundFailed or CalibrationStage.RefineClear or CalibrationStage.InitialClear or CalibrationStage.ReviewClear)
        {
            PutLabel(snap.Stage==CalibrationStage.Background ? $"Háttértanulás – {snap.SecondsRemaining} mp\nNe érj a falhoz!" : snap.Description,
                visibleLeft+visibleWidth/2,visibleTop+visibleHeight*.30,Math.Min(32,Math.Max(16,visibleWidth/30)),Brushes.White,true);
            PutLabel(snap.IsFilterReview?"Enter: tovább  •  R: újra  •  Backspace: vissza  •  Esc: megszakítás":"R: újra  •  Backspace: vissza  •  Esc: megszakítás",visibleLeft+visibleWidth/2,
                visibleTop+visibleHeight-35,16,Brushes.LightGray,true);
            return;
        }

        if (snap.IsBoundary)
        {
            // The whole route is visible; only the currently indicated checkpoint is measured.
            var nodes=snap.Points.Select(p=>new System.Windows.Point(offsetX+p.X*targetWidth,offsetY+p.Y*targetHeight)).ToArray();
            TargetsCanvas.Children.Add(new System.Windows.Shapes.Polyline
            {
                Points=new PointCollection(nodes),Stroke=Brushes.SteelBlue,StrokeThickness=5,StrokeDashArray=new DoubleCollection{3,2}
            });
            for(int i=1;i<nodes.Length;i++)
                if(snap.Points[i].Done)
                    TargetsCanvas.Children.Add(new Line { X1=nodes[i-1].X,Y1=nodes[i-1].Y,X2=nodes[i].X,Y2=nodes[i].Y,
                        Stroke=Brushes.LimeGreen,StrokeThickness=6 });
            var currentBoundary=snap.Points.FirstOrDefault(p=>!p.Done);
            for(int i=0;i<nodes.Length;i++)
            {
                var point=snap.Points[i];
                if(i==nodes.Length-1 && point.Number!=currentBoundary?.Number) continue;
                if(i==0 && currentBoundary?.Number==nodes.Length) continue; // same location as the closing marker
                bool active=point.Number==currentBoundary?.Number;
                var color=point.Done?Brushes.LimeGreen:active?(snap.Stage==CalibrationStage.BoundaryReady?Brushes.Gold:
                    snap.Stage==CalibrationStage.BoundaryCountdown?Brushes.Red:Brushes.DodgerBlue):Brushes.SlateGray;
                double size=active?44:22;
                var dot=new Ellipse{Width=size,Height=size,Fill=color,Stroke=Brushes.White,StrokeThickness=2};
                Canvas.SetLeft(dot,nodes[i].X-size/2);Canvas.SetTop(dot,nodes[i].Y-size/2);
                TargetsCanvas.Children.Add(dot);
                if(active) PutLabel($"{point.Number}/9 · {point.Label}",nodes[i].X,nodes[i].Y+26,18,color,true);
            }
            string instruction=snap.Stage switch
            {
                CalibrationStage.BoundaryFailed or CalibrationStage.BoundaryReview or CalibrationStage.BoundaryCountdown => snap.Description,
                CalibrationStage.BoundaryReady => $"Kerületbejárás · {currentBoundary?.Number}/9\nPont rögzítve! Vedd el a kezed.",
                _ => $"Kerületbejárás · {currentBoundary?.Number}/9\nÉrintsd meg a világító pontot!\nEgyetlen mérés elég; a pontos hely most nem lényeges."
            };
            PutLabel(instruction,visibleLeft+visibleWidth/2,visibleTop+visibleHeight/2,
                Math.Min(30,Math.Max(14,visibleWidth/25)),snap.Stage==CalibrationStage.BoundaryFailed?Brushes.OrangeRed:Brushes.White,true);
            PutLabel("R: újra  •  Backspace: vissza  •  Enter: pont rögzítése  •  Esc: megszakítás",
                visibleLeft+visibleWidth/2,visibleTop+visibleHeight/2+Math.Min(120,visibleHeight/4),14,Brushes.LightGray,true);
            return;
        }

        var current=snap.Points.FirstOrDefault(p=>!p.Done);
        foreach (var point in snap.Points)
        {
            if (!point.Done && point.Number!=current?.Number) continue;
            var px=offsetX+point.X*targetWidth; var py=offsetY+point.Y*targetHeight;
            var color=point.Done ? Brushes.LimeGreen : snap.Stage==CalibrationStage.PointReady ? Brushes.Gold
                : snap.Stage==CalibrationStage.Collecting && snap.SampleCount>0 ? Brushes.DodgerBlue : Brushes.Red;
            double diameter=point.Done ? 26 : 40;
            var dot=new Ellipse { Width=diameter,Height=diameter,Fill=color,Stroke=Brushes.White,StrokeThickness=3 };
            Canvas.SetLeft(dot,px-diameter/2); Canvas.SetTop(dot,py-diameter/2);
            TargetsCanvas.Children.Add(dot);
            if (!point.Done)
            {
                var instructions=snap.Stage==CalibrationStage.Countdown
                    ? $"Készülj fel: {snap.SecondsRemaining} mp\n0/{snap.RequiredSamples} jó minta"
                    : $"{snap.SampleCount}/{snap.RequiredSamples} jó minta";
                var labelX=px+26;
                if (labelX+190>visibleLeft+visibleWidth) labelX=px-215;
                PutLabel($"{point.Number}. {point.Label}\n{instructions}",labelX,py+20,20,color);
            }
            else
                PutLabel($"{point.Number}.",px+16,py+16,16,Brushes.LimeGreen);
        }
        var status=snap.Completed
            ? snap.CanAccept ? $"Kalibráció kész – {snap.MappingMode}, legnagyobb eltérés: {snap.MaxErrorPixels:0.0} px.\nEnter: elfogadás   Backspace: vissza   Esc: elvetés"
                : snap.Description+"\nBackspace: vissza, Esc: elvetés."
            : $"Precíz kalibráció. {current?.Number}/5. célpont. " +
                (snap.Stage==CalibrationStage.Countdown ? "Piros: várakozás." : snap.Ready ? "Sárga: elegendő minta." : "Érintsd meg a célpontot!");
        PutLabel(status,visibleLeft+visibleWidth/2,visibleTop+Math.Min(snap.Completed ? 42 : 30,visibleHeight/5),Math.Min(24,Math.Max(12,visibleWidth/32)),
            snap.Completed && !snap.CanAccept ? Brushes.OrangeRed : Brushes.White,true);
        if (!snap.Completed)
            PutLabel("R: újra  •  Backspace: vissza  •  Enter: rendben  •  Esc: megszakítás",
                visibleLeft+visibleWidth/2,visibleTop+visibleHeight-24,14,Brushes.LightGray,true);
    }
}

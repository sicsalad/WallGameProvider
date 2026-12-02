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
    public CalibrationProjectionWindow(DisplayProfile display)
    {
        if (!display.Online) throw new InvalidOperationException("A kijelző nincs csatlakoztatva.");
        InitializeComponent();
        Left = display.X;
        Top = display.Y;
        Width = display.Width;
        Height = display.Height;
        WindowStartupLocation = WindowStartupLocation.Manual;
    }
    public void Update(CalibrationSnapshot? snapshot, bool learning, int seconds = 0)
    {
        _snapshot = snapshot;
        _learning = learning;
        _seconds = seconds;
        Draw();
    }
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
            ? "Kalibráció kész – jóváhagyás a vezérlőablakban"
            : "Érintsd meg a PIROS pontot, tartsd ott, majd engedd el!";
        if (_snapshot is null) return;
        var width = TargetsCanvas.ActualWidth;
        var height = TargetsCanvas.ActualHeight;
        if (width <= 0 || height <= 0) return;
        var current = _snapshot.Points.FirstOrDefault(p => !p.Done);
        foreach (var point in _snapshot.Points)
        {
            if (!point.Done && point.Number != current?.Number) continue;
            var dot = new Ellipse
            {
                Width = point.Done ? 26 : 40,
                Height = point.Done ? 26 : 40,
                Fill = point.Done ? Brushes.LimeGreen : Brushes.Red,
                Stroke = Brushes.White,
                StrokeThickness = 3
            };
            Canvas.SetLeft(dot, point.X * width - dot.Width / 2);
            Canvas.SetTop(dot, point.Y * height - dot.Height / 2);
            TargetsCanvas.Children.Add(dot);
            var label = new TextBlock { Text = $"{point.Number}. {point.Label}", Foreground = Brushes.White, FontSize = 20 };
            Canvas.SetLeft(label, point.X * width + 24);
            Canvas.SetTop(label, point.Y * height + 18);
            TargetsCanvas.Children.Add(label);
        }
    }
}

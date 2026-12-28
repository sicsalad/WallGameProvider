using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Interop;

namespace EasyWall.GameHost;

/// <summary>Második játékpéldány nélkül jeleníti meg a kapcsolt alkalmazás kliensének képét.
/// A forrásprogram helye változatlan, a képtükrözés ugyanazt a vetítési geometriát használja.</summary>
internal sealed class ExternalProjectionWindow : Window
{
    private readonly System.Windows.Controls.Image _image = new() { IsHitTestVisible = false };
    private DisplayProfile _display;
    private PixelRect _full;
    public ExternalProjectionWindow(DisplayProfile display, PixelRect full, ImageFitMode mode)
    {
        _display = display; _full = full;
        Title = "EasyWall – alkalmazásvetítés";
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false; ShowActivated = false; Background = Brushes.Black;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Content = new System.Windows.Controls.Border { Child = _image, ClipToBounds = true, Background = Brushes.Black };
        SetStretch(mode);
        SourceInitialized += (_, _) => Place();
        Loaded += (_, _) => Place();
    }
    private void Place() => ProjectionWindowPlacement.Apply(new WindowInteropHelper(this).Handle, _display, _full);
    private void SetStretch(ImageFitMode mode) => _image.Stretch = mode switch
    {
        ImageFitMode.Stretch => Stretch.Fill, ImageFitMode.Fill => Stretch.UniformToFill, _ => Stretch.Uniform
    };
    public void Reconfigure(DisplayProfile display, PixelRect full, ImageFitMode mode)
    {
        _display = display; _full = full; SetStretch(mode);
        if (new WindowInteropHelper(this).Handle != IntPtr.Zero) Place();
    }
    public void SetFrame(BitmapSource frame) => _image.Source = frame;
}

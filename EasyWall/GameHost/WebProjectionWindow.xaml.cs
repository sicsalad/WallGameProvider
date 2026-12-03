using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Interop;
using Microsoft.Web.WebView2.Core;

namespace EasyWall.GameHost;

/// <summary>Exactly one browser game runs on the target display; the controller receives its preview.</summary>
public partial class WebProjectionWindow : Window, IGameInputSink
{
    public event Action<string>? MiniGameResultReceived;
    private bool _messageHooked;
    public bool IsBuiltInGame { get; private set; }
    public Task SendAsync(GameInputEvent input)
    {
        if (IsBuiltInGame && ProjectionBrowser.CoreWebView2 is { } core)
            core.PostWebMessageAsJson(JsonSerializer.Serialize(input.ToWebMessage()));
        return Task.CompletedTask;
    }
    private bool _capturing;
    private DisplayProfile _display;
    private PixelRect _placement;
    private int _gameWidth, _gameHeight;
    private ImageFitMode _mode;

    public WebProjectionWindow(DisplayProfile display, int width, int height,
        int offsetX = 0, int offsetY = 0, int gameWidth = 1280, int gameHeight = 800,
        ImageFitMode mode = ImageFitMode.Fit)
    {
        _display = display;
        _gameWidth = gameWidth;
        _gameHeight = gameHeight;
        _mode = mode;
        _placement = ProjectionGeometry.Placement(display, width, height, offsetX, offsetY);
        InitializeComponent();
        WindowStartupLocation = WindowStartupLocation.Manual;
        SourceInitialized += (_, _) => PlaceNativeWindow();
    }

    private void PlaceNativeWindow()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        var r = _placement;
        if (!SetWindowPos(hwnd, IntPtr.Zero, r.X, r.Y, r.Width, r.Height, 0x0004 | 0x0040))
            throw new System.ComponentModel.Win32Exception(System.Runtime.InteropServices.Marshal.GetLastWin32Error());
    }

    public void Reconfigure(DisplayProfile display, int width, int height, int offsetX, int offsetY,
        int gameWidth, int gameHeight, ImageFitMode mode)
    {
        _placement = ProjectionGeometry.Placement(display, width, height, offsetX, offsetY);
        _display = display;
        _gameWidth = gameWidth;
        _gameHeight = gameHeight;
        _mode = mode;
        if (new WindowInteropHelper(this).Handle != IntPtr.Zero) PlaceNativeWindow();
        ApplyLayout();
    }

    private void ProjectionSurface_SizeChanged(object sender, SizeChangedEventArgs e) => ApplyLayout();

    private void ApplyLayout()
    {
        if (ProjectionBrowser is null || ProjectionSurface is null) return;
        var w = ProjectionSurface.ActualWidth;
        var h = ProjectionSurface.ActualHeight;
        if (w <= 0 || h <= 0) return;
        var r = ProjectionGeometry.Content(_gameWidth, _gameHeight,
            Math.Max(1, (int)Math.Round(w * 100)), Math.Max(1, (int)Math.Round(h * 100)), _mode);
        ProjectionBrowser.Width = r.Width / 100;
        ProjectionBrowser.Height = r.Height / 100;
        ProjectionBrowser.Margin = new Thickness(r.X / 100, r.Y / 100, 0, 0);
    }

    private string? _pendingGameConfiguration;
    public void SetGameConfiguration(string json) => _pendingGameConfiguration = json;
    public async Task NavigateAsync(string url)
    {
        await ProjectionBrowser.EnsureCoreWebView2Async();
        ApplyLayout();
        IsBuiltInGame = url.StartsWith("https://easywall-games.local/", StringComparison.OrdinalIgnoreCase);
        if (IsBuiltInGame)
        {
            var gameRoot = System.IO.Path.Combine(AppContext.BaseDirectory, "MiniGames");
            ProjectionBrowser.CoreWebView2.SetVirtualHostNameToFolderMapping(
                "easywall-games.local", gameRoot, CoreWebView2HostResourceAccessKind.Allow);
        }
        if (!_messageHooked)
        {
            ProjectionBrowser.CoreWebView2.WebMessageReceived += (_, e) =>
            {
                try { MiniGameResultReceived?.Invoke(e.WebMessageAsJson); } catch { }
            };
            _messageHooked = true;
        }
        void OnLoaded(object? source, CoreWebView2NavigationCompletedEventArgs args)
        {
            ProjectionBrowser.CoreWebView2.NavigationCompleted -= OnLoaded;
            if (args.IsSuccess && _pendingGameConfiguration is string configuration)
            {
                ProjectionBrowser.CoreWebView2.PostWebMessageAsJson(configuration);
                _pendingGameConfiguration = null;
            }
        }
        ProjectionBrowser.CoreWebView2.NavigationCompleted += OnLoaded;
        ProjectionBrowser.CoreWebView2.Navigate(url);
    }

    public async Task<BitmapSource?> CaptureAsync()
    {
        if (_capturing || ProjectionBrowser.CoreWebView2 is null) return null;
        _capturing = true;
        try
        {
            using var stream = new MemoryStream();
            await ProjectionBrowser.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, stream);
            stream.Position = 0;
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            return image;
        }
        finally { _capturing = false; }
    }

    // Coordinates here are normalized to the *actual browser content*, not the outer window.
    private bool _pointerDown;
    public async Task ClickAsync(double x, double y)
    {
        await PointerAsync(x, y, "down");
        await PointerAsync(x, y, "up");
    }
    public async Task PointerAsync(double x, double y, string action)
    {
        if (ProjectionBrowser.CoreWebView2 is null) return;
        var width = ProjectionBrowser.ActualWidth;
        var height = ProjectionBrowser.ActualHeight;
        if (width <= 0 || height <= 0 || x < 0 || x > 1 || y < 0 || y > 1) return;
        var px = x * width;
        var py = y * height;
        if (action is not ("down" or "move" or "up")) return;
        var core = ProjectionBrowser.CoreWebView2;
        if (action == "down") _pointerDown = true;
        if (action == "up") _pointerDown = false;
        var eventType = action switch { "down" => "mousePressed", "up" => "mouseReleased", _ => "mouseMoved" };
        await core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",
            JsonSerializer.Serialize(new
            {
                type = eventType, x = px, y = py,
                button = action == "move" ? (_pointerDown ? "left" : "none") : "left",
                buttons = _pointerDown ? 1 : 0, clickCount = action == "move" ? 0 : 1
            }));
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
}

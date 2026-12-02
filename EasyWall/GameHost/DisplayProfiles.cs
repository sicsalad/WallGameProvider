using System.IO;
using System.Text.Json;
using System.Windows.Forms;
using System.Runtime.InteropServices;

namespace EasyWall.GameHost;

/// <summary>Detected physical screen geometry is never overwritten by user profile edits.</summary>
public sealed class DisplayProfile
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    // User-editable placement preferences (not physical screen coordinates).
    public int X { get; set; }
    public int Y { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public bool Online { get; set; }
    public bool Primary { get; set; }
    public int PhysicalX { get; set; }
    public int PhysicalY { get; set; }
    public int PhysicalWidth { get; set; }
    public int PhysicalHeight { get; set; }
    public int DpiX { get; set; } = 96;
    public int DpiY { get; set; } = 96;
    public int OrientationDegrees { get; set; }
    public int WorkX { get; set; }
    public int WorkY { get; set; }
    public int WorkWidth { get; set; }
    public int WorkHeight { get; set; }
    public override string ToString() => $"{Name} ({Width}×{Height}) {(Online ? "●" : "○ offline")}";
}

public static class DisplayProfiles
{
    private static readonly string FilePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EasyWall", "displays.json");
    public static List<DisplayProfile> Load()
    {
        try { return File.Exists(FilePath) ? JsonSerializer.Deserialize<List<DisplayProfile>>(File.ReadAllText(FilePath)) ?? [] : []; }
        catch (JsonException) { return []; }
    }
    public static List<DisplayProfile> Discover()
    {
        var saved = Load();
        foreach (var p in saved) p.Online = false;
        foreach (var screen in Screen.AllScreens)
        {
            var p = saved.FirstOrDefault(x => x.Id == screen.DeviceName);
            if (p is null)
            {
                p = new DisplayProfile { Id = screen.DeviceName, Name = screen.DeviceName };
                saved.Add(p);
            }
            // New/legacy profiles without user geometry get initial physical geometry.
            if (p.Width <= 0 || p.Height <= 0)
            {
                p.X = screen.Bounds.X; p.Y = screen.Bounds.Y;
                p.Width = screen.Bounds.Width; p.Height = screen.Bounds.Height;
            }
            p.PhysicalX = screen.Bounds.X; p.PhysicalY = screen.Bounds.Y;
            p.PhysicalWidth = screen.Bounds.Width; p.PhysicalHeight = screen.Bounds.Height;
            p.WorkX = screen.WorkingArea.X; p.WorkY = screen.WorkingArea.Y;
            p.WorkWidth = screen.WorkingArea.Width; p.WorkHeight = screen.WorkingArea.Height;
            p.Primary = screen.Primary; p.Online = true;
            if (TryGetDpi(screen, out var dx, out var dy)) { p.DpiX = dx; p.DpiY = dy; }
            p.OrientationDegrees = GetOrientation(screen.DeviceName);
        }
        return saved;
    }
    public static void Save(IEnumerable<DisplayProfile> profiles)
    {
        var array = profiles.ToArray();
        if (array.Any(p => string.IsNullOrWhiteSpace(p.Id) || p.Width <= 0 || p.Height <= 0))
            throw new ArgumentException("Érvénytelen kijelzőprofil.");
        if (array.Select(p => p.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() != array.Length)
            throw new ArgumentException("A kijelzőprofil-azonosítók nem egyediek.");
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(array, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(tmp, FilePath, true);
    }
    private static bool TryGetDpi(Screen screen, out int x, out int y)
    {
        x = y = 96;
        try
        {
            var point = new NativePoint
            {
                X = screen.Bounds.X + screen.Bounds.Width / 2,
                Y = screen.Bounds.Y + screen.Bounds.Height / 2
            };
            var monitor = MonitorFromPoint(point, 2);
            if (monitor != IntPtr.Zero && GetDpiForMonitor(monitor, 0, out var dx, out var dy) == 0)
            {
                x = (int)dx;
                y = (int)dy;
                return true;
            }
        }
        catch (DllNotFoundException) { }
        catch (EntryPointNotFoundException) { }
        return false;
    }
    private static int GetOrientation(string deviceName)
    {
        var mode = new DevMode();
        mode.dmSize = (ushort)Marshal.SizeOf<DevMode>();
        if (!EnumDisplaySettings(deviceName, -1, ref mode)) return 0;
        return (int)mode.dmDisplayOrientation * 90;
    }
    [StructLayout(LayoutKind.Sequential)] private struct NativePoint { public int X, Y; }
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(NativePoint point, uint flags);
    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(IntPtr monitor, int dpiType, out uint dpiX, out uint dpiY);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DevMode
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public ushort dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
        public uint dmFields;
        public int dmPositionX, dmPositionY;
        public uint dmDisplayOrientation, dmDisplayFixedOutput;
        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public ushort dmLogPixels;
        public uint dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency, dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool EnumDisplaySettings(string device, int mode, ref DevMode devMode);
}

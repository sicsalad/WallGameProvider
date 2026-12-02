using EasyWall.GameHost;

static void Assert(bool value, string label)
{
    if (!value) throw new Exception("FAILED: " + label);
    Console.WriteLine("OK " + label);
}
static bool Near(double a, double b) => Math.Abs(a - b) < 0.00001;

var screen = new DisplayProfile
{
    Id = "test", Online = true, PhysicalX = -1920, PhysicalY = 100,
    PhysicalWidth = 1920, PhysicalHeight = 1080
};
var rect = ProjectionGeometry.Placement(screen, 1280, 720);
Assert(rect == new PixelRect(-1600, 280, 1280, 720), "centered negative virtual coordinates");
rect = ProjectionGeometry.Placement(screen, 1280, 720, 100, -50);
Assert(rect == new PixelRect(-1500, 230, 1280, 720), "offset placement");
try { ProjectionGeometry.Placement(screen, 2000, 1080); throw new Exception("Oversized rectangle accepted"); }
catch (ArgumentOutOfRangeException) { Console.WriteLine("OK oversized rectangle rejected"); }
try { ProjectionGeometry.Placement(screen, 1280, 720, 500, 0); throw new Exception("Off-screen rectangle accepted"); }
catch (ArgumentOutOfRangeException) { Console.WriteLine("OK off-screen rectangle rejected"); }

var fit = ProjectionGeometry.Content(1920, 1080, 1000, 1000, ImageFitMode.Fit);
Assert(Near(fit.X, 0) && Near(fit.Y, 218.75) && Near(fit.Width, 1000), "Fit letterbox");
Assert(!ProjectionGeometry.TryTargetToSource(.5, .1, 1920, 1080, 1000, 1000,
    ImageFitMode.Fit, out _, out _), "Fit rejects letterbox click");
Assert(ProjectionGeometry.TryTargetToSource(.5, .5, 1920, 1080, 1000, 1000,
    ImageFitMode.Fit, out var fx, out var fy) && Near(fx, .5) && Near(fy, .5), "Fit center");
var fill = ProjectionGeometry.Content(1920, 1080, 1000, 1000, ImageFitMode.Fill);
Assert(fill.X < 0 && Near(fill.Y, 0), "Fill crop");
Assert(ProjectionGeometry.TryTargetToSource(0, .5, 1920, 1080, 1000, 1000,
    ImageFitMode.Fill, out var cropX, out _) && cropX > 0, "Fill left edge maps inside cropped source");
Assert(ProjectionGeometry.TryTargetToSource(.2, .8, 1920, 1080, 1000, 1000,
    ImageFitMode.Stretch, out var sx, out var sy) && Near(sx, .2) && Near(sy, .8), "Stretch mapping");
Console.WriteLine("All projection geometry tests passed.");
var edid = new byte[128];
new byte[] { 0, 255, 255, 255, 255, 255, 255, 0 }.CopyTo(edid, 0);
edid[8] = 0x10; edid[9] = 0xAC; // DEL
edid[10] = 0x34; edid[11] = 0x12;
edid[12] = 0x78; edid[13] = 0x56; edid[14] = 0x34; edid[15] = 0x12;
var monitor = MonitorEdidReader.Parse(edid, @"DISPLAY\DEL1234\INSTANCE");
Assert(monitor is not null && monitor.Manufacturer == "DEL" && monitor.ProductCode == 0x1234
    && monitor.Serial == "12345678", "EDID manufacturer, product and serial");
Assert(MonitorEdidReader.Parse(new byte[128], "invalid") is null, "reject malformed EDID");

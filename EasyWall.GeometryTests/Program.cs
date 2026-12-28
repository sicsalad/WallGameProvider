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
rect = ProjectionGeometry.Placement(screen, 2000, 1200);
Assert(rect == new PixelRect(-1960, 40, 2000, 1200), "oversized projection keeps full coordinates");
Assert(ProjectionGeometry.VisiblePart(screen, rect) == new PixelRect(-1920, 100, 1920, 1080), "all four overhanging edges clipped");
rect = ProjectionGeometry.Placement(screen, 1280, 720, 500, 300);
var visible = ProjectionGeometry.VisiblePart(screen, rect);
Assert(visible == new PixelRect(-1100, 580, 1100, 600), "right and bottom clipped on negative-origin screen");
Assert(ProjectionGeometry.Contains(visible, -1, 1179) && !ProjectionGeometry.Contains(visible, 0, 1179), "visible hits exclude adjacent monitor");
rect = ProjectionGeometry.Placement(screen, 1280, 720, -500, -300);
Assert(ProjectionGeometry.VisiblePart(screen, rect) == new PixelRect(-1920, 100, 1100, 600), "left and top clipped");
rect = ProjectionGeometry.Placement(screen, 1280, 720, 5000, 0);
Assert(ProjectionGeometry.VisiblePart(screen, rect).Width == 0, "fully outside is invisible");
try { ProjectionGeometry.Placement(screen, 0, 720); throw new Exception("Zero width accepted"); }
catch (ArgumentOutOfRangeException) { Console.WriteLine("OK invalid size rejected"); }
Assert(new GameHostSettings().ProjectionUseFullDisplay, "new profile defaults to full display");
var training = new CalibrationSession();
training.Begin(2000, 1200, new PixelRect(40, 60, 1920, 1080));
var targets = training.Snapshot().Points;
Assert(targets.Count == 5 && targets.All(p => p.X * 2000 > 40 && p.X * 2000 < 1960
    && p.Y * 1200 > 60 && p.Y * 1200 < 1140), "five training targets are inside visible portion");
Assert(Near(targets[0].X * 2000, 40 + .07 * 1920) && Near(targets[0].Y * 1200, 60 + .07 * 1080),
    "clipped training target remains in full canvas coordinates");
training.Begin(1280, 720);
Assert(Near(training.Snapshot().Points[0].X, .07) && Near(training.Snapshot().Points[0].Y, .07),
    "full-screen calibration retains original training positions");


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

var tracker = new BuiltInGameInputTracker();
var start = DateTimeOffset.UtcNow;
var first = tracker.Observe(.5, .5, 1280, 800, start);
Assert(first.Count == 1 && first[0].Action == GameInputAction.Hit, "one immediate hit");
Assert(tracker.Observe(.501, .5, 1280, 800, start.AddMilliseconds(20)).Count == 0,
    "close consecutive LiDAR samples do not trigger duplicate hits");
var stroke = tracker.Observe(.53, .5, 1280, 800, start.AddMilliseconds(40));
Assert(stroke.Count == 2 && stroke[0].Action == GameInputAction.PointerDown
    && stroke[1].Action == GameInputAction.PointerMove
    && stroke[0].PointerId == first[0].PointerId
    && stroke[1].PointerId == first[0].PointerId, "continued movement uses one pointer");
var release = tracker.PollExpired(start.AddMilliseconds(400));
Assert(release.Count == 1 && release[0].Action == GameInputAction.PointerUp
    && release[0].PointerId == first[0].PointerId, "release after signal ends");
Assert(tracker.PollExpired(start.AddMilliseconds(500)).Count == 0, "release only once");
Assert(tracker.Observe(.8, .8, 1280, 800, start.AddMilliseconds(550))[0].PointerId !=
    first[0].PointerId, "new hit gets new pointer id");
Console.WriteLine("All direct input tests passed.");

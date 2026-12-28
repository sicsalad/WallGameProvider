using System.IO;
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
var native = new PixelRect(-1920, 100, 1920, 1080);
Assert(ProjectionGeometry.TryProjectionToClient(native, 960, 540, native, out var nativeX, out var nativeY)
    && Near(nativeX, .5) && Near(nativeY, .5), "native WallGames center on negative-origin screen");
Assert(ProjectionGeometry.TryProjectionToClient(native, 0, 0, native, out nativeX, out nativeY)
    && Near(nativeX, 0) && Near(nativeY, 0), "native WallGames top left");
Assert(ProjectionGeometry.TryProjectionToClient(native, 1919, 1079, native, out nativeX, out nativeY)
    && Near(nativeX, 1919.0/1920) && Near(nativeY, 1079.0/1080), "native WallGames last valid pixel");
Assert(!ProjectionGeometry.TryProjectionToClient(native, 1920, 1080, native, out _, out _), "native WallGames rejects outside pixel");
Assert(!ProjectionGeometry.TryProjectionToClient(native, 960, 540, new PixelRect(0,0,1920,1080), out _, out _),
    "native WallGames rejects adjacent monitor");
var native4k = new PixelRect(1920,-2160,3840,2160);
Assert(ProjectionGeometry.TryProjectionToClient(native4k, 2880, 540, native4k, out nativeX, out nativeY)
    && Near(nativeX,.75) && Near(nativeY,.25), "native 4K no aspect or DPI scaling");
var offsetProjection = new PixelRect(-1800,200,1600,900);
Assert(ProjectionGeometry.TryProjectionToClient(offsetProjection, 100, 200, native, out nativeX, out nativeY)
    && Near(nativeX,220.0/1920) && Near(nativeY,300.0/1080), "physical calibration offset mapped relative to actual window");
var farDisplay=new DisplayProfile { Id="projector",Online=true,PhysicalX=-7680,PhysicalY=4320,PhysicalWidth=3840,PhysicalHeight=2160 };
var farProjection=ProjectionGeometry.Placement(farDisplay,3840,2160);
Assert(ProjectionGeometry.TryLocalToDesktop(farDisplay,farProjection,1920,1080,out var desktopX,out var desktopY)
    && Near(desktopX,-5760)&&Near(desktopY,5400),"signed desktop origin added only at final conversion");
Assert(!ProjectionGeometry.TryLocalToDesktop(farDisplay,farProjection,-1,100,out _,out _)
    && !ProjectionGeometry.TryLocalToDesktop(farDisplay,farProjection,3840,0,out _,out _)
    && !ProjectionGeometry.TryLocalToDesktop(farDisplay,farProjection,double.NaN,0,out _,out _),"outside or invalid local hits never enter other monitors");
farDisplay.PhysicalX=5760; farDisplay.PhysicalY=-4320;
farProjection=ProjectionGeometry.Placement(farDisplay,3840,2160);
Assert(ProjectionGeometry.TryLocalToDesktop(farDisplay,farProjection,1920,1080,out desktopX,out desktopY)
    && Near(desktopX,7680)&&Near(desktopY,-3240),"monitor moved to opposite side without changing local coordinate");
var savedProjector=new DisplayProfile{Id="stable-projector",DeviceName="DISPLAY1",HardwareId="hardware-P",EdidIdentity="edid-P"};
var savedMonitor=new DisplayProfile{Id="stable-monitor",DeviceName="DISPLAY2",HardwareId="hardware-M",EdidIdentity="edid-M"};
DisplayProfile[] savedDisplays=[savedProjector,savedMonitor];
Assert(ReferenceEquals(DisplayProfiles.MatchSaved(savedDisplays,"DISPLAY2","hardware-P","edid-P",true,true),savedProjector)
    && savedProjector.Id=="stable-projector","Windows renumbering preserves physical projector profile");
Assert(DisplayProfiles.MatchSaved(savedDisplays,"DISPLAY1","hardware-other","edid-other",true,true) is null,
    "a different physical monitor does not silently inherit calibration");
// The new optional guided perimeter must complete before fine calibration.
var boundaryWizard=new CalibrationSession();
var boundaryTime=DateTimeOffset.UnixEpoch;
boundaryWizard.Begin(2000,1000,requiredSamples:3,now:boundaryTime,traceBoundary:true);
boundaryTime=boundaryTime.AddSeconds(10);
boundaryWizard.FinishBackground(true,now:boundaryTime);
Assert(boundaryWizard.Stage==CalibrationStage.BoundaryCountdown && boundaryWizard.Snapshot(boundaryTime).Points.Count==9,"guided perimeter begins after background");
for(int i=0;i<9;i++)
{
    var snap=boundaryWizard.Snapshot(boundaryTime);
    var marker=snap.Points[i];
    // Sensor located to the right of the wall, mirrored in Y.
    double px=marker.X*2000-2500,py=1200-marker.Y*1000;
    float angle=(float)((Math.Atan2(py,px)*180/Math.PI+360)%360);
    float distance=(float)Math.Sqrt(px*px+py*py);
    boundaryTime=boundaryTime.AddSeconds(4);
    boundaryWizard.Advance(boundaryTime);
    if(i>0)
    {
        var previous=snap.Recorded[^1];
        boundaryWizard.Observe(previous.Angle,previous.Distance,boundaryTime);
        Assert(boundaryWizard.Snapshot(boundaryTime).SampleCount==0,"previous checkpoint does not auto-trigger next one");
    }
    // Two distant foreground outliers and a 35 mm variation on the hand
    // must not repeatedly restart collection at the actual checkpoint.
    boundaryWizard.Observe(angle,distance,boundaryTime);
    boundaryWizard.Observe(10,7000,boundaryTime.AddMilliseconds(100));
    double jitterX=px+35,jitterY=py;
    float jitterAngle=(float)((Math.Atan2(jitterY,jitterX)*180/Math.PI+360)%360);
    float jitterDistance=(float)Math.Sqrt(jitterX*jitterX+jitterY*jitterY);
    boundaryWizard.Observe(jitterAngle,jitterDistance,boundaryTime.AddMilliseconds(250));
    boundaryWizard.Observe(180,7000,boundaryTime.AddMilliseconds(350));
    boundaryWizard.Observe(angle,distance,boundaryTime.AddMilliseconds(500));
    Assert(boundaryWizard.Stage==CalibrationStage.BoundaryReady,"held checkpoint accepted despite foreground outliers");
    var progress=boundaryWizard.Snapshot(boundaryTime.AddMilliseconds(500));
    Assert(progress.SampleCount==3 && progress.TotalSamples>=5,"boundary diagnostics count threshold input separately from the touch");
    boundaryTime=boundaryTime.AddMilliseconds(900);
    boundaryWizard.Advance(boundaryTime);
}
Assert(boundaryWizard.Stage==CalibrationStage.BoundaryReview && boundaryWizard.Boundary?.Corners.Length==4,"closed perimeter validated");
var recordedBoundary=boundaryWizard.Snapshot(boundaryTime).Recorded.ToArray();
var badClosure=recordedBoundary.ToArray(); badClosure[8]=badClosure[2];
Assert(CalibrationBoundary.TryCreate(badClosure,new CalibrationBoundaryRect(0,0,2000,1000)) is null,"unclosed perimeter rejected");
var badMid=recordedBoundary.ToArray(); badMid[1]=badMid[4];
Assert(CalibrationBoundary.TryCreate(badMid,new CalibrationBoundaryRect(0,0,2000,1000)) is null,"wrong edge rejected");
boundaryWizard.CompleteBoundary(true,now:boundaryTime);
Assert(boundaryWizard.Stage==CalibrationStage.Countdown && boundaryWizard.Snapshot(boundaryTime).Points.Count==5
    && boundaryWizard.Snapshot(boundaryTime).Recorded.Count==0,"fine calibration begins only after applying bounds");
boundaryWizard.Back(boundaryTime);
Assert(boundaryWizard.Stage==CalibrationStage.Background && boundaryWizard.Boundary is null,"back clears perimeter and returns to fresh background");
// A disappearing touch must not be accumulated indefinitely; a new hold is required.
var interruptedBoundary=new CalibrationSession();
var interruptedTime=DateTimeOffset.UnixEpoch;
interruptedBoundary.Begin(1000,800,requiredSamples:3,now:interruptedTime,traceBoundary:true);
interruptedBoundary.FinishBackground(true,now:interruptedTime.AddSeconds(10));
interruptedTime=interruptedTime.AddSeconds(13);
interruptedBoundary.Advance(interruptedTime);
Assert(interruptedBoundary.Snapshot(interruptedTime).Description.Contains("nincs Threshold utáni pont"),"no input diagnostic");
interruptedBoundary.Observe(90,1000,interruptedTime);
interruptedBoundary.Observe(90,1000,interruptedTime.AddMilliseconds(100));
interruptedBoundary.Advance(interruptedTime.AddSeconds(2));
Assert(interruptedBoundary.Snapshot(interruptedTime.AddSeconds(2)).SampleCount==0 && !interruptedBoundary.ConfirmPoint(interruptedTime.AddSeconds(2)),"stale checkpoint samples expire");
interruptedBoundary.Observe(90,1000,interruptedTime.AddSeconds(2));
Assert(interruptedBoundary.Stage==CalibrationStage.BoundaryCollecting && interruptedBoundary.Snapshot(interruptedTime.AddSeconds(2)).SampleCount==1,"new hold starts fresh after a gap");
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


var cluster = new CalibrationSampleCluster(100, 100);
cluster.Add(5000, 5000); // isolated bad measurement
cluster.Add(-10, 5); cluster.Add(1, 7); cluster.Add(12, 9);
Assert(cluster.BestCount == 3 && cluster.Average is { } avg && Near(avg.X, 1) && Near(avg.Y, 7),
    "densest sample rectangle crosses grid boundary and ignores isolated outlier");
cluster.Add(38, 0); cluster.Add(75, 0);
Assert(cluster.BestCount >= 4, "every sample is a candidate center, not just the first or last");

var t0 = DateTimeOffset.UnixEpoch;
var wizard = new CalibrationSession();
wizard.Begin(1000, 1000, requiredSamples: 3, sampleWidthMm: 100, sampleHeightMm: 100, now:t0);
Assert(wizard.Stage == CalibrationStage.Background && wizard.Snapshot(t0).SecondsRemaining == 10, "background starts at 10 sec");
wizard.Observe(30, 1000, t0);
Assert(wizard.Snapshot(t0).SampleCount == 0 && !wizard.BackgroundElapsed(t0.AddSeconds(9)), "no training samples during background");
wizard.FinishBackground(true, now:t0.AddSeconds(10));
Assert(wizard.Stage == CalibrationStage.Countdown && wizard.Snapshot(t0.AddSeconds(10)).SecondsRemaining == 10, "automatic red countdown after background");
wizard.Observe(30,1000,t0.AddSeconds(11));
Assert(wizard.Snapshot(t0.AddSeconds(11)).SampleCount==0 && !wizard.ConfirmPoint(t0.AddSeconds(11)), "countdown ignores all samples and confirm");
wizard.Advance(t0.AddSeconds(20));
wizard.Observe(30,1000,t0.AddSeconds(20));
Assert(wizard.Snapshot(t0.AddSeconds(20)).CanConfirm, "manual confirm is possible with one sample");
wizard.Retry(t0.AddSeconds(21));
Assert(wizard.Stage==CalibrationStage.Countdown && wizard.Snapshot(t0.AddSeconds(21)).SampleCount==0 &&
    wizard.Snapshot(t0.AddSeconds(21)).SecondsRemaining==10, "retry clears sample and restarts countdown");
wizard.Advance(t0.AddSeconds(31));
wizard.Observe(30,1000,t0.AddSeconds(31)); wizard.Observe(30,1001,t0.AddSeconds(31)); wizard.Observe(30,999,t0.AddSeconds(31));
Assert(wizard.Stage==CalibrationStage.PointReady && wizard.Snapshot(t0.AddSeconds(31)).SampleCount==3,"yellow threshold reached");
wizard.Advance(t0.AddSeconds(32));
Assert(wizard.Stage==CalibrationStage.Countdown && wizard.Snapshot(t0.AddSeconds(32)).Recorded.Count==1, "automatically stores point and starts next");
wizard.Back(t0.AddSeconds(33));
Assert(wizard.Stage==CalibrationStage.Countdown && wizard.Snapshot(t0.AddSeconds(33)).Recorded.Count==0,"back remeasures previous point");
wizard.Back(t0.AddSeconds(34));
Assert(wizard.Stage==CalibrationStage.Background, "back from first point returns to background");
wizard.Back(t0.AddSeconds(35)); Assert(!wizard.Active,"back from background cancels");
wizard.Begin(1000, 1000, now:t0);
wizard.FinishBackground(false, "insufficient samples",t0.AddSeconds(10));
Assert(wizard.Stage==CalibrationStage.BackgroundFailed,"insufficient background remains retryable");
wizard.Retry(t0.AddSeconds(11));
Assert(wizard.Stage==CalibrationStage.Background && wizard.Snapshot(t0.AddSeconds(11)).SecondsRemaining==10,"failed background retry");

static (float Angle,float Distance) Polar(double x,double y) =>
    ((float)((Math.Atan2(y,x)*180/Math.PI+360)%360),(float)Math.Sqrt(x*x+y*y));
var time=t0.AddSeconds(21);
wizard.FinishBackground(true,now:time);
(double X,double Y)[] coordinates=[(100,100),(1000,100),(1000,1000),(100,1000),(550,550)];
foreach (var coord in coordinates)
{
    time=time.AddSeconds(10);
    wizard.Advance(time);
    var polar=Polar(coord.X,coord.Y);
    wizard.Observe(polar.Angle,polar.Distance,time);
    Assert(wizard.ConfirmPoint(time),"one sample accepts point");
}
Assert(wizard.Snapshot(time).Completed && wizard.Snapshot(time).CanAccept,"five points reach accepted review");
Assert(wizard.Snapshot(time).ErrorsPixels is { Count:5 } && wizard.Snapshot(time).MaxErrorPixels is <1, "all five residuals calculated");
wizard.Back(time);
Assert(wizard.Stage==CalibrationStage.Countdown && wizard.Snapshot(time).Recorded.Count==4,"review back remeasures last point");
time=time.AddSeconds(10); wizard.Advance(time);
var displaced=Polar(800,550); wizard.Observe(displaced.Angle,displaced.Distance,time); wizard.ConfirmPoint(time);
Assert(wizard.Snapshot(time).CanAccept && wizard.Snapshot(time).MaxErrorPixels is >50,"large residual is shown but can be accepted");
var savedPoints=wizard.Snapshot(time).Recorded.ToArray();
var pausedWizard=new CalibrationSession();
pausedWizard.Begin(1000,1000,now:t0);
Assert(pausedWizard.Pause() && !pausedWizard.BackgroundElapsed(t0.AddMinutes(1)), "paused background does not elapse");
pausedWizard.Resume(useExistingBackground:true,now:t0.AddMinutes(1));
Assert(pausedWizard.Stage==CalibrationStage.Countdown,"manual background can be reused");
pausedWizard.Advance(t0.AddMinutes(2)); pausedWizard.Observe(30,1000,t0.AddMinutes(2));
pausedWizard.ConfirmPoint(t0.AddMinutes(2));
pausedWizard.Advance(t0.AddMinutes(3)); pausedWizard.Observe(45,1000,t0.AddMinutes(3));
Assert(pausedWizard.Pause(),"point collection can pause");
pausedWizard.Observe(45,1001,t0.AddMinutes(4)); pausedWizard.Advance(t0.AddMinutes(4));
Assert(!pausedWizard.ConfirmPoint() && !pausedWizard.Snapshot().CanConfirm && pausedWizard.Snapshot().SampleCount==1,"paused point ignores new measurements and confirm");
pausedWizard.Resume(now:t0.AddMinutes(4));
Assert(pausedWizard.Snapshot(t0.AddMinutes(4)).Recorded.Count==1 && pausedWizard.Snapshot(t0.AddMinutes(4)).SampleCount==0
    && pausedWizard.Snapshot(t0.AddMinutes(4)).SecondsRemaining==10,"resume preserves completed points and starts clean countdown");

var testFolder=Path.Combine(Path.GetTempPath(),"EasyWall-calibration-"+Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(testFolder);
try
{
    var file=Path.Combine(testFolder,"test.json");
    var profile=new CalibrationProfile("lidar","screen",t0,savedPoints,ProjectionWidth:1000,ProjectionHeight:1000,LidarConfigJson:"original");
    File.WriteAllText(file,System.Text.Json.JsonSerializer.Serialize(profile));
    var restored=CalibrationSession.ReadSaved(file,"lidar","screen");
    CalibrationSession.UpdateSaved(file,restored with {LidarConfigJson="updated",MinimumDistanceMm=15,DeviationThresholdMm=44});
    var updated=CalibrationSession.ReadSaved(file,"lidar","screen");
    Assert(updated.Points.SequenceEqual(savedPoints) && updated.ProjectionWidth==1000 && updated.LidarConfigJson=="updated"
        && updated.MinimumDistanceMm==15 && updated.DeviationThresholdMm==44 && Directory.GetFiles(testFolder).Length==1,"filter-only update keeps five points and geometry in same file");
    bool mismatch=false;
    try { CalibrationSession.ReadSaved(file,"other","screen"); } catch (InvalidDataException) { mismatch=true; }
    Assert(mismatch,"different physical device cannot load calibration");
}
finally { Directory.Delete(testFolder,true); }

var identical = Enumerable.Range(1,5).Select(i=>new CalibrationMeasurement(i,i*10,i*20,30,1000,1)).ToArray();
Assert(ProjectionCalibration.TryCreate(identical) is null,"degenerate uncomputable calibration rejected");
var fallbackPoints=new List<CalibrationMeasurement>();
// First two identical sensor positions make the homography singular; other distinct non-collinear points still allow affine.
for(int i=0;i<5;i++)
{
    var coord=coordinates[i==1?0:i]; var polar=Polar(coord.X,coord.Y);
    fallbackPoints.Add(new(i+1,coordinates[i].X,coordinates[i].Y,polar.Angle,polar.Distance,1));
}
Assert(ProjectionCalibration.TryCreate(fallbackPoints) is { Mode:"Affin" },"singular projective calibration can fall back to affine");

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
var interrupted = new BuiltInGameInputTracker();
interrupted.Observe(.5,.5,1280,800,start);
interrupted.Observe(.53,.5,1280,800,start.AddMilliseconds(10));
var cancelledDrag=interrupted.Release(start.AddMilliseconds(11));
Assert(cancelledDrag.Count==1 && cancelledDrag[0].Action==GameInputAction.PointerUp && interrupted.Release(start.AddMilliseconds(12)).Count==0, "calibration releases prior drag without creating a hit");
Console.WriteLine("All direct input tests passed.");

ThemeSmokeTests.Run();

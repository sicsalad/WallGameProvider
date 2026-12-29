using System.Windows;
using Size = System.Windows.Size;
using Color = System.Windows.Media.Color;

namespace EasyWall.Lidar;

/// <summary>Az adott látható láncszem rajzolási pillanatképe (a szűrő utáni koordináták).
/// A Window kerete külön kapcsolható, ezért üres ponttömbbel is létezhet.</summary>
internal sealed record LidarSonarLayer(string Name, Color Color, bool ShowPoints,
    LidarPoint[] Previous, LidarPoint[] Current, Rect? WindowBounds, float?[]? ThresholdDistances=null, int ThresholdMargin=0,
    float ThresholdMinimum=0, bool ThresholdActive=false, Size? ProjectionSize=null, System.Windows.Point[]? CalibrationTargets=null,
    Func<double,double,(double X,double Y)>? PhysicalTransform=null, System.Windows.Point[]? PhysicalOutline=null, bool[]? ThresholdInterpolated=null, bool[]? ThresholdOpen=null, GeometricBackgroundView? GeometricBackground=null);

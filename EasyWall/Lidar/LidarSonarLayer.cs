using System.Windows;
using Color = System.Windows.Media.Color;

namespace EasyWall.Lidar;

/// <summary>Az adott látható láncszem rajzolási pillanatképe (a szűrő utáni koordináták).
/// A Window kerete külön kapcsolható, ezért üres ponttömbbel is létezhet.</summary>
internal sealed record LidarSonarLayer(string Name, Color Color, bool ShowPoints,
    LidarPoint[] Previous, LidarPoint[] Current, Rect? WindowBounds);

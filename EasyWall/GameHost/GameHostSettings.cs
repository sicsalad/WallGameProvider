using System.IO;
using System.Text.Json;

namespace EasyWall.GameHost;
public enum GameSourceKind { Web, MiniGame, Application, WallGames }
public enum ImageFitMode { Fit, Fill, Stretch }
public enum ExternalMouseMode { Background = 0, WindowsMouse = 1, NamedPipe = 2 }
public sealed class GameHostSettings
{
    public bool LidarGameClicksEnabled { get; set; } = true;
    public bool? LidarForceScan { get; set; }
    public int CalibrationRequiredSamples { get; set; } = 20;
    public int CalibrationSampleWidthMm { get; set; } = 100;
    public int CalibrationSampleHeightMm { get; set; } = 100;
    public string LastLidarSerial { get; set; } = "";
    public string LastLidarName { get; set; } = "";
    public string LastLidarPort { get; set; } = "";
    public Dictionary<string, string> LastCalibrations { get; set; } = new();
    public GameSourceKind SourceKind { get; set; }
    public string LastMiniGameId { get; set; } = "";
    public int CustomProjectionWidth { get; set; } = 1280;
    public int CustomProjectionHeight { get; set; } = 800;
    public int CustomProjectionOffsetX { get; set; }
    public int CustomProjectionOffsetY { get; set; }
    public string ActiveTeam { get; set; } = "Alapértelmezett";
    public string Url { get; set; } = "https://example.com";
    public List<string> UrlHistory { get; set; } = [];
    public string TargetDisplayId { get; set; } = "";
    public int GameWidth { get; set; } = 1280;
    public int GameHeight { get; set; } = 800;
    public int ProjectionWidth { get; set; } = 1280;
    public int ProjectionHeight { get; set; } = 800;
    public bool ProjectionUseFullDisplay { get; set; } = true;
    public int ProjectionOffsetX { get; set; }
    public int ProjectionOffsetY { get; set; }
    public ExternalMouseMode MouseMode { get; set; } = ExternalMouseMode.Background;
    public ImageFitMode PreviewMode { get; set; } = ImageFitMode.Fit;
    public ImageFitMode ProjectionMode { get; set; } = ImageFitMode.Fit;
    private static readonly string PathName = Path.Combine(EasyWallPaths.DataRoot, "game-host.json");
    public static GameHostSettings Load()
    {
        try
        {
            var settings = File.Exists(PathName) ? JsonSerializer.Deserialize<GameHostSettings>(File.ReadAllText(PathName)) ?? new() : new();
            if (EasyWallPaths.IsInstalled)
                foreach (var key in settings.LastCalibrations.Keys.ToArray())
                {
                    var path = Path.Combine(EasyWallPaths.DataRoot, "GameHost", "Calibrations", Path.GetFileName(settings.LastCalibrations[key]));
                    if (File.Exists(path)) settings.LastCalibrations[key] = path;
                }
            return settings;
        }
        catch (JsonException) { return new(); }
    }
    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(PathName)!);
        var tmp = PathName + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(tmp, PathName, true);
    }
}

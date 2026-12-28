using System;
using System.IO;

namespace EasyWall;

/// <summary>Installed copies keep writable user data beside the application; development retains the legacy location.</summary>
public static class EasyWallPaths
{
    public const string InstallMarker = "EasyWall.install";
    public static bool IsInstalled => File.Exists(Path.Combine(AppContext.BaseDirectory, InstallMarker));
    public static string DataRoot => IsInstalled
        ? Path.Combine(AppContext.BaseDirectory, "Data")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EasyWall");
    public static string TeamsRoot => Path.Combine(DataRoot, "MiniGames", "Teams");

    public static string WallGamesExecutable
    {
        get
        {
            var installed = Path.Combine(AppContext.BaseDirectory, "WallGames", "WallGames.exe");
            if (IsInstalled || File.Exists(installed)) return installed;
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            {
                var candidate = Path.Combine(dir.FullName, "WallGames", "Release", "WallGames.exe");
                if (File.Exists(candidate)) return candidate;
            }
            return installed;
        }
    }
}

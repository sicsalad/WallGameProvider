using System.IO;
using System.Text.Json;
using System.Windows.Forms;

namespace EasyWall.GameHost;

public sealed class DisplayProfile
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public int X { get; set; }
    public int Y { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public bool Online { get; set; }
    public bool Primary { get; set; }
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
            if (p is null) saved.Add(p = new DisplayProfile { Id = screen.DeviceName, Name = screen.DeviceName });
            p.X = screen.Bounds.X; p.Y = screen.Bounds.Y;
            p.Width = screen.Bounds.Width; p.Height = screen.Bounds.Height;
            p.Primary = screen.Primary; p.Online = true;
        }
        return saved;
    }
    public static void Save(IEnumerable<DisplayProfile> profiles)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(profiles.ToArray(), new JsonSerializerOptions { WriteIndented = true }));
        File.Move(tmp, FilePath, true);
    }
}

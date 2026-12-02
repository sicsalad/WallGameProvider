using System.IO;
namespace EasyWall.GameHost;
public sealed record MiniGameEntry(string Name,string Id,string EntryPath)
{
    public override string ToString()=>Name;
}
public static class MiniGameCatalog
{
    public static List<MiniGameEntry> Discover()
    {
        var root=Path.Combine(AppContext.BaseDirectory,"MiniGames");
        if(!Directory.Exists(root))return [];
        return Directory.EnumerateDirectories(root).Select(d=>new MiniGameEntry(
            Path.GetFileName(d)=="BalloonPop"?"🎈 Lufipukkasztó":Path.GetFileName(d),
            Path.GetFileName(d),Path.Combine(d,"index.html")))
            .Where(x=>File.Exists(x.EntryPath)).OrderBy(x=>x.Name).ToList();
    }
}

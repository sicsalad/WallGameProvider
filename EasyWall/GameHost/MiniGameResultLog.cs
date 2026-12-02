using System.IO;
using System.Text;
using System.Text.Json;

namespace EasyWall.GameHost;

/// <summary>Team-scoped portable Markdown journal. Media paths are relative to Results.md.</summary>
public static class MiniGameResultLog
{
    public static string RootDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"EasyWall","MiniGames","Teams");
    public static string TeamName { get; private set; } = "Alapértelmezett";
    public static string TeamDirectory => Path.Combine(RootDirectory,SafeFolder(TeamName));
    public static string FilePath => Path.Combine(TeamDirectory,"Results.md");
    public static void SetTeam(string? team)
    {
        TeamName=string.IsNullOrWhiteSpace(team)?"Alapértelmezett":team.Trim();
        Directory.CreateDirectory(TeamDirectory);
    }
    private static string SafeFolder(string name)
    {
        var safe=new string(name.Select(c=>char.IsLetterOrDigit(c)||c is '-' or '_'?' '+c:' ').ToArray())
            .Trim().Replace(' ','_');
        return string.IsNullOrEmpty(safe)?"Alapertelmezett":safe[..Math.Min(safe.Length,60)];
    }
    public static string NewMediaPath(string kind,string extension)
    {
        if(kind is not ("Screenshots" or "Videos"))throw new ArgumentException("Ismeretlen média típus.");
        var dir=Path.Combine(TeamDirectory,kind);
        Directory.CreateDirectory(dir);
        return Path.Combine(dir,$"{DateTime.Now:yyyy-MM-dd_HH-mm-ss_fff}_{Guid.NewGuid():N}{extension}");
    }
    public static void AppendMedia(string path,string game,bool isVideo)
    {
        var relative=Path.GetRelativePath(TeamDirectory,path).Replace('\\','/');
        if(relative.StartsWith("../",StringComparison.Ordinal)||Path.IsPathRooted(relative))
            throw new InvalidDataException("A médiafájl nem a csapatmappában van.");
        var label=isVideo?"Videófelvétel":"Képernyőkép";
        var link=Uri.EscapeUriString(relative).Replace("(","%28").Replace(")","%29");
        var entry=$"\n### {DateTime.Now:yyyy-MM-dd HH:mm:ss} · {Escape(game)} · {label}\n"+
            (isVideo?$"[▶ Videó megnyitása]({link})\n":$"![Képernyőkép]({link})\n")+
            $"Fájl: `{relative}`\n";
        AppendText(entry);
    }
    public static void Append(string json)
    {
        if(json.Length>16384)throw new InvalidDataException("Túl hosszú eredményüzenet.");
        using var doc=JsonDocument.Parse(json);
        var root=doc.RootElement;
        if(!root.TryGetProperty("type",out var type)||type.GetString()!="game-result")return;
        var game=root.GetProperty("game").GetString()??"Ismeretlen";
        var players=root.GetProperty("players").EnumerateArray().Select(p=>(
            name:p.GetProperty("name").GetString()??"Játékos",
            points:p.GetProperty("score").GetInt32(),
            place:p.GetProperty("place").GetInt32())).OrderBy(p=>p.place).ToList();
        if(players.Count==0||players.Count>32)throw new InvalidDataException("Érvénytelen eredmény.");
        var sb=new StringBuilder();
        sb.AppendLine($"\n## {DateTime.Now:yyyy-MM-dd HH:mm:ss} · {Escape(game)}");
        sb.AppendLine($"**Csapat:** {Escape(TeamName)}  ");
        sb.AppendLine("| Helyezés | Játékos | Pont |").AppendLine("|---:|---|---:|");
        foreach(var p in players)sb.AppendLine($"| {p.place}. | {Escape(p.name)} | {p.points} |");
        AppendText(sb.AppendLine().ToString());
    }
    private static void AppendText(string content)
    {
        Directory.CreateDirectory(TeamDirectory);
        if(!File.Exists(FilePath))File.WriteAllText(FilePath,$"# EasyWall – {Escape(TeamName)} – Eseménynapló\n",new UTF8Encoding(false));
        File.AppendAllText(FilePath,content,new UTF8Encoding(false));
    }
    private static string Escape(string value)=>value.Replace("|","\\|").Replace("\r"," ").Replace("\n"," ").Trim();
}

using System.IO;
using System.Text;
using System.Text.Json;
namespace EasyWall.GameHost;
public static class MiniGameResultLog
{
    public static string FilePath=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"EasyWall","MiniGames","Results.md");
    public static void Append(string json)
    {
        using var doc=JsonDocument.Parse(json);
        var root=doc.RootElement;
        if(!root.TryGetProperty("type",out var type)||type.GetString()!="game-result")return;
        var game=root.GetProperty("game").GetString()??"Ismeretlen";
        var team=root.TryGetProperty("team",out var teamEl)?teamEl.GetString()??"—":"—";
        var players=root.GetProperty("players").EnumerateArray().Select(p=>(
            name:p.GetProperty("name").GetString()??"Játékos",
            points:p.GetProperty("score").GetInt32(),
            place:p.GetProperty("place").GetInt32())).OrderBy(p=>p.place).ToList();
        if(players.Count==0||players.Count>32||json.Length>16384)throw new InvalidDataException("Érvénytelen eredmény.");
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var sb=new StringBuilder();
        if(!File.Exists(FilePath))sb.AppendLine("# EasyWall – Minijáték eredménynapló\n");
        sb.AppendLine($"\n## {DateTime.Now:yyyy-MM-dd HH:mm:ss} · {Escape(game)}");
        sb.AppendLine($"**Csapat:** {Escape(team)}  ");
        sb.AppendLine("| Helyezés | Játékos | Pont |").AppendLine("|---:|---|---:|");
        foreach(var p in players)sb.AppendLine($"| {p.place}. | {Escape(p.name)} | {p.points} |");
        sb.AppendLine();
        File.AppendAllText(FilePath,sb.ToString(),new UTF8Encoding(false));
    }
    private static string Escape(string value)=>value.Replace("|","\\|").Replace("\r"," ").Replace("\n"," ").Trim();
}

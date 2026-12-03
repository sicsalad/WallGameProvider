using System.IO;
using System.Text.Json;

namespace EasyWall.GameHost;

public sealed class TeamMember
{
    public string Name { get; set; } = "";
    public int Color { get; set; }
}
public sealed class TeamRoster
{
    public List<TeamMember> Members { get; set; } = [];
}
public sealed class TeamGameConfiguration
{
    public int BalloonSize { get; set; } = 120;
    public int BalloonShape { get; set; } = 90;
    public int BurstSize { get; set; } = 65;
    public List<string> SelectedPlayers { get; set; } = [];
}
public static class TeamGameProfiles
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };
    public static string RosterPath => Path.Combine(MiniGameResultLog.TeamDirectory, "Team.json");
    public static string GamePath(string gameId)
    {
        if (string.IsNullOrEmpty(gameId) || gameId.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-' && c != '_'))
            throw new ArgumentException("Érvénytelen játékazonosító.", nameof(gameId));
        return Path.Combine(MiniGameResultLog.TeamDirectory, "Settings", gameId + ".json");
    }
    public static TeamRoster LoadRoster() => Read<TeamRoster>(RosterPath);
    public static TeamGameConfiguration LoadGame(string gameId) => Read<TeamGameConfiguration>(GamePath(gameId));
    public static void SaveRoster(TeamRoster roster)
    {
        if (roster.Members.Count > 100 || roster.Members.Any(m => string.IsNullOrWhiteSpace(m.Name) || m.Name.Length > 60)
            || roster.Members.Select(m => m.Name.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != roster.Members.Count)
            throw new InvalidDataException("A játékosok neve legyen egyedi, 1–60 karakteres (maximum 100 fő).");
        Write(RosterPath, roster);
    }
    public static void SaveGame(string gameId, TeamGameConfiguration settings)
    {
        settings.BalloonSize = Math.Clamp(settings.BalloonSize, 50, 500);
        settings.BalloonShape = Math.Clamp(settings.BalloonShape, 65, 115);
        settings.BurstSize = Math.Clamp(settings.BurstSize, 25, 140);
        settings.SelectedPlayers = settings.SelectedPlayers.Distinct(StringComparer.OrdinalIgnoreCase).Take(100).ToList();
        Write(GamePath(gameId), settings);
    }
    public static string BuildConfigJson(string gameId)
    {
        var roster = LoadRoster();
        var game = LoadGame(gameId);
        return JsonSerializer.Serialize(new
        {
            type = "team-config", team = MiniGameResultLog.TeamName, gameId,
            players = roster.Members.Select(m => new { name = m.Name, color = m.Color }),
            selectedPlayers = game.SelectedPlayers,
            settings = new { balloonSize = game.BalloonSize, balloonShape = game.BalloonShape, burstSize = game.BurstSize }
        });
    }
    private static T Read<T>(string path) where T : new()
    {
        try { return File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllText(path), Options) ?? new T() : new T(); }
        catch (JsonException) { return new T(); }
    }
    private static void Write<T>(string path, T value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(value, Options));
        File.Move(temp, path, true);
    }
}

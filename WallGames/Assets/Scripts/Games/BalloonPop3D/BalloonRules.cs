using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace WallGames.Games.BalloonPop3D
{
    [Serializable] public sealed class BalloonPlayer
    {
        public string name;
        public int color;
        public bool active = true;
        [NonSerialized] public int points, hits;
    }
    [Serializable] public sealed class BalloonPreferences
    {
        public bool cooperative, clickTest = true;
        public int duration = 60, size = 120, shape = 90, burst = 65;
        public string teamName = "";
        public List<BalloonPlayer> players = new List<BalloonPlayer>();
    }
    public struct BalloonSpawn
    {
        public int index, color, mascot;
        public bool bomb, small, fast;
        public float radius, speed, x, phase, depth;
        public int Points => bomb ? 0 : (small ? 3 : 1) + (fast ? 2 : 0);
    }
    public sealed class BalloonSequence
    {
        private uint _seed = 0x5EED1234, _visualSeed = 0x12345;
        private int _index;
        private static float Next(ref uint seed) { seed = unchecked(seed * 1664525u + 1013904223u); return seed / 4294967296f; }
        public BalloonSpawn Next(IReadOnlyList<BalloonPlayer> players, BalloonPreferences settings)
        {
            int index = _index++;
            var b = new BalloonSpawn { index = index };
            b.color = settings.cooperative || players.Count == 1 ? (int)(Next(ref _seed) * 12) : players[index % players.Count].color;
            b.bomb = index >= 7 && Next(ref _seed) < .075f;
            b.small = Next(ref _seed) < .35f; b.fast = Next(ref _seed) < .38f;
            b.radius = (b.bomb ? 42 : b.small ? 25 + Next(ref _seed) * 11 : 43 + Next(ref _seed) * 17) * settings.size / 100f;
            b.speed = (b.fast ? 110 : 65) + Next(ref _seed) * 25;
            b.x = 85 + Next(ref _seed) * 1110; b.phase = Next(ref _seed) * Mathf.PI * 2;
            b.depth = 2 + Next(ref _visualSeed) * 4;
            b.mascot = !b.bomb && Next(ref _visualSeed) < .42f ? ((int)(Next(ref _visualSeed) * 3) + (int)(b.phase * 2)) % 7 : -1;
            return b;
        }
        public static float Rate(int duration, int count, bool cooperative) => !cooperative && count > 1 ? Mathf.Ceil(duration * 2.4f / count) * count / duration : 2.4f;
        public static string Validate(List<BalloonPlayer> players, bool cooperative)
        {
            if (players.Count == 0) return "Select at least one participant.";
            if (players.Count > 100) return "A round supports up to 100 players.";
            var colors = new HashSet<int>();
            foreach (var p in players)
            {
                if (string.IsNullOrWhiteSpace(p.name)) return "Every participant needs a name.";
                if (p.color < 0 || p.color >= 100) return "Choose a color from the 100-color palette.";
                if (!cooperative && !colors.Add(p.color)) return "Competitive players must have unique colors. Edit central colors in Team Editor.";
            }
            return "";
        }
        public static List<BalloonPlayer> Rank(List<BalloonPlayer> players) { var sorted = new List<BalloonPlayer>(players); sorted.Sort((a,b) => { int c = a.points.CompareTo(b.points); return c == 0 ? string.CompareOrdinal(a.name,b.name) : c; }); return sorted; }
        public static int Placement(List<BalloonPlayer> sorted, int index) { while (index > 0 && sorted[index-1].points == sorted[index].points) index--; return index + 1; }
    }
    public static class BalloonPalette
    {
        private static readonly string[] Names = { "Red", "Blue", "Green", "Yellow", "Purple", "Orange", "Cyan", "Pink", "Burgundy", "Light Blue", "Lime", "Gold" };
        private static readonly string[] Hex = { "#EF4444", "#3B82F6", "#22C55E", "#FACC15", "#A855F7", "#F97316", "#06B6D4", "#EC4899", "#800020", "#7DD3FC", "#A3E635", "#D4AF37" };
        public static string Name(int index) => index < 12 ? Names[Mathf.Clamp(index,0,11)] : "Color " + (index+1);
        public static Color Color(int index) { if (index < 12) { ColorUtility.TryParseHtmlString(Hex[Mathf.Clamp(index,0,11)], out var color); return color; } return UnityEngine.Color.HSVToRGB(((index-12) * .61803398875f) % 1, .55f + ((index-12)%3)*.18f, .75f + ((index-12)%4)*.08f); }
    }
    public sealed class BalloonTeamAdapter
    {
        [Serializable] private sealed class TeamFile { public string name; public string[] players, activePlayers; public int[] colors; }
        public bool Central { get; private set; }
        public string Error { get; private set; }
        private string _key;
        public BalloonPreferences Load()
        {
            string selected = PlayerPrefs.GetString("WallGames.ActiveTeam", ""); Central = !string.IsNullOrWhiteSpace(selected);
            _key = "WallGames.BalloonPop3D." + (Central ? selected : "Standalone");
            var prefs = PlayerPrefs.HasKey(_key) ? JsonUtility.FromJson<BalloonPreferences>(PlayerPrefs.GetString(_key)) : new BalloonPreferences();
            if (prefs == null) prefs = new BalloonPreferences();
            if (prefs.players == null) prefs.players = new List<BalloonPlayer>();
            if (Central)
            {
                prefs.teamName = selected;
                var previous = prefs.players; prefs.players = new List<BalloonPlayer>();
                try
                {
                    string safeName = selected; foreach (char c in Path.GetInvalidFileNameChars()) safeName = safeName.Replace(c,'_');
                    string folder = PlayerPrefs.GetString("WallGames.TeamsFolder", Path.Combine(Application.persistentDataPath,"Teams"));
                    var team = JsonUtility.FromJson<TeamFile>(File.ReadAllText(Path.Combine(folder,safeName+".json")));
                    if (team == null || team.players == null) throw new InvalidDataException("Team has no roster.");
                    for (int i=0;i<team.players.Length;i++)
                    {
                        int index = i;
                        var saved = previous.Find(p => p.name == team.players[index]);
                        prefs.players.Add(new BalloonPlayer { name=team.players[i], color=team.colors != null && i<team.colors.Length ? team.colors[i] : i%100, active=saved != null ? saved.active : team.activePlayers == null || Array.IndexOf(team.activePlayers,team.players[i])>=0 });
                    }
                    if (prefs.players.Count>100) Error="This team exceeds 100 members. Select no more than 100 participants.";
                }
                catch(Exception ex) { Error="Cannot load central team: " + ex.Message; }
            }
            else if (prefs.players.Count==0) { prefs.players.Add(new BalloonPlayer{name="Player 1",color=0}); prefs.players.Add(new BalloonPlayer{name="Player 2",color=1}); }
            if (Array.IndexOf(new[]{60,120,300,600},prefs.duration)<0) prefs.duration=60;
            prefs.size=Mathf.Clamp(prefs.size,50,500); prefs.shape=Mathf.Clamp(prefs.shape,65,115); prefs.burst=Mathf.Clamp(prefs.burst,25,140);
            return prefs;
        }
        public void Save(BalloonPreferences prefs) { PlayerPrefs.SetString(_key,JsonUtility.ToJson(prefs)); PlayerPrefs.Save(); }
    }
}

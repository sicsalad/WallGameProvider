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
        [Serializable] private sealed class TeamMember { public string Name; public int Color; }
        [Serializable] private sealed class TeamFile { public TeamMember[] Members; }
        [Serializable] private sealed class GameSettings
        {
            public int BalloonSize=120, BalloonShape=90, BurstSize=65;
            public string[] SelectedPlayers;
            public bool Cooperative, ClickTest=true;
            public int Duration=60;
        }
        private const string ActiveTeamKey="WallGames.ActiveTeam";
        private const string TeamsFolderKey="WallGames.TeamsFolder";
        private string _selected;
        public bool Central => !string.IsNullOrEmpty(_selected);
        public string Error { get; private set; }
        public string TeamsFolder
        {
            get
            {
                string configured=PlayerPrefs.GetString(TeamsFolderKey,"");
                return !string.IsNullOrWhiteSpace(configured) ? configured :
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"EasyWall","MiniGames","Teams");
            }
        }
        public string[] AvailableTeams()
        {
            try
            {
                if(!Directory.Exists(TeamsFolder)) return Array.Empty<string>();
                var names=new List<string>();
                foreach(var directory in Directory.GetDirectories(TeamsFolder))
                    if(File.Exists(Path.Combine(directory,"Team.json"))) names.Add(Path.GetFileName(directory));
                names.Sort(StringComparer.OrdinalIgnoreCase);
                return names.ToArray();
            }
            catch(Exception ex) { Error="Cannot list teams: "+ex.Message; return Array.Empty<string>(); }
        }
        public BalloonPreferences Load()
        {
            var selected=PlayerPrefs.GetString(ActiveTeamKey,"");
            if(!string.IsNullOrWhiteSpace(selected) && TryLoadTeam(selected,out var settings)) return settings;
            _selected=null;
            var prefs=new BalloonPreferences();
            prefs.players.Add(new BalloonPlayer{name="Player 1",color=0});
            prefs.players.Add(new BalloonPlayer{name="Player 2",color=1});
            return prefs;
        }
        public bool TryLoadTeam(string name,out BalloonPreferences prefs)
        {
            prefs=null;
            Error=null;
            if(string.IsNullOrWhiteSpace(name)) { Error="Select a team."; return false; }
            name=name.Trim();
            // Only exact subdirectory names are accepted; never allow path traversal.
            if(name=="." || name==".." || name.IndexOfAny(Path.GetInvalidFileNameChars())>=0 ||
               name.Contains("/") || name.Contains("\\"))
            { Error="Invalid team name."; return false; }
            string directory=Path.Combine(TeamsFolder,name);
            try
            {
                if(!Directory.Exists(directory)) { Error="Team not found: "+name; return false; }
                var roster=JsonUtility.FromJson<TeamFile>(File.ReadAllText(Path.Combine(directory,"Team.json")));
                if(roster?.Members==null || roster.Members.Length==0) throw new InvalidDataException("Team.json contains no members.");
                if(roster.Members.Length>100) throw new InvalidDataException("A team can contain at most 100 players.");
                var result=new BalloonPreferences {teamName=name};
                string settingsPath=Path.Combine(directory,"Settings","BalloonPop.json");
                GameSettings game=null;
                if(File.Exists(settingsPath)) game=JsonUtility.FromJson<GameSettings>(File.ReadAllText(settingsPath));
                if(game!=null)
                {
                    result.size=game.BalloonSize;result.shape=game.BalloonShape;result.burst=game.BurstSize;
                    result.cooperative=game.Cooperative;result.clickTest=game.ClickTest;result.duration=game.Duration;
                }
                var selected=new HashSet<string>(game?.SelectedPlayers ?? Array.Empty<string>(),StringComparer.Ordinal);
                foreach(var member in roster.Members)
                {
                    if(member==null || string.IsNullOrWhiteSpace(member.Name)) continue;
                    result.players.Add(new BalloonPlayer {name=member.Name,color=member.Color,
                        active=game?.SelectedPlayers==null || selected.Contains(member.Name)});
                }
                if(result.players.Count==0) throw new InvalidDataException("Team.json contains no valid members.");
                result.size=Mathf.Clamp(result.size,50,500);
                result.shape=Mathf.Clamp(result.shape,65,115);
                result.burst=Mathf.Clamp(result.burst,25,140);
                if(Array.IndexOf(new[]{60,120,300,600},result.duration)<0) result.duration=60;
                _selected=name;
                PlayerPrefs.SetString(ActiveTeamKey,name);
                PlayerPrefs.Save();
                prefs=result;
                return true;
            }
            catch(Exception ex) { Error="Cannot load team '"+name+"': "+ex.Message; return false; }
        }
        public void Save(BalloonPreferences prefs)
        {
            if(!Central || prefs==null) return;
            try
            {
                var game=new GameSettings {
                    BalloonSize=prefs.size,BalloonShape=prefs.shape,BurstSize=prefs.burst,
                    Cooperative=prefs.cooperative,ClickTest=prefs.clickTest,Duration=prefs.duration,
                    SelectedPlayers=prefs.players.FindAll(p=>p.active).ConvertAll(p=>p.name).ToArray()
                };
                string directory=Path.Combine(TeamsFolder,_selected,"Settings");
                Directory.CreateDirectory(directory);
                File.WriteAllText(Path.Combine(directory,"BalloonPop.json"),JsonUtility.ToJson(game,true));
                Error=null;
            }
            catch(Exception ex) { Error="Cannot save team settings: "+ex.Message; Debug.LogError(Error); }
        }
    }
}

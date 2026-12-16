using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace WallGames.Launcher
{
    // Independent of the experimental snail scene. The launcher owns its own canvas.
    public sealed class WallGamesLauncher : MonoBehaviour
    {
        private const string FolderKey = "WallGames.TeamsFolder";
        private const string TeamKey = "WallGames.ActiveTeam";
        private readonly Color navy = new Color(.055f,.075f,.19f);
        private readonly Color panel = new Color(.11f,.17f,.34f,.96f);
        private readonly Color cyan = new Color(.15f,.84f,1f);
        private readonly Color pink = new Color(1f,.27f,.77f);
        private RectTransform root;
        private Font font;
        private string page = "home";
        private string folder;
        private string team;
        private string[] players = Array.Empty<string>();
        private readonly HashSet<string> active = new HashSet<string>();
        private InputField folderInput;
        private InputField teamInput;
        private InputField playerInput;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartLauncher()
        {
            if (FindFirstObjectByType<WallGamesLauncher>() != null) return;
            new GameObject("[WallGamesLauncher]").AddComponent<WallGamesLauncher>();
        }

        private void Awake()
        {
            folder = PlayerPrefs.GetString(FolderKey, Path.Combine(Application.persistentDataPath, "Teams"));
            team = PlayerPrefs.GetString(TeamKey, "");
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (FindFirstObjectByType<EventSystem>() == null)
                new GameObject("WallGames EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
            var canvasGo = new GameObject("WallGames Launcher Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 500;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1600, 900);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = .5f;
            root = canvasGo.GetComponent<RectTransform>();
            LoadTeam();
            Show("home");
        }

        private RectTransform Rect(Transform parent, string name, float x, float y, float w, float h, Color color, bool graphic = true)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(.5f,.5f);
            rt.sizeDelta = new Vector2(w,h);
            rt.anchoredPosition = new Vector2(x,y);
            if (graphic) { var image = go.AddComponent<Image>(); image.color = color; }
            return rt;
        }

        private void Label(Transform parent, string value, float x, float y, float w, float h, int size, Color color, TextAnchor align = TextAnchor.MiddleCenter)
        {
            var rt = Rect(parent, "Text: " + value, x,y,w,h,Color.clear,false);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = font; t.text = value; t.fontSize = size; t.color = color; t.alignment = align;
            t.resizeTextForBestFit = true; t.resizeTextMinSize = Math.Max(12,size-7); t.resizeTextMaxSize = size;
            t.raycastTarget = false;
        }

        private void Button(Transform parent, string label, float x, float y, float w, float h, Color color, Action action, int size = 27)
        {
            var rt = Rect(parent, label, x,y,w,h,color);
            var b = rt.gameObject.AddComponent<Button>();
            var colors = b.colors; colors.highlightedColor = Color.Lerp(color, Color.white,.2f); colors.pressedColor = Color.Lerp(color, Color.black,.25f); b.colors = colors;
            b.onClick.AddListener(() => action());
            Label(rt,label,0,0,w-16,h-8,size,Color.white);
        }

        private void Frame(string title, string subtitle = "")
        {
            Rect(root,"Background",0,0,1600,900,navy);
            Rect(root,"Glow left",-740,130,100,650,new Color(.02f,.47f,.73f,.38f));
            Rect(root,"Glow right",740,50,100,650,new Color(.6f,.06f,.49f,.4f));
            Label(root,"WallGames",0,348,1100,118,92,new Color(1f,.73f,.2f));
            Label(root,title,0,244,1260,70,44,Color.white);
            if (!string.IsNullOrEmpty(subtitle)) Label(root,subtitle,0,195,1200,48,23,new Color(.73f,.86f,1f));
        }

        private void Show(string next)
        {
            page = next;
            for (int i = root.childCount-1; i >= 0; i--) Destroy(root.GetChild(i).gameObject);
            switch (next)
            {
                case "home": Home(); break;
                case "settings": Settings(); break;
                case "teams": Teams(); break;
                case "players": Players(); break;
                case "games": Games(); break;
                case "balloon": Balloon(); break;
            }
        }

        private void Back() => Show("home");
        private void BackButton(string target = "home") => Button(root,"Vissza", -645,-365,220,70,panel,()=>Show(target),28);

        private void Home()
        {
            Frame("JÁTÉKOK ÉS CSAPATOK","Válassz játékot vagy állítsd be a csapatodat!");
            Rect(root,"Teams panel",-495,-45,510,470,panel);
            Label(root,"CSAPATOK",-495,120,460,60,37,Color.white);
            Label(root,string.IsNullOrWhiteSpace(team) ? "Nincs kiválasztott csapat" : "Aktív csapat: " + team,-495,25,455,85,29,cyan);
            Label(root,players.Length + " játékos  •  " + active.Count + " aktív",-495,-35,430,45,24,Color.white);
            Button(root,"Csapat beállítás",-495,-150,425,80,new Color(.21f,.4f,.67f),()=>Show("teams"));
            Button(root,"Beállítások",-495,-335,510,92,new Color(.23f,.27f,.48f),()=>Show("settings"),34);
            Rect(root,"Games panel",275,-105,970,590,new Color(.18f,.18f,.37f,.95f));
            Label(root,"JÁTÉKOK",260,148,850,68,42,Color.white);
            GameTile("Lufipukkasztó", -55,24,cyan,()=>Show("balloon"));
            GameTile("Buborékpukkasztó",410,24,pink,()=>Show("games"));
            GameTile("Gyümölcsszeletelő",-55,-177,new Color(.96f,.53f,.2f),()=>Show("games"));
            GameTile("Vakondos játék",410,-177,new Color(.52f,.8f,.34f),()=>Show("games"));
            Button(root,"További játékok",280,-338,490,65,new Color(.35f,.24f,.56f),()=>Show("games"),25);
        }

        private void GameTile(string name, float x, float y, Color accent, Action click)
        {
            Rect(root,name + " halo",x,y,435,176,accent);
            Button(root,name,x,y,421,164,Color.Lerp(panel,accent,.28f),click,33);
        }

        private void Settings()
        {
            Frame("BEÁLLÍTÁSOK","A csapatleírásokat tartalmazó mappa helye");
            Rect(root,"Settings panel",0,-60,1120,440,panel);
            Label(root,"Csapatleírások mappája",0,65,950,58,32,Color.white);
            folderInput = Field(root,folder,0,-15,980,65);
            Button(root,"Mappa mentése",0,-122,430,75,new Color(.13f,.46f,.65f),() => {
                folder = folderInput.text.Trim();
                PlayerPrefs.SetString(FolderKey,folder); PlayerPrefs.Save();
                LoadTeam(); Show("settings");
            });
            Label(root,"A mappában minden csapat külön .json fájlban tárolható.",0,-210,950,42,21,new Color(.75f,.84f,1f));
            BackButton();
        }

        private InputField Field(Transform parent, string value, float x, float y, float w, float h)
        {
            var rt = Rect(parent,"Input",x,y,w,h,new Color(.06f,.11f,.24f));
            var input = rt.gameObject.AddComponent<InputField>();
            var textRt = Rect(rt,"Value",0,0,w-32,h-8,Color.clear,false);
            var t = textRt.gameObject.AddComponent<Text>();
            t.font=font; t.fontSize=27; t.color=Color.white; t.alignment=TextAnchor.MiddleLeft;
            input.textComponent=t; input.text=value; return input;
        }

        [Serializable] private sealed class TeamData { public string name; public string[] players; public string[] activePlayers; }

        private string TeamFile(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) name=name.Replace(c,'_');
            return Path.Combine(folder,name+".json");
        }

        private void LoadTeam()
        {
            players=Array.Empty<string>(); active.Clear();
            if (string.IsNullOrWhiteSpace(team)) return;
            try {
                var file=TeamFile(team);
                if (!File.Exists(file)) return;
                var data=JsonUtility.FromJson<TeamData>(File.ReadAllText(file));
                players=data.players ?? Array.Empty<string>();
                if (data.activePlayers != null) foreach(var name in data.activePlayers) active.Add(name);
            } catch(Exception e) { Debug.LogWarning("[WallGames] Cannot load team: "+e.Message); }
        }

        private void SaveTeam()
        {
            if (string.IsNullOrWhiteSpace(team)) return;
            try {
                Directory.CreateDirectory(folder);
                File.WriteAllText(TeamFile(team),JsonUtility.ToJson(new TeamData {
                    name=team,players=players,activePlayers=new List<string>(active).ToArray()
                },true));
                PlayerPrefs.SetString(TeamKey,team); PlayerPrefs.Save();
            } catch(Exception e) { Debug.LogError("[WallGames] Cannot save team: "+e.Message); }
        }

        private void Teams()
        {
            Frame("CSAPAT BEÁLLÍTÁS","Válassz meglévő csapatot, vagy hozz létre újat!");
            Rect(root,"Team panel",0,-50,1180,470,panel);
            teamInput=Field(root,team,0,100,950,64);
            Button(root,"Csapat kiválasztása / létrehozása",0,5,800,72,new Color(.13f,.46f,.65f),()=>{
                var value=teamInput.text.Trim();
                if (value.Length==0) return;
                team=value; PlayerPrefs.SetString(TeamKey,team); LoadTeam(); SaveTeam(); Show("players");
            });
            Label(root,"Mentett csapatok",0,-85,850,45,26,Color.white);
            try {
                if (Directory.Exists(folder)) {
                    var files=Directory.GetFiles(folder,"*.json");
                    for(int i=0;i<Math.Min(4,files.Length);i++) {
                        string name=Path.GetFileNameWithoutExtension(files[i]);
                        int index=i;
                        Button(root,name,-390+index*260,-163,240,64,new Color(.26f,.3f,.54f),()=>{team=name;LoadTeam();SaveTeam();Show("players");},21);
                    }
                }
            } catch(Exception e) { Debug.LogWarning(e.Message); }
            BackButton();
        }

        private void Players()
        {
            Frame("JÁTÉKOSOK", "Csapat: " + team + "  •  Kattints a játékosra az aktív állapot váltásához");
            Rect(root,"Players panel",0,-70,1240,495,panel);
            for (int i=0;i<Math.Min(players.Length,12);i++) {
                string name=players[i];
                float x=-440+(i%3)*440, y=100-(i/3)*86;
                Button(root,(active.Contains(name)?"●  ":"○  ")+name,x,y,395,69,active.Contains(name)?new Color(.12f,.48f,.5f):new Color(.26f,.29f,.48f),()=>{
                    if(!active.Add(name)) active.Remove(name); SaveTeam(); Show("players");
                },24);
            }
            playerInput=Field(root,"",0,-258,650,59);
            Button(root,"Játékos hozzáadása",0,-327,410,62,new Color(.13f,.46f,.65f),()=>{
                var name=playerInput.text.Trim();
                if(name.Length==0 || Array.IndexOf(players,name)>=0) return;
                var list=new List<string>(players){name}; players=list.ToArray(); active.Add(name); SaveTeam(); Show("players");
            },23);
            BackButton("teams");
        }

        private void Games()
        {
            Frame("TOVÁBBI JÁTÉKOK","A játékok külön modulokban kapnak helyet.");
            Rect(root,"Games list",0,-40,1120,440,panel);
            Button(root,"Lufipukkasztó",0,85,720,82,new Color(.19f,.43f,.68f),()=>Show("balloon"),31);
            Label(root,"Buborékpukkasztó  •  Gyümölcsszeletelő  •  Vakondos játék",0,-70,1000,90,25,Color.white);
            Label(root,"A többi Unity játék későbbi fejlesztés.",0,-175,950,60,23,cyan);
            BackButton();
        }

        private void Balloon()
        {
            Frame("LUFIPUKKASZTÓ","A játék indítóképernyője – a játékmenet később készül el");
            Rect(root,"Balloon panel",0,-40,1150,480,new Color(.21f,.12f,.4f,.97f));
            Label(root,"●     ●     ●",0,70,1000,160,110,new Color(1f,.44f,.67f));
            Label(root,"Pukkaszd ki a lufikat!",0,-70,900,85,43,Color.white);
            Label(root,"Hamarosan indul a játék!",0,-155,850,65,29,cyan);
            BackButton();
        }
    }
}

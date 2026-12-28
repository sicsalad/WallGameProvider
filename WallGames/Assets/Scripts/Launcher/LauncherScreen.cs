using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace WallGames.Launcher
{
    // Attached to each authored Scene. The UI objects themselves are saved in .unity files.
    public sealed class LauncherScreen : MonoBehaviour
    {
        private const string FolderKey = "WallGames.TeamsFolder";
        private const string TeamKey = "WallGames.ActiveTeam";
        [Serializable] private sealed class Member { public string Name; public int Color; }
        [Serializable] private sealed class TeamFile { public Member[] Members; }
        private sealed class TeamData { public string[] players=Array.Empty<string>(); public string[] activePlayers=Array.Empty<string>(); public int[] colors=Array.Empty<int>(); }
        private string folder;
        private string team;
        private TeamData data;
        private string page;
        private Text status;

        private void Start()
        {
            Application.runInBackground = true;
            page = SceneManager.GetActiveScene().name;
            if (page == "MainMenu") BuildWindowControls();
            folder = global::WallGames.SharedTeamLocation.Resolve();
            global::WallGames.SharedTeamLocation.InitializeActiveTeam();
            team = PlayerPrefs.GetString(TeamKey, "");
            LoadTeam();
            if(page=="MainMenu") BuildTeamInput();
            foreach (var button in GetComponentsInChildren<Button>(true))
            {
                var id = button.gameObject.name;
                if (id.StartsWith("go:", StringComparison.Ordinal))
                {
                    var target = id.Substring(3);
                    button.onClick.AddListener(() => SceneManager.LoadScene(target));
                }
                else if (id == "save-folder") button.onClick.AddListener(SaveFolder);
                else if (id == "select-team") button.onClick.AddListener(SelectTeam);
                else if (id == "add-player") button.onClick.AddListener(AddPlayer);
                else if (id == "toggle-player") button.onClick.AddListener(TogglePlayer);
                else if (id == "set-player-color") button.onClick.AddListener(SetPlayerColor);
}
            status = FindText("Status");
            Refresh();
        }

        private void BuildWindowControls()
        {
            // Runtime-only launcher controls; never added to gameplay scenes.
            var canvas = GetComponentInParent<Canvas>() ?? FindObjectOfType<Canvas>();
            if (canvas == null) return;
            var panel = new GameObject("Window and exit controls", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(canvas.transform, false);
            var rect = (RectTransform)panel.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(1, 1);
            rect.pivot = new Vector2(1, 1);
            rect.anchoredPosition = new Vector2(-12, -12);
            rect.sizeDelta = new Vector2(330, 94);
            panel.GetComponent<Image>().color = new Color(.03f, .07f, .14f, .94f);
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var sizes = new[] { new Vector2Int(1024, 640), new Vector2Int(1280, 800), new Vector2Int(1600, 1000), new Vector2Int(1920, 1080) };
            int current = 1;
            for (int i = 0; i < sizes.Length; i++)
                if (Screen.width == sizes[i].x && Screen.height == sizes[i].y) current = i;
            int selected = current;
            Text sizeText = null;
            void UpdateSize() { if (sizeText != null) sizeText.text = sizes[selected].x + " × " + sizes[selected].y; }
            Button MakeButton(string name, string caption, Vector2 position, Vector2 dimensions, Action onClick)
            {
                var obj = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
                obj.transform.SetParent(panel.transform, false);
                var r = (RectTransform)obj.transform;
                r.anchorMin = r.anchorMax = new Vector2(.5f, .5f);
                r.anchoredPosition = position; r.sizeDelta = dimensions;
                obj.GetComponent<Image>().color = new Color(.13f, .31f, .52f);
                var button = obj.GetComponent<Button>();
                button.onClick.AddListener(() => onClick());
                var label = new GameObject("Label", typeof(RectTransform), typeof(Text));
                label.transform.SetParent(obj.transform, false);
                var lr = (RectTransform)label.transform;
                lr.anchorMin = Vector2.zero; lr.anchorMax = Vector2.one;
                lr.offsetMin = lr.offsetMax = Vector2.zero;
                var text = label.GetComponent<Text>();
                text.font = font; text.text = caption; text.fontSize = 17;
                text.color = Color.white; text.alignment = TextAnchor.MiddleCenter;
                text.raycastTarget = false;
                return button;
            }
            MakeButton("ToggleWindow", Screen.fullScreen ? "Ablak" : "Teljes képernyő", new Vector2(-78, 20), new Vector2(174, 36), () =>
            {
                bool full = !Screen.fullScreen;
                var size = sizes[selected];
                Screen.SetResolution(size.x, size.y, full ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
                var t = panel.transform.Find("ToggleWindow/Label")?.GetComponent<Text>();
                if (t != null) t.text = full ? "Ablak" : "Teljes képernyő";
            });
            MakeButton("Quit", "✕ Kilépés", new Vector2(104, 20), new Vector2(100, 36), () => Application.Quit());
            var sizeButton = MakeButton("WindowSize", "", new Vector2(-18, -24), new Vector2(274, 34), () =>
            {
                selected = (selected + 1) % sizes.Length;
                UpdateSize();
                if (!Screen.fullScreen)
                {
                    var size = sizes[selected];
                    Screen.SetResolution(size.x, size.y, FullScreenMode.Windowed);
                }
            });
            sizeText = sizeButton.GetComponentInChildren<Text>();
            UpdateSize();
        }
        private Text FindText(string id)
        {
            foreach (var t in GetComponentsInChildren<Text>(true))
                if (t.gameObject.name == id) return t;
            return null;
        }
        private InputField FindInput(string id)
        {
            foreach (var f in GetComponentsInChildren<InputField>(true))
                if (f.gameObject.name == id) return f;
            return null;
        }
        private string FileName(string value) => Path.Combine(folder,value,"Team.json");
        private bool ValidName(string value) => !string.IsNullOrWhiteSpace(value) && value!="." && value!=".." &&
            value.IndexOfAny(Path.GetInvalidFileNameChars())<0 && !value.Contains("/") && !value.Contains("\\");
        private void BuildTeamInput()
        {
            var canvas=GetComponentInParent<Canvas>() ?? FindFirstObjectByType<Canvas>();
            if(canvas==null)return;
            var panel=new GameObject("Active team entry",typeof(RectTransform));
            panel.transform.SetParent(canvas.transform,false);
            var rt=(RectTransform)panel.transform;
            rt.anchorMin=rt.anchorMax=new Vector2(0,1);rt.pivot=new Vector2(0,1);
            rt.anchoredPosition=new Vector2(24,-22);rt.sizeDelta=new Vector2(420,48);
            var fieldGo=new GameObject("ActiveTeamInput",typeof(RectTransform),typeof(Image),typeof(InputField));
            fieldGo.transform.SetParent(panel.transform,false);
            var fr=(RectTransform)fieldGo.transform;fr.anchorMin=Vector2.zero;fr.anchorMax=Vector2.one;
            fr.offsetMin=new Vector2(0,0);fr.offsetMax=new Vector2(-105,0);
            fieldGo.GetComponent<Image>().color=new Color(.07f,.13f,.24f,.95f);
            var labelGo=new GameObject("Text",typeof(RectTransform),typeof(Text));
            labelGo.transform.SetParent(fieldGo.transform,false);
            var lr=(RectTransform)labelGo.transform;lr.anchorMin=Vector2.zero;lr.anchorMax=Vector2.one;
            lr.offsetMin=new Vector2(12,2);lr.offsetMax=new Vector2(-8,-2);
            var label=labelGo.GetComponent<Text>();label.font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize=22;label.color=Color.white;label.alignment=TextAnchor.MiddleLeft;
            var field=fieldGo.GetComponent<InputField>();field.textComponent=label;field.lineType=InputField.LineType.SingleLine;
            field.SetTextWithoutNotify(team);
            field.onEndEdit.AddListener(value=>{var keyboard=UnityEngine.InputSystem.Keyboard.current; if(keyboard!=null && (keyboard.enterKey.isPressed || keyboard.numpadEnterKey.isPressed)) ChooseTeam(value);});
            var okGo=new GameObject("OK",typeof(RectTransform),typeof(Image),typeof(Button));
            okGo.transform.SetParent(panel.transform,false);
            var or=(RectTransform)okGo.transform;or.anchorMin=new Vector2(1,0);or.anchorMax=Vector2.one;
            or.offsetMin=new Vector2(-96,0);or.offsetMax=Vector2.zero;
            okGo.GetComponent<Image>().color=new Color(.13f,.4f,.63f);
            var okText=new GameObject("Text",typeof(RectTransform),typeof(Text));
            okText.transform.SetParent(okGo.transform,false);
            var otr=(RectTransform)okText.transform;otr.anchorMin=Vector2.zero;otr.anchorMax=Vector2.one;
            otr.offsetMin=otr.offsetMax=Vector2.zero;
            var ot=okText.GetComponent<Text>();ot.font=label.font;ot.text="OK";ot.fontSize=22;
            ot.color=Color.white;ot.alignment=TextAnchor.MiddleCenter;ot.raycastTarget=false;
            okGo.GetComponent<Button>().onClick.AddListener(()=>ChooseTeam(field.text));
        }
        private void ChooseTeam(string name)
        {
            name=name.Trim();
            if(!ValidName(name)) { SetStatus("Érvénytelen csapatnév.");return; }
            var previous=team;
            team=name;
            if(!File.Exists(FileName(team)))
            {
                data=new TeamData();
                SaveTeam();
                SetStatus("Új csapat létrehozva: "+team);
            }
            else
            {
                LoadTeam();
                PlayerPrefs.SetString(TeamKey,team);PlayerPrefs.Save();
                SetStatus("Csapat betöltve: "+team);
            }
            Refresh();
        }
        private void LoadTeam()
        {
            data=new TeamData();
            if(!ValidName(team))return;
            try
            {
                var path=FileName(team);
                if(!File.Exists(path))return;
                var loaded=JsonUtility.FromJson<TeamFile>(File.ReadAllText(path));
                if(loaded?.Members==null)throw new InvalidDataException("Missing Members in "+path);
                var names=new List<string>();var colors=new List<int>();
                foreach(var member in loaded.Members)
                    if(member!=null && !string.IsNullOrWhiteSpace(member.Name))
                    {names.Add(member.Name);colors.Add(member.Color);}
                data.players=names.ToArray();data.colors=colors.ToArray();
                data.activePlayers=(string[])data.players.Clone();
            }
            catch(Exception ex){SetStatus("Csapat betöltési hiba: "+ex.Message);}
        }
        private void SaveTeam()
        {
            if(!ValidName(team))return;
            try
            {
                Directory.CreateDirectory(Path.Combine(folder,team));
                var members=new Member[data.players.Length];
                for(int i=0;i<members.Length;i++)
                    members[i]=new Member{Name=data.players[i],Color=i<data.colors.Length?data.colors[i]:i%100};
                File.WriteAllText(FileName(team),JsonUtility.ToJson(new TeamFile{Members=members},true));
                PlayerPrefs.SetString(TeamKey,team);PlayerPrefs.Save();
            }
            catch(Exception ex){SetStatus("Mentési hiba: "+ex.Message);}
        }
        private void SetStatus(string value)
        {
            if (status != null) status.text = value;
            Debug.Log("[WallGames] " + value);
        }
        private void Refresh()
        {
            if (page == "MainMenu")
            {
                var title = FindText("ActiveTeam");
                if (title != null) title.text = string.IsNullOrWhiteSpace(team) ? "Nincs aktív csapat" : team;
                var count = FindText("PlayerCount");
                if (count != null) count.text = data.players.Length + " játékos • " + data.activePlayers.Length + " aktív";
            }
            if (page == "Settings")
            {
                var input = FindInput("FolderInput");
                if (input != null) input.text = folder;
            }
            if (page == "TeamSelection")
            {
                var input = FindInput("TeamInput");
                if (input != null) input.text = team;
                SetStatus("Írj be egy csapatnevet, majd válaszd ki.");
            }
            if (page == "TeamEditor")
            {
                var title = FindText("TeamTitle");
                if (title != null) title.text = string.IsNullOrWhiteSpace(team) ? "Nincs csapat kiválasztva" : "Csapat: " + team;
                var list = FindText("PlayerList");
                if (list != null)
                {
                    var lines = new List<string>();
                    for (int i = 0; i < data.players.Length; i++)
                        lines.Add((Array.IndexOf(data.activePlayers, data.players[i]) >= 0 ? "● " : "○ ") + data.players[i]);
                    list.text = lines.Count == 0 ? "Még nincs játékos." : string.Join("\n", lines);
                }
            }
        }
        private void SaveFolder()
        {
            var input = FindInput("FolderInput");
            if (input == null || string.IsNullOrWhiteSpace(input.text)) return;
            if (global::WallGames.SharedTeamLocation.IsManaged)
            {
                folder = global::WallGames.SharedTeamLocation.Resolve();
                input.text = folder;
                SetStatus("A telepített EasyWall közös csapatmappája rögzített.");
                return;
            }
            folder = input.text.Trim();
            PlayerPrefs.SetString(FolderKey, folder);
            PlayerPrefs.Save();
            LoadTeam();
            SetStatus("Mappa mentve.");
        }
        private void SelectTeam()
        {
            var input = FindInput("TeamInput");
            if (input == null || string.IsNullOrWhiteSpace(input.text)) return;
            ChooseTeam(input.text);
            if(ValidName(team))SceneManager.LoadScene("TeamEditor");
        }
        private void AddPlayer()
        {
            var input = FindInput("PlayerInput");
            if (input == null) return;
            var name = input.text.Trim();
            if (name.Length == 0 || Array.IndexOf(data.players, name) >= 0) return;
            var names = new List<string>(data.players) { name };
            var active = new List<string>(data.activePlayers) { name };
            data.players = names.ToArray();
            var colors = new List<int>(data.colors ?? Array.Empty<int>()) { (data.players.Length-1)%100 };
            data.colors = colors.ToArray();
            data.activePlayers = active.ToArray();
            SaveTeam();
            input.text = "";
            Refresh();
        }
        private void SetPlayerColor()
        {
            var input=FindInput("PlayerInput"); var colorInput=FindInput("ColorInput");
            if(input==null || colorInput==null) return;
            int index=Array.IndexOf(data.players,input.text.Trim());
            if(index<0 || !int.TryParse(colorInput.text,out int color) || color<1 || color>100) { SetStatus("Enter an existing player and color number 1–100."); return; }
            if(data.colors==null || data.colors.Length!=data.players.Length) { data.colors=new int[data.players.Length];for(int i=0;i<data.colors.Length;i++)data.colors[i]=i%100; }
            data.colors[index]=color-1; SaveTeam(); Refresh();
            SetStatus(input.text+": "+WallGames.Games.BalloonPop3D.BalloonPalette.Name(color-1));
        }
        private void TogglePlayer()
        {
            var input = FindInput("PlayerInput");
            if (input == null) return;
            var name = input.text.Trim();
            if (Array.IndexOf(data.players, name) < 0) { SetStatus("Írd be egy meglévő játékos nevét."); return; }
            var active = new List<string>(data.activePlayers);
            if (active.Contains(name)) active.Remove(name); else active.Add(name);
            data.activePlayers = active.ToArray();
            SaveTeam();
            Refresh();
            SetStatus(name + ": " + (active.Contains(name) ? "aktív" : "inaktív"));
        }
    }
}

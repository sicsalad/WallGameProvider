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
        private const string FolderKey = "WallGames.TeamsFolderOverride.v2";
        private const string TeamKey = "WallGames.ActiveTeam";
        [Serializable] private sealed class Member { public string Name; public int Color; }
        [Serializable] private sealed class TeamFile { public Member[] Members; }
        private sealed class TeamData { public string[] players=Array.Empty<string>(); public string[] activePlayers=Array.Empty<string>(); public int[] colors=Array.Empty<int>(); }
        private string folder;
        private string team;
        private TeamData data;
        private string page;
        private Text status, monitorLabel, resolutionLabel, windowModeLabel;
        private float nextDisplayRefresh;

        private void Start()
        {
            Application.runInBackground = true;
            page = SceneManager.GetActiveScene().name;
            if (page == "MainMenu" || page == "Settings") BuildWindowControls();
            if (page == "MainMenu" || page == "GameSelection") BuildTestEntry();
            folder = global::WallGames.Core.SharedTeamLocation.Resolve();
            global::WallGames.Core.SharedTeamLocation.InitializeActiveTeam();
            team = PlayerPrefs.GetString(TeamKey, "");
            LoadTeam();
            if(page=="MainMenu") BuildTeamInput();
            foreach (var button in GetComponentsInChildren<Button>(true))
            {
                var id = button.gameObject.name;
                if (id.StartsWith("go:", StringComparison.Ordinal))
                {
                    var target = id.Substring(3);
                    button.onClick.AddListener(() => { Core.Input.WallHitBridge.DiscardPendingHits(); SceneManager.LoadScene(target); });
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

        private static Button MakeButton(Transform parent, string name, string caption, Vector2 anchor, Vector2 position, Vector2 dimensions, Action onClick)
        {
            var obj = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            obj.transform.SetParent(parent, false);
            var r = (RectTransform)obj.transform;
            r.anchorMin = r.anchorMax = anchor; r.anchoredPosition = position; r.sizeDelta = dimensions;
            obj.GetComponent<Image>().color = new Color(.13f, .31f, .52f);
            var button = obj.GetComponent<Button>();
            if (onClick != null) button.onClick.AddListener(() => onClick());
            var label = new GameObject("Label", typeof(RectTransform), typeof(Text));
            label.transform.SetParent(obj.transform, false);
            var lr = (RectTransform)label.transform;
            lr.anchorMin = Vector2.zero; lr.anchorMax = Vector2.one;
            lr.offsetMin = new Vector2(6, 2); lr.offsetMax = new Vector2(-6, -2);
            var text = label.GetComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); text.text = caption; text.fontSize = 19;
            text.resizeTextForBestFit = true; text.resizeTextMinSize = 12; text.resizeTextMaxSize = 19;
            text.color = Color.white; text.alignment = TextAnchor.MiddleCenter; text.raycastTarget = false;
            return button;
        }

        private void BuildWindowControls()
        {
            var canvas = GetComponentInParent<Canvas>() ?? FindFirstObjectByType<Canvas>();
            if (canvas == null) return;
            bool isMainMenu = page == "MainMenu";
            var panel = new GameObject(isMainMenu ? "Kijelző és kilépés" : "Kijelző", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(canvas.transform, false);
            var rect = (RectTransform)panel.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(1, 1);
            rect.pivot = new Vector2(1, 1); rect.anchoredPosition = new Vector2(-12, -12);
            rect.sizeDelta = new Vector2(400, 125);
            panel.GetComponent<Image>().color = new Color(.03f, .07f, .14f, .94f);
            var center = new Vector2(.5f, .5f);
            monitorLabel = MakeButton(panel.transform, "NextDisplay", "Kijelző váltása", center, new Vector2(0, 40), new Vector2(382, 34),
                () => Core.WallDisplayController.Instance?.NextDisplay()).GetComponentInChildren<Text>();
            var info = new GameObject("Aktuális felbontás", typeof(RectTransform), typeof(Text));
            info.transform.SetParent(panel.transform, false);
            var ir = (RectTransform)info.transform;
            ir.anchorMin = ir.anchorMax = center; ir.anchoredPosition = new Vector2(0, 5); ir.sizeDelta = new Vector2(390, 28);
            resolutionLabel = info.GetComponent<Text>();
            resolutionLabel.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); resolutionLabel.fontSize = 15;
            resolutionLabel.color = Color.white; resolutionLabel.alignment = TextAnchor.MiddleCenter;
            resolutionLabel.resizeTextForBestFit = true; resolutionLabel.resizeTextMinSize = 11; resolutionLabel.resizeTextMaxSize = 15;
            resolutionLabel.raycastTarget = false;
            windowModeLabel = MakeButton(panel.transform, "ToggleWindow", "Ablak", center, new Vector2(isMainMenu ? -90 : 0, -36), new Vector2(isMainMenu ? 194 : 382, 34),
                () => Core.WallDisplayController.Instance?.ToggleMenuWindow()).GetComponentInChildren<Text>();
            if (isMainMenu) MakeButton(panel.transform, "Quit", "✕ Kilépés", center, new Vector2(107, -36), new Vector2(176, 34), Core.WallGamesLifecycle.Quit);
            RefreshDisplayControls();
        }

        private void Update()
        {
            if (monitorLabel != null && Time.unscaledTime >= nextDisplayRefresh)
            {
                nextDisplayRefresh = Time.unscaledTime + .5f;
                RefreshDisplayControls();
            }
        }

        private void RefreshDisplayControls()
        {
            var display = Core.WallDisplayController.Instance;
            if (display == null || monitorLabel == null) return;
            monitorLabel.text = display.IsMoving ? "Kijelző áthelyezése…" : "Kijelző: " + display.DisplayLabel() + "  ›";
            resolutionLabel.text = display.ResolutionLabel();
            windowModeLabel.text = display.FullScreen ? "Ablakos menü" : "Teljes képernyő";
        }

        private void BuildTestEntry()
        {
            var canvas = GetComponentInParent<Canvas>() ?? FindFirstObjectByType<Canvas>();
            if (canvas == null) return;
            // Keep the existing authored menu layout; add the test as another real game entry.
            var button = MakeButton(canvas.transform, "HitTestEntry", "⊗ Tesztképernyő", new Vector2(.5f,.5f),
                page == "MainMenu" ? new Vector2(70,-335) : new Vector2(0,86),
                page == "MainMenu" ? new Vector2(420,64) : new Vector2(850,85), () =>
                {
                    Core.Input.WallHitBridge.DiscardPendingHits();
                    SceneManager.LoadScene("HitTest");
                });
            button.GetComponent<Image>().color = new Color(.07f,.46f,.48f);
            button.GetComponentInChildren<Text>().resizeTextMaxSize = 27;
            button.GetComponentInChildren<Text>().fontSize = 27;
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
                if (input != null) { input.text = folder; input.interactable = !global::WallGames.Core.SharedTeamLocation.IsManaged; }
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
            if (global::WallGames.Core.SharedTeamLocation.IsManaged)
            {
                folder = global::WallGames.Core.SharedTeamLocation.Resolve();
                input.text = folder;
                SetStatus("A telepített EasyWall közös csapatmappája rögzített.");
                return;
            }
            folder = Path.GetFullPath(input.text.Trim());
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

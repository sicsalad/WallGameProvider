using System;
using System.Collections.Generic;
using UnityEngine;
using WallGames.Core.Results;

namespace WallGames.Games.BalloonPop3D
{
    public sealed class BalloonPop3DUI : MonoBehaviour
    {
        [SerializeField] private BalloonPop3DGame _game;
        [SerializeField] private Font _font;
        [SerializeField] private Sprite _panelSprite, _buttonSprite;
        [SerializeField] private GameObject _menu, _hud, _results, _palette, _paused;
        [SerializeField] private RectTransform _rosterContent, _hudContent, _resultContent, _paletteContent;
        [SerializeField] private UnityEngine.UI.Text _status, _counts, _timer, _summary, _resultTitle, _teamTitle, _pauseCaption, _modeCaption, _durationCaption, _testCaption;
        [SerializeField] private UnityEngine.UI.Text[] _podiumLabels;
        [SerializeField] private UnityEngine.UI.Image[] _podiumColors;
        [SerializeField] private UnityEngine.UI.InputField _teamField, _search;
        [SerializeField] private UnityEngine.UI.Slider _size, _shape, _burst;
        [SerializeField] private UnityEngine.UI.Text _sizeLabel, _shapeLabel, _burstLabel;
        [SerializeField] private UnityEngine.UI.Button _add, _teamEditor;
        private readonly List<GameObject> _rows=new List<GameObject>();
        private readonly List<UnityEngine.UI.Text> _scores=new List<UnityEngine.UI.Text>();
        private BalloonPlayer _colorPlayer;
        private UnityEngine.UI.Dropdown _teamDropdown;
        private bool _changingTeam;
        // Presentation-only toggles: gameplay, scoring and LiDAR hit handling stay active.
        private bool _showControls = true, _showScores = true, _showHud = true;
        private GameObject _pauseButton, _exitButton, _scorePanel;
        private void Update()
        {
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (keyboard == null) return;
            if (keyboard.f1Key.wasPressedThisFrame) { _showControls = !_showControls; ApplyHudVisibility(); }
            if (keyboard.f2Key.wasPressedThisFrame) { _showScores = !_showScores; ApplyHudVisibility(); }
            if (keyboard.f3Key.wasPressedThisFrame) { _showHud = !_showHud; ApplyHudVisibility(); }
        }
        private void ResolveHudParts()
        {
            if (_hud == null || _hudContent == null) return;
            if (_pauseButton == null || _exitButton == null)
            {
                foreach (var button in _hud.GetComponentsInChildren<UnityEngine.UI.Button>(true))
                {
                    if (button.name == "Pause") _pauseButton = button.gameObject;
                    else if (button.name == "Exit") _exitButton = button.gameObject;
                }
            }
            if (_scorePanel == null) _scorePanel = _hudContent.parent.parent.gameObject;
            // The score display is information only, not a clickable overlay.
            // Disable its UI raycast targets so mouse/touch and LiDAR hits pass through to 3D balloons.
            foreach (var graphic in _scorePanel.GetComponentsInChildren<UnityEngine.UI.Graphic>(true))
                graphic.raycastTarget = false;
            foreach (var graphic in _hud.GetComponentsInChildren<UnityEngine.UI.Graphic>(true))
                if (graphic.transform.name == "TopBar") graphic.raycastTarget = false;
        }
        private void ApplyHudVisibility()
        {
            if (_hud == null || _game == null) return;
            ResolveHudParts();
            bool playing = _game.State == BalloonRoundState.Playing || _game.State == BalloonRoundState.Paused;
            _hud.SetActive(playing && _showHud);
            if (_pauseButton != null) _pauseButton.SetActive(_showControls);
            if (_exitButton != null) _exitButton.SetActive(_showControls);
            if (_scorePanel != null)
                _scorePanel.SetActive(_showScores && !_game.Settings.cooperative && _game.Players.Count > 1);
            // The paused banner follows the whole-HUD toggle but remains independent of F1/F2.
            if (_paused != null) _paused.SetActive(playing && _showHud && _game.State == BalloonRoundState.Paused);
        }
        private static readonly Color Navy=new Color(.025f,.065f,.16f,.95f), Cyan=new Color(.15f,.85f,1), Gold=new Color(1,.8f,.3f);
        private void Start()
        {
            foreach(var scroll in GetComponentsInChildren<UnityEngine.UI.ScrollRect>(true))
            {
                foreach(var button in scroll.GetComponentsInChildren<UnityEngine.UI.Button>(true))
                {
                    if(button.name=="Up") button.onClick.AddListener(()=>scroll.verticalNormalizedPosition=Mathf.Clamp01(scroll.verticalNormalizedPosition+.22f));
                    if(button.name=="Down") button.onClick.AddListener(()=>scroll.verticalNormalizedPosition=Mathf.Clamp01(scroll.verticalNormalizedPosition-.22f));
                }
            }
            _size.SetValueWithoutNotify(_game.Settings.size/5); _shape.SetValueWithoutNotify(_game.Settings.shape/5); _burst.SetValueWithoutNotify(_game.Settings.burst/5);
            _teamField.SetTextWithoutNotify(_game.Settings.teamName);
            SetupTeamSelector();
            _add.gameObject.SetActive(!_game.Team.Central); _teamEditor.gameObject.SetActive(_game.Team.Central);
            _search.onValueChanged.AddListener(_=>FilterRoster());
            _teamField.onEndEdit.AddListener(SelectTypedTeam);
            _size.onValueChanged.AddListener(v=>{_game.Settings.size=(int)v*5;SettingsLabels();Save();});
            _shape.onValueChanged.AddListener(v=>{_game.Settings.shape=(int)v*5;SettingsLabels();Save();});
            _burst.onValueChanged.AddListener(v=>{_game.Settings.burst=(int)v*5;SettingsLabels();Save();});
            Bind(_menu,"Mode",()=>{_game.Settings.cooperative=!_game.Settings.cooperative;SettingsLabels();Save();});
            Bind(_menu,"Duration",()=>{int[] d={60,120,300,600};_game.Settings.duration=d[(Array.IndexOf(d,_game.Settings.duration)+1)%4];SettingsLabels();Save();});
            Bind(_menu,"ClickTest",()=>{_game.Settings.clickTest=!_game.Settings.clickTest;SettingsLabels();Save();});
            Bind(_menu,"Start",()=>{_status.text=_game.StartRound();});
            Bind(_menu,"MainMenu",_game.ExitToMainMenu);
            Bind(_menu,"AddPlayer",()=>{if(_game.Settings.players.Count>=100)return;var used=new HashSet<int>();foreach(var p in _game.Settings.players)used.Add(p.color);int c=0;while(c<99&&used.Contains(c))c++;_game.Settings.players.Add(new BalloonPlayer{name="Player "+(_game.Settings.players.Count+1),color=c});RebuildRoster();Save();});
            Bind(_menu,"TeamEditor",()=>{Save();UnityEngine.SceneManagement.SceneManager.LoadScene("TeamEditor");});
            Bind(_hud,"Pause",_game.TogglePause); Bind(_hud,"Exit",_game.ReturnToSetup);
            Bind(_results,"NewGame",_game.ReturnToSetup); Bind(_results,"MainMenu",_game.ReturnToSetup);
            // Existing authored scenes still contain the former Main Menu caption.
            foreach(var button in _results.GetComponentsInChildren<UnityEngine.UI.Button>(true))
                if(button.name=="MainMenu") { var label=button.GetComponentInChildren<UnityEngine.UI.Text>(true); if(label!=null) label.text="Setup"; }
            Bind(_palette,"Close",()=>_palette.SetActive(false));
            for(int i=0;i<100;i++) { int color=i; var button=ActionButton(_paletteContent,"Color "+i,BalloonPalette.Name(i),0,0,440,42,()=>{if(_colorPlayer!=null){_colorPlayer.color=color;RebuildRoster();Save();}_palette.SetActive(false);});button.GetComponent<UnityEngine.UI.Image>().color=Color.white;Swatch(button.transform,BalloonPalette.Color(i));RowHeight(button.gameObject,46); }
            _game.Changed+=Refresh; RebuildRoster();SettingsLabels();Refresh();
            if(!string.IsNullOrEmpty(_game.Team.Error))_status.text=_game.Team.Error;
        }
        private void OnDestroy() { if(_game!=null)_game.Changed-=Refresh; }
        private void Save() { _game.Team.Save(_game.Settings); if(!string.IsNullOrEmpty(_game.Team.Error)) _status.text=_game.Team.Error; }
        private void SetupTeamSelector()
        {
            // Build at runtime so already-authored Unity scenes also gain the selector.
            var selector=ActionButton(_menu.transform,"SelectTeam","Choose team",346,231,190,42,null);
            _teamDropdown=selector.gameObject.AddComponent<UnityEngine.UI.Dropdown>();
            _teamDropdown.targetGraphic=selector.GetComponent<UnityEngine.UI.Image>();
            var label=selector.GetComponentInChildren<UnityEngine.UI.Text>();
            _teamDropdown.captionText=label;
            _teamDropdown.options.Clear();
            _teamDropdown.options.Add(new UnityEngine.UI.Dropdown.OptionData("Choose team"));
            foreach(var name in _game.Team.AvailableTeams()) _teamDropdown.options.Add(new UnityEngine.UI.Dropdown.OptionData(name));
            // Unity Dropdown needs a template; use the standard built-in UI dropdown template.
            var templateRoot=Box(selector.transform,"Template",0,-180,300,320,Navy);
            templateRoot.anchorMin=new Vector2(0,0);templateRoot.anchorMax=new Vector2(1,0);
            templateRoot.pivot=new Vector2(.5f,1);templateRoot.anchoredPosition=new Vector2(0,-5);
            templateRoot.gameObject.AddComponent<UnityEngine.UI.ScrollRect>();
            var viewport=Box(templateRoot,"Viewport",0,0,300,320,Color.clear);
            viewport.anchorMin=Vector2.zero;viewport.anchorMax=Vector2.one;viewport.offsetMin=Vector2.zero;viewport.offsetMax=Vector2.zero;
            viewport.gameObject.AddComponent<UnityEngine.UI.Mask>().showMaskGraphic=false;
            var content=Box(viewport,"Content",0,0,300,42,Color.clear,false);
            content.anchorMin=new Vector2(0,1);content.anchorMax=new Vector2(1,1);content.pivot=new Vector2(.5f,1);
            var item=Box(content,"Item",0,-21,300,42,new Color(.14f,.32f,.57f));
            var toggle=item.gameObject.AddComponent<UnityEngine.UI.Toggle>();
            toggle.targetGraphic=item.GetComponent<UnityEngine.UI.Image>();
            var itemLabel=Label(item,"Team",0,0,285,40,20,Color.white);
            _teamDropdown.template=templateRoot;
            _teamDropdown.itemText=itemLabel;
            var scroll=templateRoot.GetComponent<UnityEngine.UI.ScrollRect>();
            scroll.content=content;scroll.viewport=viewport;scroll.horizontal=false;scroll.vertical=true;
            templateRoot.gameObject.SetActive(false);
            selector.onClick.RemoveAllListeners();
            selector.enabled=false;
            _teamDropdown.SetValueWithoutNotify(0);
            _teamDropdown.onValueChanged.AddListener(index=>{
                if(_changingTeam || index<=0 || index>=_teamDropdown.options.Count)return;
                SelectTypedTeam(_teamDropdown.options[index].text);
            });
            _add.gameObject.SetActive(false);
            _teamEditor.gameObject.SetActive(false);
        }
        private void SelectTypedTeam(string name)
        {
            if(_changingTeam)return;
            _changingTeam=true;
            if(_game.Team.TryLoadTeam(name,out var settings))
            {
                _game.ApplyTeam(settings);
                _teamField.SetTextWithoutNotify(settings.teamName);
                _size.SetValueWithoutNotify(settings.size/5);
                _shape.SetValueWithoutNotify(settings.shape/5);
                _burst.SetValueWithoutNotify(settings.burst/5);
                _search.SetTextWithoutNotify("");
                RebuildRoster();SettingsLabels();
                _status.text="Team loaded: "+settings.teamName;
            }
            else _status.text=_game.Team.Error;
            _changingTeam=false;
        }
        private static void Bind(GameObject root,string id,Action callback) { foreach(var b in root.GetComponentsInChildren<UnityEngine.UI.Button>(true))if(b.name==id)b.onClick.AddListener(()=>callback()); }
        private void SettingsLabels()
        {
            _sizeLabel.text="Balloon size: "+_game.Settings.size+"%"; _shapeLabel.text="Balloon shape: "+_game.Settings.shape+"%"; _burstLabel.text="Burst effect: "+_game.Settings.burst+"%";
            _modeCaption.text=_game.Settings.cooperative?"Cooperative • shared points":"Competitive • fewest points wins";
            _durationCaption.text="Duration: "+(_game.Settings.duration/60)+" min";
            _testCaption.text="Click test: "+(_game.Settings.clickTest?"On":"Off");
        }
        private void RebuildRoster()
        {
            foreach(var row in _rows){row.SetActive(false);Destroy(row);} _rows.Clear();
            foreach(var p in _game.Settings.players)
            {
                var row=Box(_rosterContent,"Player: "+p.name,0,0,960,50,new Color(.08f,.14f,.25f,.9f));RowHeight(row.gameObject,56);_rows.Add(row.gameObject);
                var participation=ActionButton(row,"Participation",p.active?"ON":"OFF",-431,0,70,40,null);
                participation.onClick.AddListener(()=>{p.active=!p.active;participation.GetComponentInChildren<UnityEngine.UI.Text>().text=p.active?"ON":"OFF";Count();Save();});
                var name=Field(row,"PlayerName",p.name,-166,0,440,40);name.interactable=!_game.Team.Central;
                name.onEndEdit.AddListener(v=>{p.name=v.Trim();row.name="Player: "+p.name;Save();});
                var color=ActionButton(row,"PlayerColor",BalloonPalette.Name(p.color),194,0,230,40,()=>{_colorPlayer=p;_palette.SetActive(true);});color.GetComponent<UnityEngine.UI.Image>().color=Color.white;color.interactable=!_game.Team.Central;
                Swatch(color.transform,BalloonPalette.Color(p.color));
                var remove=ActionButton(row,"Remove","Remove",386,0,124,40,()=>{_game.Settings.players.Remove(p);RebuildRoster();Save();});remove.gameObject.SetActive(!_game.Team.Central);
            }
            Count();FilterRoster();
        }
        private void FilterRoster() { for(int i=0;i<_rows.Count;i++)_rows[i].SetActive(_game.Settings.players[i].name.IndexOf(_search.text,StringComparison.OrdinalIgnoreCase)>=0); }
        private void Count() { _counts.text=_game.Settings.players.Count+" team members • "+_game.Settings.players.FindAll(p=>p.active).Count+" participating"; }
        private void Refresh()
        {
            var state=_game.State;
            if(state==BalloonRoundState.Menu && _scores.Count>0) { foreach(var score in _scores){score.gameObject.SetActive(false);Destroy(score.gameObject);}_scores.Clear(); }
            _menu.SetActive(state==BalloonRoundState.Menu); _hud.SetActive(state==BalloonRoundState.Playing||state==BalloonRoundState.Paused); _results.SetActive(state==BalloonRoundState.Results); _paused.SetActive(state==BalloonRoundState.Paused);
            if(state!=BalloonRoundState.Menu)_palette.SetActive(false);
            _pauseCaption.text=state==BalloonRoundState.Paused?"Resume":"Pause";
            int sec=Mathf.CeilToInt(_game.Remaining);string timer=(sec/60)+":"+(sec%60).ToString("00");if(_timer.text!=timer)_timer.text=timer;
            _teamTitle.text=string.IsNullOrWhiteSpace(_game.Settings.teamName)?"Balloon Pop 3D":_game.Settings.teamName;
            if(_game.Settings.cooperative||_game.Players.Count==1) { _summary.text=(_game.Settings.cooperative?"Shared team":"Single player")+": "+_game.SharedPoints+" points • "+_game.SharedHits+" balloons";_hudContent.parent.parent.gameObject.SetActive(false); }
            else
            {
                _summary.text="Competitive • fewest points wins";_hudContent.parent.parent.gameObject.SetActive(true);
                if(_scores.Count!=_game.Players.Count) { foreach(var text in _scores){text.gameObject.SetActive(false);Destroy(text.gameObject);}_scores.Clear();foreach(var p in _game.Players){var text=Label(_hudContent,p.name,0,0,390,35,21,Color.white);RowHeight(text.gameObject,38);Swatch(text.transform,BalloonPalette.Color(p.color));_scores.Add(text);} }
                for(int i=0;i<_scores.Count;i++) { string value=_game.Players[i].name+": "+_game.Players[i].points+" pts";if(_scores[i].text!=value)_scores[i].text=value; }
            }
            ApplyHudVisibility();
            if(state==BalloonRoundState.Results)ShowResults();
        }
        private void ShowResults()
        {
            foreach(Transform child in _resultContent){child.gameObject.SetActive(false);Destroy(child.gameObject);}
            var sorted=BalloonSequence.Rank(_game.Players); bool shared=_game.Settings.cooperative, single=sorted.Count==1;
            bool tied=false;for(int i=1;i<sorted.Count;i++)if(sorted[i-1].points==sorted[i].points)tied=true;
            _resultTitle.text=shared?"Team achievement • "+_game.SharedPoints+" points / "+_game.SharedHits+" balloons":single?"Single-player score • "+sorted[0].points+" points / "+sorted[0].hits+" balloons":"Fewest points wins"+(tied?" • TIE — shared placements":"");
            for(int i=0;i<3;i++) { _podiumLabels[i].transform.parent.gameObject.SetActive(!shared && i<sorted.Count);if(i<sorted.Count){var p=sorted[i];int place=BalloonSequence.Placement(sorted,i);_podiumLabels[i].text="#"+place+"\n"+p.name+"\n"+p.points+" points";_podiumColors[i].color=BalloonPalette.Color(p.color);_podiumLabels[i].transform.parent.GetComponent<UnityEngine.UI.Image>().color=place==1?new Color(.7f,.49f,.1f):place==2?new Color(.4f,.5f,.6f):new Color(.52f,.29f,.14f);} }
            Label(_resultContent,"Team: "+_game.Settings.teamName,0,0,960,38,22,Cyan).gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight=42;
            if(shared)Label(_resultContent,"Shared score — all participants played together",0,0,960,40,24,Color.white).gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight=45;
            foreach(var p in sorted) { int i=sorted.IndexOf(p);var text=Label(_resultContent,(shared?"Participant: ":"#"+BalloonSequence.Placement(sorted,i)+"  ")+p.name+(shared?"":"  •  "+p.points+" points • "+p.hits+" hits"),0,0,960,40,22,Color.white);RowHeight(text.gameObject,44);Swatch(text.transform,BalloonPalette.Color(p.color)); }
            if(!string.IsNullOrEmpty(WallGamesResults.LastSaveError))Label(_resultContent,"Result storage failed: "+WallGamesResults.LastSaveError,0,0,960,50,18,Gold).gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight=55;
        }
        public void Build(BalloonPop3DGame game,Font font,Sprite panel,Sprite button)
        {
            _game=game;_font=font;_panelSprite=panel;_buttonSprite=button;
            var canvas=GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;
            var scaler=GetComponent<UnityEngine.UI.CanvasScaler>();scaler.uiScaleMode=UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1280,800);scaler.screenMatchMode=UnityEngine.UI.CanvasScaler.ScreenMatchMode.Expand;
            var safe=Box(transform,"Safe 1280x800",0,0,1280,800,Color.clear,false);
            _menu=Box(safe,"Setup",0,0,1160,770,Navy).gameObject;
            Label(_menu.transform,"BALLOON POP 3D",0,340,1050,65,43,Gold);
            Label(_menu.transform,"A storybook garden • simultaneous wall play",0,287,1050,40,22,Cyan);
            _teamField=Field(_menu.transform,"TeamName","",-160,231,590,42);Label(_menu.transform,"Team",-489,231,76,42,21,Color.white);
            _add=ActionButton(_menu.transform,"AddPlayer","+ Player",346,231,190,42,null);
            _teamEditor=ActionButton(_menu.transform,"TeamEditor","Team Editor",346,231,190,42,null);
            _modeCaption=ActionButton(_menu.transform,"Mode","Competitive • fewest points wins",-216,173,598,46,null).GetComponentInChildren<UnityEngine.UI.Text>();
            _durationCaption=ActionButton(_menu.transform,"Duration","Duration: 1 min",363,173,278,46,null).GetComponentInChildren<UnityEngine.UI.Text>();
            _size=SettingSlider(_menu.transform,"Size",-347,92,10,100,24,out _sizeLabel);
            _shape=SettingSlider(_menu.transform,"Shape",0,92,13,23,18,out _shapeLabel);
            _burst=SettingSlider(_menu.transform,"Burst",347,92,5,28,13,out _burstLabel);
            _testCaption=ActionButton(_menu.transform,"ClickTest","Click test: On",-360,20,275,40,null).GetComponentInChildren<UnityEngine.UI.Text>();
            _search=Field(_menu.transform,"Search","",190,20,620,40);var placeholder=Label(_search.transform,"Search team members…",0,0,590,34,20,new Color(.6f,.7f,.8f));_search.placeholder=placeholder;
            _rosterContent=Scroll(_menu.transform,"Roster",0,-136,1030,250);
            _counts=Label(_menu.transform,"",0,-285,970,32,20,Cyan);
            _status=Label(_menu.transform,"",0,-315,1080,32,19,Gold);
            ActionButton(_menu.transform,"Start","START ROUND",145,-350,480,54,null);ActionButton(_menu.transform,"MainMenu","Main Menu",-360,-350,260,54,null);
            _hud=Box(safe,"HUD",0,0,1280,800,Color.clear,false).gameObject;
            var top=Box(_hud.transform,"TopBar",0,353,1260,92,Navy);
            _teamTitle=Label(top,"",-358,20,520,30,23,Gold);_summary=Label(top,"",-255,-18,725,34,20,Color.white);
            _timer=Label(top,"1:00",227,0,130,62,38,Cyan);
            _pauseCaption=ActionButton(top,"Pause","Pause",401,0,170,56,null).GetComponentInChildren<UnityEngine.UI.Text>();ActionButton(top,"Exit","Exit",560,0,116,56,null);
            _hudContent=Scroll(_hud.transform,"All player scores",-424,207,422,174);
            _paused=Box(_hud.transform,"PauseIndicator",0,0,600,230,Navy).gameObject;Label(_paused.transform,"PAUSED",0,38,550,60,48,Gold);Label(_paused.transform,"Space or Resume to continue",0,-38,540,50,24,Color.white);
            _results=Box(safe,"Results",0,0,1160,760,Navy).gameObject;Label(_results.transform,"ROUND COMPLETE",0,322,1050,65,44,Gold);_resultTitle=Label(_results.transform,"",0,263,1050,55,26,Cyan);
            _podiumLabels=new UnityEngine.UI.Text[3];_podiumColors=new UnityEngine.UI.Image[3];
            for(int i=0;i<3;i++) { int[] x={0,-336,336};float y=i==0?135:111;var podium=Box(_results.transform,"Podium "+(i+1),x[i],y,300,i==0?170:122,i==0?new Color(.7f,.49f,.1f):i==1?new Color(.4f,.5f,.6f):new Color(.52f,.29f,.14f));_podiumLabels[i]=Label(podium,"",0,0,270,110,24,Color.white);_podiumColors[i]=Box(podium,"PlayerColor",0,-(i==0?73:49),250,10,Cyan).GetComponent<UnityEngine.UI.Image>(); }
            _resultContent=Scroll(_results.transform,"Full ranking",0,-127,1030,282);
            ActionButton(_results.transform,"NewGame","New Game",240,-325,410,58,null);ActionButton(_results.transform,"MainMenu","Setup",-240,-325,410,58,null);
            _palette=Box(safe,"Choose color",0,0,600,710,Navy).gameObject;Label(_palette.transform,"CHOOSE BALLOON COLOR",0,303,550,55,28,Cyan);_paletteContent=Scroll(_palette.transform,"100 colors",0,0,520,510);ActionButton(_palette.transform,"Close","Close",0,-300,300,50,null);
            _hud.SetActive(false);_results.SetActive(false);_palette.SetActive(false);_paused.SetActive(false);
        }
        private RectTransform Box(Transform parent,string id,float x,float y,float w,float h,Color color,bool graphic=true)
        {
            var go=new GameObject(id,typeof(RectTransform));go.transform.SetParent(parent,false);var rt=go.GetComponent<RectTransform>();rt.anchorMin=rt.anchorMax=new Vector2(.5f,.5f);rt.sizeDelta=new Vector2(w,h);rt.anchoredPosition=new Vector2(x,y);
            if(graphic){var image=go.AddComponent<UnityEngine.UI.Image>();image.color=color;image.sprite=_panelSprite;image.type=UnityEngine.UI.Image.Type.Sliced;image.raycastTarget=true;}return rt;
        }
        private UnityEngine.UI.Text Label(Transform parent,string value,float x,float y,float w,float h,int size,Color color)
        {
            var rt=Box(parent,"Label",x,y,w,h,Color.clear,false);var t=rt.gameObject.AddComponent<UnityEngine.UI.Text>();t.font=_font;t.text=value;t.fontSize=size;t.color=color;t.alignment=TextAnchor.MiddleCenter;t.raycastTarget=false;t.horizontalOverflow=HorizontalWrapMode.Wrap;return t;
        }
        private UnityEngine.UI.Button ActionButton(Transform parent,string id,string value,float x,float y,float w,float h,Action action)
        {
            var rt=Box(parent,id,x,y,w,h,new Color(.14f,.32f,.57f));rt.GetComponent<UnityEngine.UI.Image>().sprite=_buttonSprite;var b=rt.gameObject.AddComponent<UnityEngine.UI.Button>();b.targetGraphic=rt.GetComponent<UnityEngine.UI.Image>();if(action!=null)b.onClick.AddListener(()=>action());Label(rt,value,0,0,w-18,h-6,21,Color.white);return b;
        }
        private UnityEngine.UI.InputField Field(Transform parent,string id,string value,float x,float y,float w,float h)
        {
            var rt=Box(parent,id,x,y,w,h,new Color(.03f,.09f,.18f));var field=rt.gameObject.AddComponent<UnityEngine.UI.InputField>();field.targetGraphic=rt.GetComponent<UnityEngine.UI.Image>();field.textComponent=Label(rt,value,0,0,w-24,h-6,21,Color.white);field.textComponent.alignment=TextAnchor.MiddleLeft;field.text=value;return field;
        }
        private UnityEngine.UI.Slider SettingSlider(Transform parent,string id,float x,float y,int min,int max,int value,out UnityEngine.UI.Text caption)
        {
            caption=Label(parent,id,x,y+24,310,32,21,Color.white);var rt=Box(parent,id,x,y-8,300,24,new Color(.1f,.25f,.4f));var slider=rt.gameObject.AddComponent<UnityEngine.UI.Slider>();slider.minValue=min;slider.maxValue=max;slider.wholeNumbers=true;
            var area=Box(rt,"Handle Area",0,0,276,24,Color.clear,false);var handle=Box(area,"Handle",0,0,24,34,Cyan);slider.handleRect=handle;slider.targetGraphic=handle.GetComponent<UnityEngine.UI.Image>();slider.value=value;return slider;
        }
        private void Swatch(Transform parent,Color color)
        {
            var rt=Box(parent,"Assigned Color",0,0,16,22,color);
            rt.anchorMin=rt.anchorMax=new Vector2(0,.5f);rt.pivot=new Vector2(0,.5f);rt.anchoredPosition=new Vector2(8,0);
            var image=rt.GetComponent<UnityEngine.UI.Image>();image.sprite=null;image.raycastTarget=false;
        }
        private static void RowHeight(GameObject row,float height) { var element=row.AddComponent<UnityEngine.UI.LayoutElement>();element.preferredHeight=height;element.minHeight=height; }
        private RectTransform Scroll(Transform parent,string id,float x,float y,float w,float h)
        {
            var root=Box(parent,id,x,y,w,h,new Color(.025f,.05f,.12f,.92f));var scroll=root.gameObject.AddComponent<UnityEngine.UI.ScrollRect>();scroll.horizontal=false;scroll.movementType=UnityEngine.UI.ScrollRect.MovementType.Clamped;scroll.scrollSensitivity=35;
            var viewport=Box(root,"Viewport",-24,0,w-48,h,Color.white);viewport.GetComponent<UnityEngine.UI.Image>().sprite=null;var mask=viewport.gameObject.AddComponent<UnityEngine.UI.Mask>();mask.showMaskGraphic=false;
            var content=Box(viewport,"Content",0,0,w-48,0,Color.clear,false);content.anchorMin=new Vector2(0,1);content.anchorMax=new Vector2(1,1);content.pivot=new Vector2(.5f,1);content.sizeDelta=Vector2.zero;content.anchoredPosition=Vector2.zero;
            var layout=content.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();layout.childControlWidth=true;layout.childControlHeight=true;layout.childForceExpandHeight=false;layout.childForceExpandWidth=true;layout.spacing=3;
            var fitter=content.gameObject.AddComponent<UnityEngine.UI.ContentSizeFitter>();fitter.verticalFit=UnityEngine.UI.ContentSizeFitter.FitMode.PreferredSize;scroll.viewport=viewport;scroll.content=content;
            ActionButton(root,"Up","▲",w/2-24,h/2-24,44,44,()=>scroll.verticalNormalizedPosition=Mathf.Clamp01(scroll.verticalNormalizedPosition+.22f));ActionButton(root,"Down","▼",w/2-24,-h/2+24,44,44,()=>scroll.verticalNormalizedPosition=Mathf.Clamp01(scroll.verticalNormalizedPosition-.22f));
            return content;
        }
    }
}

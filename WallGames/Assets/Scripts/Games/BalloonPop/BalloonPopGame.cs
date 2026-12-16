using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.InputSystem;

namespace WallGames.Games.BalloonPop
{
    // Native Unity port of EasyWall/MiniGames/BalloonPop/index.html.
    // The logical playfield is 1280x800, matching the original browser game.
    public sealed class BalloonPopGame : MonoBehaviour, IPointerDownHandler
    {
        [Serializable] public sealed class Player
        {
            public string name;
            public int color;
            public bool active = true;
            public int score;
            public int hits;
        }
        private sealed class Balloon
        {
            public RectTransform rect;
            public Image image;
            public int owner;
            public bool small, fast, bomb;
            public float x,y,r,speed,wobble,rotation,spin;
        }
        private sealed class Particle
        {
            public RectTransform rect;
            public Vector2 velocity;
            public float life;
        }
        private const float W=1280f,H=800f;
        private static readonly string[] Colors={"Piros","Kék","Zöld","Sárga","Lila","Narancs","Türkiz","Rózsaszín","Bordó","Világoskék","Lime","Arany"};
        private static readonly string[] Sprites={"balloon_red","balloon_blue","balloon_green","balloon_yellow","balloon_purple","balloon_orange","balloon_cyan","balloon_pink"};
        private readonly List<Player> players=new List<Player>();
        private readonly List<Balloon> balloons=new List<Balloon>();
        private readonly List<Particle> particles=new List<Particle>();
        private RectTransform playfield;
        private Canvas canvas;
        private Font font;
        private GameObject menu,results,hud;
        private Text scoreText,timerText,resultText;
        private Dropdown modeDropdown,durationDropdown;
        private Slider sizeSlider,shapeSlider,burstSlider;
        private Toggle testToggle;
        private bool started,paused,coop;
        private Text pauseLabel;
        private Text sizeValue,shapeValue,burstValue;
        private ParticleSystem burstParticles;
        private readonly Dictionary<Sprite, bool[]> alphaMasks = new Dictionary<Sprite, bool[]>();
        private float hudRefresh;
        private readonly List<Balloon> affectedBuffer=new List<Balloon>();
        private float duration=60,remaining,elapsed,spawnRate=2.4f;
        private int spawnIndex;
        private uint seed;
        private float size=1.2f,shape=.9f,burstSize=.65f;
        private string teamName="";
        private InputField teamField;
        private readonly List<InputField> nameFields=new List<InputField>();
        private readonly List<Dropdown> colorFields=new List<Dropdown>();
        private readonly List<Toggle> activeFields=new List<Toggle>();
        private RectTransform roster;
        private Text rosterCount;
        private readonly Dictionary<string,Sprite> sprites=new Dictionary<string,Sprite>();
        private static readonly Color Sky=new Color(.08f,.18f,.34f);

        private void Awake()
        {
            font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            canvas=GetComponentInChildren<Canvas>();
            if(canvas==null) { Debug.LogError("BalloonPop needs a Canvas"); enabled=false; return; }
            var root=canvas.transform as RectTransform;
            var scaler=canvas.GetComponent<CanvasScaler>();
            if(scaler==null)scaler=canvas.gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution=new Vector2(1280,800);
            scaler.screenMatchMode=CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight=.5f;
            // Hide the original placeholder elements; leave the scene and Back button intact.
            foreach(var child in new List<Transform>(Children(root)))
            {
                if(child.name=="Background" || child.name=="Logo" || child.name=="Heading" || child.name=="Subtitle" ||
                   child.name=="BalloonCard" || child.name.StartsWith("go:")) child.gameObject.SetActive(false);
            }
            var bg=Rect(root,"BalloonPlayfield",0,0,W,H,Sky);
            playfield=bg;
            var image=bg.GetComponent<Image>();
            image.sprite=Resources.Load<Sprite>("BalloonPop/background");
            image.color=Color.white;
            image.raycastTarget=true;
            var fit=bg.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode=AspectRatioFitter.AspectMode.FitInParent;
            fit.aspectRatio=W/H;
            bg.anchorMin=new Vector2(.5f,.5f);bg.anchorMax=new Vector2(.5f,.5f);
            bg.sizeDelta=new Vector2(1280,800);
            // Use an overlay that catches pointer events, but not balloon image events.
            var trigger=bg.gameObject.AddComponent<BalloonHitTarget>();
            trigger.game=this;
            menu=Rect(root,"Balloon Menu",0,0,1100,790,new Color(.07f,.16f,.31f,.97f)).gameObject;
            results=Rect(root,"Results",0,0,1100,720,new Color(.07f,.16f,.31f,.97f)).gameObject;
            hud=Rect(root,"HUD",0,0,1500,800,Color.clear,false).gameObject;
            BuildBurstParticles();
            BuildMenu();
            BuildResults();
            BuildHud();
            results.SetActive(false);hud.SetActive(false);
            LoadSprites();
            LoadTeam();
            RebuildRoster();
        }
        private static IEnumerable<Transform> Children(Transform parent)
        {
            for(int i=0;i<parent.childCount;i++)yield return parent.GetChild(i);
        }
        private RectTransform Rect(Transform parent,string name,float x,float y,float w,float h,Color color,bool graphic=true)
        {
            var go=new GameObject(name,typeof(RectTransform));
            go.transform.SetParent(parent,false);
            var rt=go.GetComponent<RectTransform>();
            rt.anchorMin=rt.anchorMax=new Vector2(.5f,.5f);
            rt.sizeDelta=new Vector2(w,h);rt.anchoredPosition=new Vector2(x,y);
            if(graphic) { var im=go.AddComponent<Image>();im.color=color; }
            return rt;
        }
        private Text Label(Transform parent,string value,float x,float y,float w,float h,int size,Color color,TextAnchor align=TextAnchor.MiddleCenter)
        {
            var rt=Rect(parent,"Text",x,y,w,h,Color.clear,false);
            var t=rt.gameObject.AddComponent<Text>();
            t.font=font;t.text=value;t.fontSize=size;t.color=color;t.alignment=align;
            t.resizeTextForBestFit=true;t.resizeTextMinSize=14;t.resizeTextMaxSize=size;t.raycastTarget=false;
            return t;
        }
        private Button Button(Transform parent,string value,float x,float y,float w,float h,Action action)
        {
            var rt=Rect(parent,value,x,y,w,h,new Color(1f,.77f,.31f));
            var button=rt.gameObject.AddComponent<Button>();
            button.onClick.AddListener(()=>action());
            Label(rt,value,0,0,w-12,h-8,25,new Color(.07f,.15f,.28f));
            return button;
        }
        private InputField Input(Transform parent,string value,float x,float y,float w,float h)
        {
            var rt=Rect(parent,"Input",x,y,w,h,new Color(.83f,.94f,1f));
            var input=rt.gameObject.AddComponent<InputField>();
            var t=Label(rt,value,0,0,w-18,h-8,22,new Color(.05f,.14f,.25f),TextAnchor.MiddleLeft);
            input.textComponent=t;input.text=value;
            return input;
        }
        private Dropdown Dropdown(Transform parent,string[] options,int selected,float x,float y,float w,float h)
        {
            // Standard Unity Dropdown requires a template. Build it as editable runtime UI.
            var rt=Rect(parent,"Dropdown",x,y,w,h,new Color(.83f,.94f,1f));
            var d=rt.gameObject.AddComponent<Dropdown>();
            var caption=Label(rt,"",0,0,w-16,h-8,19,new Color(.05f,.14f,.25f));
            d.captionText=caption;
            var template=Rect(rt,"Template",0,-h, w,Mathf.Min(360,options.Length*38+8),new Color(.83f,.94f,1f));
            template.anchorMin=new Vector2(0,0);template.anchorMax=new Vector2(1,0);
            template.pivot=new Vector2(.5f,1f);
            template.anchoredPosition=new Vector2(0,0);
            template.gameObject.AddComponent<ScrollRect>();
            var viewport=Rect(template,"Viewport",0,0,w,template.sizeDelta.y,Color.clear,false);
            viewport.anchorMin=Vector2.zero;viewport.anchorMax=Vector2.one;
            viewport.offsetMin=viewport.offsetMax=Vector2.zero;
            viewport.gameObject.AddComponent<RectMask2D>();
            var content=Rect(viewport,"Content",0,0,w,options.Length*38+8,Color.clear,false);
            content.anchorMin=new Vector2(0,1);content.anchorMax=new Vector2(1,1);
            content.pivot=new Vector2(.5f,1);
            content.anchoredPosition=Vector2.zero;
            var item=Rect(content,"Item",0,-19,w,38,Color.white);
            item.anchorMin=new Vector2(0,1);item.anchorMax=new Vector2(1,1);
            item.pivot=new Vector2(.5f,1);
            item.anchoredPosition=Vector2.zero;
            var toggle=item.gameObject.AddComponent<Toggle>();
            toggle.targetGraphic=item.GetComponent<Image>();
            var check=Rect(item,"Item Checkmark",-w/2+15,0,14,14,new Color(.1f,.5f,.8f));
            toggle.graphic=check.GetComponent<Image>();
            var itemText=Label(item,"Option",0,0,w-45,35,18,new Color(.07f,.16f,.3f),TextAnchor.MiddleLeft);
            d.itemText=itemText;
            d.template=template;
            var scroll=template.GetComponent<ScrollRect>();
            scroll.viewport=viewport;scroll.content=content;scroll.vertical=true;scroll.horizontal=false;
            template.gameObject.SetActive(false);
            d.ClearOptions();d.AddOptions(new List<string>(options));d.value=selected;d.RefreshShownValue();
            return d;
        }
        private Slider Slider(Transform parent,string title,int min,int max,int value,float x,float y)
        {
            Label(parent,title,x,y+30,260,32,20,Color.white);
            var rt=Rect(parent,title+" Slider",x,y,260,18,new Color(.24f,.45f,.68f));
            var s=rt.gameObject.AddComponent<Slider>();
            s.minValue=min;s.maxValue=max;s.wholeNumbers=true;s.value=value;
            var fill=Rect(rt,"Fill",0,0,260,18,new Color(1f,.78f,.33f));
            fill.GetComponent<Image>().raycastTarget=false;
            fill.anchorMin=new Vector2(0,0);fill.anchorMax=new Vector2(1,1);fill.offsetMin=fill.offsetMax=Vector2.zero;
            s.fillRect=fill;
            var handle=Rect(rt,"Handle",0,0,25,30,Color.white);
            handle.GetComponent<Image>().raycastTarget=false;
            handle.anchorMin=new Vector2(0,.5f);handle.anchorMax=new Vector2(1,.5f);
            handle.offsetMin=new Vector2(0,-15);handle.offsetMax=new Vector2(0,15);
            s.handleRect=handle;
            s.direction=UnityEngine.UI.Slider.Direction.LeftToRight;
            s.targetGraphic=handle.GetComponent<Image>();
            return s;
        }
        private Toggle Toggle(Transform parent,string text,bool selected,float x,float y)
        {
            var rt=Rect(parent,"Toggle",x,y,390,36,Color.clear,false);
            var t=rt.gameObject.AddComponent<Toggle>();
            var box=Rect(rt,"Box",-180,0,28,28,Color.white);
            t.targetGraphic=box.GetComponent<Image>();
            var check=Rect(box,"Check",0,0,18,18,new Color(.2f,.65f,.4f));
            t.graphic=check.GetComponent<Image>();
            Label(rt,text,16,0,330,34,18,Color.white,TextAnchor.MiddleLeft);
            t.isOn=selected;
            return t;
        }
        private void BuildMenu()
        {
            var p=menu.transform;
            Label(p,"🎈 Lufipukkasztó",0,345,850,64,43,Color.white);
            Label(p,"A bombalufi a közeli lufikat is kipukkasztja. Versenyben a legkevesebb pont nyer.",0,290,990,48,20,Color.white);
            testToggle=Toggle(p,"Tesztüzemmód – kattintásjelzés",true,-270,235);
            Label(p,"Csapat neve", -335,185,240,30,21,Color.white);
            teamField=Input(p,"",-35,185,370,42);
            Button(p,"+ Játékos",345,185,205,48,()=>{if(players.Count>=100)return;players.Add(new Player{name="Játékos "+(players.Count+1),color=players.Count%100});RebuildRoster();});
            Label(p,"Játékmód",-320,128,250,34,21,Color.white);
            modeDropdown=Dropdown(p,new[]{"Verseny – legkevesebb találat nyer","Kooperatív – közös pontgyűjtés"},0,-120,125,470,48);
            Label(p,"Időtartam",270,128,170,34,21,Color.white);
            durationDropdown=Dropdown(p,new[]{"1 perc","2 perc","5 perc","10 perc"},0,375,125,180,48);
            sizeSlider=Slider(p,"Lufiméret",50,500,120,-310,34);
            shapeSlider=Slider(p,"Lufi alakja",65,115,90,0,34);
            burstSlider=Slider(p,"Robbanás mérete",25,140,65,310,34);
            sizeValue=Label(p,"120%",-310,-2,130,28,18,new Color(1f,.82f,.42f));
            shapeValue=Label(p,"90%",0,-2,130,28,18,new Color(1f,.82f,.42f));
            burstValue=Label(p,"65%",310,-2,130,28,18,new Color(1f,.82f,.42f));
            sizeSlider.onValueChanged.AddListener(v=>sizeValue.text=v.ToString("0")+"%");
            shapeSlider.onValueChanged.AddListener(v=>shapeValue.text=v.ToString("0")+"%");
            burstSlider.onValueChanged.AddListener(v=>burstValue.text=v.ToString("0")+"%");
            roster=Rect(p,"Roster",0,-160,990,285,new Color(.03f,.12f,.25f,.75f));
            rosterCount=Label(p,"",0,-314,450,30,18,Color.white);
            Button(p,"Játék indítása",0,-358,330,60,StartGame);
            Button(p,"Vissza",-405,-358,165,55,()=>SceneManager.LoadScene("GameSelection"));
        }
        private void RebuildRoster()
        {
            if(roster==null)return;
            foreach(Transform child in new List<Transform>(Children(roster)))Destroy(child.gameObject);
            nameFields.Clear();colorFields.Clear();activeFields.Clear();
            int visible=Mathf.Min(players.Count,5);
            for(int i=0;i<visible;i++)
            {
                var player=players[i];float y=107-i*51;
                var check=Toggle(roster,"",player.active,-445,y);check.GetComponent<RectTransform>().sizeDelta=new Vector2(38,36);
                var input=Input(roster,player.name,-185,y,345,40);
                var select=Dropdown(roster,Colors,player.color,155,y,255,40);
                int index=i;
                Button(roster,"X",415,y,55,40,()=>{if(players.Count>1){players.RemoveAt(index);RebuildRoster();}});
                nameFields.Add(input);colorFields.Add(select);activeFields.Add(check);
            }
            rosterCount.text=players.Count+" csapattag · "+players.FindAll(p=>p.active).Count+" aktív (első 5 szerkeszthető)";
        }
        private void SyncRoster()
        {
            for(int i=0;i<nameFields.Count;i++)
            {
                players[i].name=nameFields[i].text.Trim();
                players[i].color=colorFields[i].value;
                players[i].active=activeFields[i].isOn;
            }
        }
        private void LoadTeam()
        {
            teamName=PlayerPrefs.GetString("WallGames.ActiveTeam","");
            teamField.text=teamName;
            players.Clear();
            // The launcher stores team JSON under its configured folder.
            string folder=PlayerPrefs.GetString("WallGames.TeamsFolder",System.IO.Path.Combine(Application.persistentDataPath,"Teams"));
            if(!string.IsNullOrEmpty(teamName))
            {
                try
                {
                    var path=System.IO.Path.Combine(folder,teamName+".json");
                    if(System.IO.File.Exists(path))
                    {
                        var team=JsonUtility.FromJson<TeamFile>(System.IO.File.ReadAllText(path));
                        if(team!=null && team.players!=null)
                            for(int i=0;i<team.players.Length;i++)
                                players.Add(new Player{name=team.players[i],color=i%100,active=team.activePlayers==null||Array.IndexOf(team.activePlayers,team.players[i])>=0});
                    }
                }
                catch(Exception e){Debug.LogWarning(e.Message);}
            }
            if(players.Count==0)
            {
                players.Add(new Player{name="Játékos 1",color=0});
                players.Add(new Player{name="Játékos 2",color=1});
            }
        }
        [Serializable] private sealed class TeamFile {public string name;public string[] players;public string[] activePlayers;}
        private void LoadSprites()
        {
            foreach(var name in Sprites) sprites[name]=Resources.Load<Sprite>("BalloonPop/"+name);
            sprites["special_bomb"]=Resources.Load<Sprite>("BalloonPop/special_bomb");
            foreach(var name in new[]{"animal_cat","animal_bunny","animal_dog","animal_panda","animal_chick","animal_unicorn","animal_lion"})
                sprites[name]=Resources.Load<Sprite>("BalloonPop/"+name);
        }
        private void BuildHud()
        {
            var p=hud.transform;
            scoreText=Label(p,"", -350,352,780,66,28,Color.white);
            timerText=Label(p,"1:00",400,352,220,66,35,Color.white);
            var pauseButton=Button(p,"Szünet",560,345,150,58,TogglePause);
            pauseLabel=pauseButton.GetComponentInChildren<Text>();
        }
        private void BuildResults()
        {
            var p=results.transform;
            Label(p,"🏆 Eredmény",0,282,960,90,49,Color.white);
            resultText=Label(p,"",0,15,970,470,28,Color.white);
            Button(p,"Új játék",0,-285,300,65,()=>{results.SetActive(false);menu.SetActive(true);});
            Button(p,"Főmenü",-375,-285,200,65,()=>SceneManager.LoadScene("MainMenu"));
        }
        private void StartGame()
        {
            SyncRoster();
            var active=players.FindAll(p=>p.active);
            if(active.Count==0){Debug.LogWarning("Legalább egy aktív játékos kell");return;}
            var colors=new HashSet<int>();
            foreach(var p in active)if(!colors.Add(p.color)){Debug.LogWarning("Minden játékosnak más szín kell");return;}
            players.Clear();players.AddRange(active);
            foreach(var p in players){p.score=0;p.hits=0;}
            coop=modeDropdown.value==1;
            duration=new[]{60f,120f,300f,600f}[durationDropdown.value];
            size=sizeSlider.value/100f;shape=shapeSlider.value/100f;burstSize=burstSlider.value/100f;
            spawnRate=!coop&&players.Count>1?Mathf.Ceil(duration*2.4f/players.Count)*players.Count/duration:2.4f;
            seed=0x5EED1234;remaining=duration;elapsed=0;spawnIndex=0;
            foreach(var b in balloons)if(b.rect!=null)Destroy(b.rect.gameObject);
            if(burstParticles!=null)burstParticles.Clear();
            balloons.Clear();particles.Clear();
            started=true;paused=false;
            if(pauseLabel!=null)pauseLabel.text="Szünet";
            menu.SetActive(false);results.SetActive(false);hud.SetActive(true);
            UpdateHud();
        }
        private float Random01(){seed=unchecked(seed*1664525u+1013904223u);return seed/4294967296f;}
        private void Spawn()
        {
            int index=spawnIndex++;
            int owner=coop||players.Count==1?Mathf.FloorToInt(Random01()*12):players[index%players.Count].color;
            bool bomb=index>6&&Random01()<.075f;
            bool small=Random01()<.35f,fast=Random01()<.38f;
            float radius=(bomb?42:small?25+Random01()*11:43+Random01()*17)*size;
            float speed=(fast?110:65)+Random01()*25;
            float x=85+Random01()*1110;
            var b=new Balloon{owner=owner,bomb=bomb,small=small,fast=fast,r=radius,speed=speed,x=x,y=H+70,
                wobble=Random01()*6.28f,rotation=Random01()*6.28f,spin=(Random01()<.5f?-1:1)*(.35f+Random01()*.65f)};
            var rt=Rect(playfield,"Balloon",0,0,radius*2.45f*playfield.rect.width/W,radius*2.65f*shape*playfield.rect.height/H,Color.white);
            rt.anchorMin=rt.anchorMax=new Vector2(.5f,.5f);
            var img=rt.GetComponent<Image>();
            string sprite=bomb?"special_bomb":Sprites[owner%8];
            if(sprites.TryGetValue(sprite,out var asset)&&asset!=null)img.sprite=asset;
            else img.color=Color.HSVToRGB((owner*.1375f)%1,.8f,1f);
            img.preserveAspect=true;img.raycastTarget=false;
            b.rect=rt;b.image=img;
            balloons.Add(b);
        }
        private void Update()
        {
            var keyboard=Keyboard.current;
            if(keyboard!=null)
            {
                if(keyboard.escapeKey.wasPressedThisFrame){ExitToMenu();return;}
                if(started&&keyboard.spaceKey.wasPressedThisFrame)TogglePause();
            }
            if(!started||paused)return;
            float dt=Mathf.Min(Time.deltaTime,.05f);
            elapsed+=dt;remaining-=dt;
            while(spawnIndex<Mathf.FloorToInt(elapsed*spawnRate))Spawn();
            for(int i=balloons.Count-1;i>=0;i--)
            {
                var b=balloons[i];
                b.y-=b.speed*dt;
                b.rect.anchoredPosition=LogicalToLocal(b.x+Mathf.Sin(elapsed*1.6f+b.wobble)*9,b.y);
                b.rect.localEulerAngles=new Vector3(0,0,Mathf.Sin(elapsed*b.spin+b.rotation)*9.74f);
                if(b.y< -100){Destroy(b.rect.gameObject);balloons.RemoveAt(i);}
            }
            hudRefresh+=dt;
            if(hudRefresh>=.1f){hudRefresh=0;UpdateHud();}
            if(remaining<=0)Finish();
        }
        private void UpdateHud()
        {
            if(scoreText!=null)
            {
                if(coop||players.Count==1)scoreText.text="Közös pont: "+players[0].score+" · "+players[0].hits+" lufi";
                else {var s=new List<string>();foreach(var p in players)s.Add(p.name+": "+p.score);scoreText.text=string.Join("  ·  ",s);}
            }
            int seconds=Mathf.Max(0,Mathf.CeilToInt(remaining));
            if(timerText!=null)timerText.text=(seconds/60)+":"+(seconds%60).ToString("00");
        }
        public void OnPointerDown(PointerEventData eventData)
        {
            if(!started||paused)return;
            if(!RectTransformUtility.ScreenPointToLocalPointInRectangle(playfield,eventData.position,eventData.pressEventCamera,out var local))return;
            float x=(local.x/playfield.rect.width+.5f)*W;
            float y=(.5f-local.y/playfield.rect.height)*H;
            for(int i=balloons.Count-1;i>=0;i--)
            {
                var b=balloons[i];
                float bx=b.x+Mathf.Sin(elapsed*1.6f+b.wobble)*9;
                float dx=(x-bx)*playfield.rect.width/W,dy=(y-b.y)*playfield.rect.height/H;
                float angle=-b.rect.localEulerAngles.z*Mathf.Deg2Rad;
                float sx=dx*Mathf.Cos(angle)-dy*Mathf.Sin(angle);
                float sy=dx*Mathf.Sin(angle)+dy*Mathf.Cos(angle);
                float halfW=b.rect.rect.width*.5f,halfH=b.rect.rect.height*.5f;
                if(Mathf.Abs(sx)>halfW||Mathf.Abs(sy)>halfH)continue;
                // Sprite alpha is tested when the imported texture is readable.
                var sprite=b.image.sprite;
                if(sprite!=null && !SpriteContains(sprite,sx/halfW*.5f+.5f,sy/halfH*.5f+.5f))continue;
                Pop(b);break;
            }
        }
        private void Pop(Balloon b)
        {
            affectedBuffer.Clear();
            if(b.bomb)
                foreach(var other in balloons)
                    if(other!=b&&!other.bomb&&Vector2.Distance(new Vector2(other.x,other.y),new Vector2(b.x,b.y))<240)affectedBuffer.Add(other);
            Burst(b);
            foreach(var other in affectedBuffer)Burst(other);
            UpdateHud();
        }
        private void Burst(Balloon b)
        {
            if(!balloons.Remove(b))return;
            Destroy(b.rect.gameObject);
            if(burstParticles!=null)
            {
                var emit=new ParticleSystem.EmitParams();
                emit.position=LogicalToLocal(b.x,b.y);
                emit.startColor=b.bomb?new Color(1f,.8f,.3f):Color.HSVToRGB((b.owner*.1375f)%1,.8f,1f);
                burstParticles.Emit(emit,Mathf.Max(1,Mathf.RoundToInt(17*burstSize)));
            }
            if(b.bomb)return;
            int value=(b.small?3:1)+(b.fast?2:0);
            var owner=coop||players.Count==1?players[0]:players.Find(p=>p.color==b.owner);
            if(owner!=null){owner.score+=value;owner.hits++;}
        }
        private Vector2 LogicalToLocal(float x,float y)
        {
            return new Vector2((x/W-.5f)*playfield.rect.width,(.5f-y/H)*playfield.rect.height);
        }
        private bool SpriteContains(Sprite sprite,float u,float v)
        {
            if(u<0||u>=1||v<0||v>=1)return false;
            if(!alphaMasks.TryGetValue(sprite,out var mask))
            {
                var rect=sprite.textureRect;
                int width=Mathf.Max(1,Mathf.RoundToInt(rect.width));
                int height=Mathf.Max(1,Mathf.RoundToInt(rect.height));
                mask=new bool[width*height];
                if(sprite.texture.isReadable)
                {
                    var pixels=sprite.texture.GetPixels((int)rect.x,(int)rect.y,width,height);
                    for(int i=0;i<mask.Length;i++)mask[i]=pixels[i].a>.05f;
                }
                else
                {
                    // No per-hit GPU readback; use the ellipse if the texture is not readable.
                    for(int y=0;y<height;y++)for(int x=0;x<width;x++)
                    {
                        float dx=(x+.5f)/width-.5f,dy=(y+.5f)/height-.5f;
                        mask[y*width+x]=dx*dx/.22f+dy*dy/.24f<1;
                    }
                }
                alphaMasks.Add(sprite,mask);
            }
            int w=Mathf.Max(1,Mathf.RoundToInt(sprite.textureRect.width));
            int h=Mathf.Max(1,Mathf.RoundToInt(sprite.textureRect.height));
            return mask[Mathf.Min(h-1,(int)(v*h))*w+Mathf.Min(w-1,(int)(u*w))];
        }
        private void TogglePause()
        {
            if(!started)return;
            paused=!paused;
            if(pauseLabel!=null)pauseLabel.text=paused?"Folytatás":"Szünet";
        }
        private void ExitToMenu()
        {
            started=false;paused=false;
            SceneManager.LoadScene("MainMenu");
        }
        private void BuildBurstParticles()
        {
            var go=new GameObject("Native Burst Particles");
            go.transform.SetParent(playfield,false);
            var rt=go.AddComponent<RectTransform>();
            rt.anchorMin=rt.anchorMax=new Vector2(.5f,.5f);
            rt.anchoredPosition=Vector2.zero;
            burstParticles=go.AddComponent<ParticleSystem>();
            var main=burstParticles.main;
            main.playOnAwake=false;
            main.simulationSpace=ParticleSystemSimulationSpace.Local;
            main.startLifetime=new ParticleSystem.MinMaxCurve(.25f,.6f);
            main.startSpeed=new ParticleSystem.MinMaxCurve(60,200);
            main.startSize=new ParticleSystem.MinMaxCurve(5,12);
            main.maxParticles=1500;
            var emission=burstParticles.emission;emission.enabled=false;
            var shapeModule=burstParticles.shape;shapeModule.enabled=true;shapeModule.shapeType=ParticleSystemShapeType.Circle;shapeModule.radius=2;
            var renderer=go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode=ParticleSystemRenderMode.Billboard;
            var shader=Shader.Find("Sprites/Default");
            if(shader!=null)renderer.sharedMaterial=new Material(shader);
            burstParticles.Play();
        }
        private void Finish()
        {
            started=false;hud.SetActive(false);results.SetActive(true);
            var sorted=new List<Player>(players);
            sorted.Sort((a,b)=>coop||players.Count==1?b.score.CompareTo(a.score):a.score.CompareTo(b.score));
            var lines=new List<string>();
            lines.Add(coop?"🎉 Közös eredmény":players.Count==1?"🏆 Eredmény":"🏆 Végeredmény – a legkevesebb pont nyer!");
            for(int i=0;i<sorted.Count;i++)lines.Add((i+1)+". "+sorted[i].name+" — "+sorted[i].score+" pont");
            resultText.text=string.Join("\n",lines);
        }
    }

    // Attach to the playfield Image so Unity's Input System UI module routes clicks here.
    public sealed class BalloonHitTarget : MonoBehaviour, IPointerDownHandler
    {
        public BalloonPopGame game;
        public void OnPointerDown(PointerEventData data) { if(game!=null)game.OnPointerDown(data); }
    }
}

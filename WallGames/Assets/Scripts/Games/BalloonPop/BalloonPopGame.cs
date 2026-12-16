using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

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
            bg.anchorMin=Vector2.zero;bg.anchorMax=Vector2.one;bg.offsetMin=Vector2.zero;bg.offsetMax=Vector2.zero;
            // Use an overlay that catches pointer events, but not balloon image events.
            var trigger=bg.gameObject.AddComponent<BalloonHitTarget>();
            trigger.game=this;
            menu=Rect(root,"Balloon Menu",0,0,1100,790,new Color(.07f,.16f,.31f,.97f)).gameObject;
            results=Rect(root,"Results",0,0,1100,720,new Color(.07f,.16f,.31f,.97f)).gameObject;
            hud=Rect(root,"HUD",0,0,1500,800,Color.clear,false).gameObject;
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
            fill.anchorMin=new Vector2(0,0);fill.anchorMax=new Vector2(1,1);fill.offsetMin=fill.offsetMax=Vector2.zero;
            s.fillRect=fill;
            var handle=Rect(rt,"Handle",0,0,25,30,Color.white);
            s.handleRect=handle;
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
            sizeSlider=Slider(p,"Lufiméret: 120%",50,500,120,-310,34);
            shapeSlider=Slider(p,"Lufi alakja: 90%",65,115,90,0,34);
            burstSlider=Slider(p,"Robbanás mérete: 65%",25,140,65,310,34);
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
            Button(p,"Szünet",630,352,170,58,()=>{paused=!paused;});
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
            foreach(var p in particles)if(p.rect!=null)Destroy(p.rect.gameObject);
            balloons.Clear();particles.Clear();
            started=true;paused=false;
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
            var rt=Rect(playfield,"Balloon",0,0,radius*2.45f,radius*2.65f*shape,Color.white);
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
            if(!started||paused)return;
            float dt=Mathf.Min(Time.deltaTime,.05f);
            elapsed+=dt;remaining-=dt;
            while(spawnIndex<Mathf.FloorToInt(elapsed*spawnRate))Spawn();
            for(int i=balloons.Count-1;i>=0;i--)
            {
                var b=balloons[i];
                b.y-=b.speed*dt;
                b.rect.anchoredPosition=new Vector2(b.x+Mathf.Sin(elapsed*1.6f+b.wobble)*9,H*.5f-b.y);
                b.rect.localEulerAngles=new Vector3(0,0,Mathf.Sin(elapsed*b.spin+b.rotation)*9.74f);
                if(b.y< -100){Destroy(b.rect.gameObject);balloons.RemoveAt(i);}
            }
            for(int i=particles.Count-1;i>=0;i--)
            {
                var p=particles[i];p.life-=dt;
                if(p.life<=0){Destroy(p.rect.gameObject);particles.RemoveAt(i);continue;}
                p.rect.anchoredPosition+=(Vector2)p.velocity*dt;
                p.velocity.y-=280*dt;
            }
            UpdateHud();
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
            float x=local.x+W*.5f,y=H*.5f-local.y;
            for(int i=balloons.Count-1;i>=0;i--)
            {
                var b=balloons[i];
                float bx=b.x+Mathf.Sin(elapsed*1.6f+b.wobble)*9;
                float dx=x-bx,dy=y-b.y;
                float angle=-b.rect.localEulerAngles.z*Mathf.Deg2Rad;
                float sx=dx*Mathf.Cos(angle)-dy*Mathf.Sin(angle);
                float sy=dx*Mathf.Sin(angle)+dy*Mathf.Cos(angle);
                float halfW=b.rect.sizeDelta.x*.5f,halfH=b.rect.sizeDelta.y*.5f;
                if(Mathf.Abs(sx)>halfW||Mathf.Abs(sy)>halfH)continue;
                // Sprite alpha is tested when the imported texture is readable.
                var sprite=b.image.sprite;
                if(sprite!=null && sprite.texture.isReadable)
                {
                    var rect=sprite.textureRect;
                    int tx=Mathf.Clamp(Mathf.FloorToInt(rect.x+(sx/halfW*.5f+.5f)*rect.width),0,sprite.texture.width-1);
                    int ty=Mathf.Clamp(Mathf.FloorToInt(rect.y+(-sy/halfH*.5f+.5f)*rect.height),0,sprite.texture.height-1);
                    if(sprite.texture.GetPixel(tx,ty).a<=.01f)continue;
                }
                Pop(b);break;
            }
        }
        private void Pop(Balloon b)
        {
            var affected=new List<Balloon>();
            if(b.bomb)
                foreach(var other in balloons)
                    if(other!=b&&!other.bomb&&Vector2.Distance(new Vector2(other.x,other.y),new Vector2(b.x,b.y))<240)affected.Add(other);
            Burst(b);
            foreach(var other in affected)Burst(other);
            UpdateHud();
        }
        private void Burst(Balloon b)
        {
            if(!balloons.Remove(b))return;
            Destroy(b.rect.gameObject);
            for(int j=0;j<Mathf.RoundToInt(17*burstSize);j++)
            {
                float a=Random01()*Mathf.PI*2,v=(60+Random01()*155)*burstSize;
                var rt=Rect(playfield,"Particle",b.x-W*.5f,H*.5f-b.y,9,9,
                    b.bomb?new Color(1f,.8f,.3f):Color.HSVToRGB((b.owner*.1375f)%1,.8f,1f));
                rt.GetComponent<Image>().raycastTarget=false;
                particles.Add(new Particle{rect=rt,velocity=new Vector2(Mathf.Cos(a)*v,Mathf.Sin(a)*v),life=(.25f+Random01()*.38f)*burstSize});
            }
            if(b.bomb)return;
            int value=(b.small?3:1)+(b.fast?2:0);
            var owner=coop||players.Count==1?players[0]:players.Find(p=>p.color==b.owner);
            if(owner!=null){owner.score+=value;owner.hits++;}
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

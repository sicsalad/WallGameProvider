using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using WallGames.Launcher;

namespace WallGames.EditorTools
{
    internal static class LauncherSceneMigration
    {
        private const string SceneRoot = "Assets/Scenes/Launcher";
        private const string GameRoot = "Assets/Scenes/Games";
        private const string ArtRoot = "Assets/Art/UI";
        private static readonly Color Navy = new Color(.035f,.055f,.16f);
        private static readonly Color Panel = new Color(.075f,.13f,.29f,.95f);
        private static readonly Color Cyan = new Color(.04f,.73f,.98f);
        private static readonly Color Magenta = new Color(.88f,.16f,.74f);
        private static readonly Color Gold = new Color(1f,.74f,.17f);
        private static Font font;
        private static RectTransform canvas;

        public static void Apply()
        {
            Directory.CreateDirectory(SceneRoot);
            Directory.CreateDirectory(GameRoot + "/BalloonPop");
            Directory.CreateDirectory(ArtRoot);
            GenerateBackground();
            AssetDatabase.Refresh();
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            Create("MainMenu", SceneRoot + "/MainMenu.unity", Main);
            Create("Settings", SceneRoot + "/Settings.unity", Settings);
            Create("TeamSelection", SceneRoot + "/TeamSelection.unity", Teams);
            Create("TeamEditor", SceneRoot + "/TeamEditor.unity", Players);
            Create("GameSelection", GameRoot + "/GameSelection.unity", Games);
            Create("BalloonMenu", GameRoot + "/BalloonPop/BalloonMenu.unity", Balloon);
            // Preserve SampleScene and any other existing build scenes.
            var list = new List<EditorBuildSettingsScene>();
            foreach (var p in new [] { SceneRoot + "/MainMenu.unity", SceneRoot + "/Settings.unity",
                SceneRoot + "/TeamSelection.unity", SceneRoot + "/TeamEditor.unity",
                GameRoot + "/GameSelection.unity", GameRoot + "/BalloonPop/BalloonMenu.unity" })
                list.Add(new EditorBuildSettingsScene(p, true));
            foreach (var existing in EditorBuildSettings.scenes)
            {
                bool duplicate = list.Exists(s => s.path == existing.path);
                if (!duplicate) list.Add(existing);
            }
            EditorBuildSettings.scenes = list.ToArray();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }


        // Repairs existing generated scenes without recreating or overwriting their UI.
        public static void RepairInputAndCamera()
        {
            var paths = new [] {
                SceneRoot + "/MainMenu.unity", SceneRoot + "/Settings.unity",
                SceneRoot + "/TeamSelection.unity", SceneRoot + "/TeamEditor.unity",
                GameRoot + "/GameSelection.unity", GameRoot + "/BalloonPop/BalloonMenu.unity"
            };
            var previous = SceneManager.GetActiveScene().path;
            foreach (var path in paths)
            {
                if (!File.Exists(path)) throw new FileNotFoundException("Missing launcher scene", path);
                var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                var eventSystem = UnityEngine.Object.FindFirstObjectByType<EventSystem>();
                if (eventSystem == null)
                    eventSystem = new GameObject("EventSystem", typeof(EventSystem)).GetComponent<EventSystem>();
                foreach (var old in eventSystem.GetComponents<StandaloneInputModule>())
                    UnityEngine.Object.DestroyImmediate(old);
                if (eventSystem.GetComponent<InputSystemUIInputModule>() == null)
                    eventSystem.gameObject.AddComponent<InputSystemUIInputModule>();
                if (UnityEngine.Object.FindFirstObjectByType<Camera>() == null)
                    AddCamera();
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
            if (!string.IsNullOrEmpty(previous) && File.Exists(previous))
                EditorSceneManager.OpenScene(previous, OpenSceneMode.Single);
        }

        private static void AddCamera()
        {
            var cameraObject = new GameObject("Main Camera", typeof(Camera));
            cameraObject.tag = "MainCamera";
            cameraObject.transform.position = new Vector3(0, 0, -10);
            var camera = cameraObject.GetComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Navy;
            camera.orthographic = true;
        }


        // Versioned visual upgrade: works on saved, user-editable scenes.
        public static void ApplyVisualDesign()
        {
            GenerateVisualAssets();
            AssetDatabase.Refresh();
            var scenes = new [] {
                SceneRoot + "/MainMenu.unity", SceneRoot + "/Settings.unity",
                SceneRoot + "/TeamSelection.unity", SceneRoot + "/TeamEditor.unity",
                GameRoot + "/GameSelection.unity", GameRoot + "/BalloonPop/BalloonMenu.unity"
            };
            var previous = SceneManager.GetActiveScene().path;
            foreach (var path in scenes)
            {
                if (!File.Exists(path)) throw new FileNotFoundException("Missing scene", path);
                var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                foreach (var image in UnityEngine.Object.FindObjectsByType<Image>(FindObjectsSortMode.None))
                {
                    if (image.gameObject.name == "Background")
                    {
                        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(ArtRoot + "/neon-background.png");
                        if (tex != null) image.sprite = Sprite.Create(tex,new Rect(0,0,tex.width,tex.height),new Vector2(.5f,.5f));
                        image.color = Color.white;
                        image.raycastTarget = false;
                    }
                    else if (image.gameObject.name.EndsWith("Card",StringComparison.Ordinal) ||
                             image.gameObject.name.EndsWith("panel",StringComparison.OrdinalIgnoreCase))
                    {
                        image.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(ArtRoot + "/neon-panel.png");
                        image.type = Image.Type.Sliced;
                        image.color = new Color(.84f,.95f,1f,.96f);
                    }
                    else if (image.GetComponent<Button>() != null)
                    {
                        var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(ArtRoot + "/neon-button.png");
                        if (sprite != null) { image.sprite = sprite; image.type = Image.Type.Sliced; }
                        image.color = Color.white;
                    }
                }
                foreach (var text in UnityEngine.Object.FindObjectsByType<Text>(FindObjectsSortMode.None))
                {
                    if (text.gameObject.name == "Logo")
                    {
                        text.color = new Color(1f,.77f,.23f);
                        text.fontStyle = FontStyle.Bold;
                        text.fontSize = 91;
                        text.resizeTextMaxSize = 91;
                    }
                    else if (text.gameObject.name == "Heading" || text.gameObject.name == "GamesHeading" ||
                             text.gameObject.name == "TeamLabel")
                        text.fontStyle = FontStyle.Bold;
                }
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
            if (!string.IsNullOrEmpty(previous) && File.Exists(previous))
                EditorSceneManager.OpenScene(previous, OpenSceneMode.Single);
        }

        private static void GenerateVisualAssets()
        {
            Directory.CreateDirectory(ArtRoot);
            var bgPath = ArtRoot + "/neon-background.png";
            if (!File.Exists(bgPath))
            {
                const int w=1280,h=720;
                var tex=new Texture2D(w,h,TextureFormat.RGBA32,false);
                var pixels=new Color[w*h];
                for(int y=0;y<h;y++)
                for(int x=0;x<w;x++)
                {
                    float u=(float)x/w,v=(float)y/h;
                    float left=Mathf.Exp(-Mathf.Pow((u-.04f)/.22f,2));
                    float right=Mathf.Exp(-Mathf.Pow((u-.96f)/.23f,2));
                    float top=Mathf.Exp(-Mathf.Pow((v-.93f)/.17f,2));
                    float floor=Mathf.Exp(-Mathf.Pow((v-.06f)/.19f,2));
                    float beam=Mathf.Pow(Mathf.Max(0,Mathf.Sin(u*34+v*5)),18)*floor;
                    float sparkle=Mathf.Pow(Mathf.Max(0,Mathf.Sin(u*157+v*73)*Mathf.Sin(u*71-v*111)),70)*.45f;
                    pixels[y*w+x]=new Color(
                        .018f+.25f*right*top+.12f*left*floor+.14f*beam+sparkle,
                        .025f+.2f*left*top+.09f*right*floor+.11f*beam+sparkle,
                        .13f+.32f*right*top+.32f*left*top+.2f*floor+.18f*beam+sparkle,1f);
                }
                tex.SetPixels(pixels);tex.Apply();
                File.WriteAllBytes(bgPath,tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex);
            }
            WriteNineSlice(ArtRoot + "/neon-panel.png",false);
            WriteNineSlice(ArtRoot + "/neon-button.png",true);
            AssetDatabase.Refresh();
            foreach(var path in new[]{ArtRoot+"/neon-panel.png",ArtRoot+"/neon-button.png"})
            {
                var importer=AssetImporter.GetAtPath(path) as TextureImporter;
                if(importer==null) continue;
                importer.textureType=TextureImporterType.Sprite;
                importer.spriteImportMode=SpriteImportMode.Single;
                importer.spriteBorder=new Vector4(30,30,30,30);
                importer.alphaIsTransparency=true;
                importer.SaveAndReimport();
            }
        }

        private static void WriteNineSlice(string path,bool button)
        {
            if(File.Exists(path)) return;
            const int s=128;
            var tex=new Texture2D(s,s,TextureFormat.RGBA32,false);
            var pixels=new Color[s*s];
            for(int y=0;y<s;y++)
            for(int x=0;x<s;x++)
            {
                float dx=Mathf.Max(Mathf.Abs(x-63.5f)-48f,0f);
                float dy=Mathf.Max(Mathf.Abs(y-63.5f)-48f,0f);
                float distance=Mathf.Sqrt(dx*dx+dy*dy);
                float edge=Mathf.Max(0f,1f-Mathf.Abs(distance-11f)/3.2f);
                float glow=Mathf.Max(0f,1f-Mathf.Abs(distance-11f)/16f);
                float interior=distance<11f?1f:0f;
                var baseColor=button?new Color(.12f,.25f,.62f,.95f):new Color(.035f,.09f,.25f,.94f);
                var border=button?new Color(.22f,.83f,1f):new Color(.13f,.72f,1f);
                var c=Color.Lerp(baseColor,border,edge*.88f+glow*.24f);
                c.a=Mathf.Clamp01(interior*baseColor.a+edge*.9f+glow*.25f);
                pixels[y*s+x]=c;
            }
            tex.SetPixels(pixels);tex.Apply();
            File.WriteAllBytes(path,tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
        }

        private static void Create(string name, string path, Action content)
        {
            // Existing scenes are user-editable. Never overwrite them on a rerun.
            if (File.Exists(path)) return;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var root = new GameObject("ScreenController");
            root.AddComponent<LauncherScreen>();
            var eventSystem = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            AddCamera();
            var go = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var c = go.GetComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1600, 900);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = .5f;
            canvas = go.GetComponent<RectTransform>();
            // Keep the controller as a parent so it finds the serialized buttons and labels.
            go.transform.SetParent(root.transform, false);
            content();
            EditorSceneManager.SaveScene(scene, path);
        }

        private static RectTransform Rect(Transform parent, string name, float x, float y, float w, float h, Color color, bool graphic = true)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(.5f,.5f);
            rt.sizeDelta = new Vector2(w,h);
            rt.anchoredPosition = new Vector2(x,y);
            if (graphic) go.AddComponent<Image>().color = color;
            return rt;
        }

        private static void Text(string id, string value, float x, float y, float w, float h, int size, Color color, TextAnchor align = TextAnchor.MiddleCenter)
        {
            var rt = Rect(canvas,id,x,y,w,h,Color.clear,false);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = font;
            t.text = value;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = Math.Max(14,size-7);
            t.resizeTextMaxSize = size;
            t.raycastTarget = false;
        }
        private static void Button(string id, string label, float x, float y, float w, float h, Color color, int size = 27)
        {
            var rt = Rect(canvas,id,x,y,w,h,color);
            var b = rt.gameObject.AddComponent<Button>();
            var cb = b.colors;
            cb.highlightedColor = Color.Lerp(color,Color.white,.2f);
            cb.pressedColor = Color.Lerp(color,Color.black,.2f);
            b.colors = cb;
            var labelRt = Rect(rt,"Caption",0,0,w-16,h-8,Color.clear,false);
            var text = labelRt.gameObject.AddComponent<Text>();
            text.font=font; text.text=label; text.fontSize=size; text.color=Color.white; text.alignment=TextAnchor.MiddleCenter;
            text.resizeTextForBestFit=true; text.resizeTextMinSize=17; text.resizeTextMaxSize=size;
            text.raycastTarget=false;
        }
        private static void Input(string id, string value, float x, float y, float w, float h)
        {
            var rt = Rect(canvas,id,x,y,w,h,new Color(.035f,.08f,.18f));
            var input = rt.gameObject.AddComponent<InputField>();
            var textRt = Rect(rt,"Value",0,0,w-35,h-10,Color.clear,false);
            var t = textRt.gameObject.AddComponent<Text>();
            t.font=font; t.fontSize=26; t.color=Color.white; t.alignment=TextAnchor.MiddleLeft;
            input.textComponent=t; input.text=value;
        }
        private static void Base(string title, string subtitle)
        {
            var bg = Rect(canvas,"Background",0,0,1600,900,Navy);
            var image = bg.GetComponent<Image>();
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(ArtRoot + "/launcher-background.png");
            if (texture != null)
            {
                var sprite = Sprite.Create(texture,new Rect(0,0,texture.width,texture.height),new Vector2(.5f,.5f));
                image.sprite = sprite;
            }
            Text("Logo","WallGames",0,354,1050,100,84,Gold);
            Text("Heading",title,0,256,1300,74,45,Color.white);
            Text("Subtitle",subtitle,0,202,1200,48,23,new Color(.75f,.89f,1f));
        }
        private static void Back(string target="MainMenu") => Button("go:"+target,"Vissza",-635,-364,230,70,Panel);
        private static void Main()
        {
            Base("JÁTÉKOK ÉS CSAPATOK","Válassz játékot és állítsd be a csapatodat!");
            Rect(canvas,"TeamCard",-480,-50,510,490,Panel);
            Text("TeamLabel","AKTÍV CSAPAT",-480,125,470,55,33,Color.white);
            Text("ActiveTeam","Nincs aktív csapat",-480,35,460,74,34,Cyan);
            Text("PlayerCount","0 játékos • 0 aktív",-480,-30,450,46,25,Color.white);
            Button("go:TeamSelection","Csapat beállítás",-480,-160,410,76,new Color(.16f,.4f,.68f));
            Button("go:Settings","Beállítások",-480,-337,500,83,new Color(.2f,.26f,.48f),32);
            Rect(canvas,"GamesCard",295,-105,940,595,Panel);
            Text("GamesHeading","JÁTÉKOK",295,148,850,66,42,Color.white);
            Button("go:BalloonMenu","🎈  Lufipukkasztó",70,22,420,150,new Color(.51f,.18f,.61f),30);
            Button("go:GameSelection","Buborékpukkasztó",520,22,420,150,new Color(.07f,.42f,.61f),29);
            Button("go:GameSelection","Gyümölcsszeletelő",70,-166,420,150,new Color(.66f,.31f,.16f),28);
            Button("go:GameSelection","Vakondos játék",520,-166,420,150,new Color(.26f,.44f,.24f),29);
            Button("go:GameSelection","További játékok",295,-335,440,64,new Color(.39f,.21f,.54f));
        }
        private static void Settings()
        {
            Base("BEÁLLÍTÁSOK","Csapatadatok tárolása");
            Rect(canvas,"SettingsCard",0,-70,1160,455,Panel);
            Text("FolderLabel","Csapatleírások mappája",0,92,1000,58,33,Color.white);
            Input("FolderInput","",0,0,1020,68);
            Button("save-folder","Mappa mentése",0,-114,410,78,new Color(.1f,.43f,.58f));
            Text("Status","A mappa útvonala a következő indításkor is megmarad.",0,-217,1000,42,21,Cyan);
            Back();
        }
        private static void Teams()
        {
            Base("CSAPATVÁLASZTÁS","Adj meg egy csapatnevet, vagy nyisd meg a korábbit!");
            Rect(canvas,"TeamsCard",0,-65,1140,460,Panel);
            Text("TeamHint","Csapat neve",0,95,940,58,32,Color.white);
            Input("TeamInput","",0,12,930,66);
            Button("select-team","Csapat megnyitása / létrehozása",0,-98,770,80,new Color(.12f,.45f,.64f));
            Text("Status","",0,-215,1000,50,24,Cyan);
            Back();
        }
        private static void Players()
        {
            Base("CSAPATSZERKESZTŐ","Játékosok hozzáadása és aktív állapotának kezelése");
            Rect(canvas,"PlayersCard",0,-72,1160,505,Panel);
            Text("TeamTitle","Csapat",0,133,980,60,35,Cyan);
            Text("PlayerList","Még nincs játékos.",0,-4,940,230,30,Color.white);
            Input("PlayerInput","",0,-176,830,62);
            Button("add-player","Játékos hozzáadása",-240,-277,450,68,new Color(.13f,.43f,.59f),23);
            Button("toggle-player","Aktív / inaktív",240,-277,450,68,new Color(.38f,.26f,.59f),23);
            Text("Status","A játékos nevét írd be az alsó mezőbe.",0,-354,800,38,19,Cyan);
            Back("TeamSelection");
        }
        private static void Games()
        {
            Base("JÁTÉKOK","A játékok külön modulokban készülnek el.");
            Rect(canvas,"GamesCard",0,-70,1170,500,Panel);
            Button("go:BalloonMenu","Lufipukkasztó",0,88,850,95,new Color(.47f,.17f,.61f),37);
            Text("ComingSoon","Buborékpukkasztó  •  Gyümölcsszeletelő  •  Vakondos játék",0,-72,1060,90,27,Color.white);
            Text("Status","A további Unity játékok később készülnek el.",0,-200,960,56,24,Cyan);
            Back();
        }
        private static void Balloon()
        {
            Base("LUFIPUKKASZTÓ","Készülj fel a színes lufik kipukkasztására!");
            Rect(canvas,"BalloonCard",0,-62,1140,510,new Color(.19f,.09f,.35f,.97f));
            Text("Balloons","●       ●       ●",0,82,1020,170,114,new Color(1f,.34f,.69f));
            Text("BalloonTitle","Pukkaszd ki a lufikat!",0,-70,990,78,43,Color.white);
            Text("Status","A játékmenet a következő fejlesztésben érkezik.",0,-164,960,62,27,Cyan);
            Back("GameSelection");
        }
        private static void GenerateBackground()
        {
            var path = ArtRoot + "/launcher-background.png";
            if (File.Exists(path)) return;
            const int w=1024, h=576;
            var tex = new Texture2D(w,h,TextureFormat.RGBA32,false);
            var pixels = new Color[w*h];
            for (int y=0;y<h;y++)
            for (int x=0;x<w;x++)
            {
                float u=(float)x/w, v=(float)y/h;
                float left=Mathf.Exp(-Mathf.Pow((u-.03f)/.22f,2));
                float right=Mathf.Exp(-Mathf.Pow((u-.97f)/.22f,2));
                float halo=Mathf.Exp(-Mathf.Pow((v-.52f)/.4f,2));
                pixels[y*w+x]=new Color(.025f+.03f*v+.01f*left,
                    .04f+.13f*left*halo+.025f*v,
                    .14f+.2f*right*halo+.05f*v,1f);
            }
            tex.SetPixels(pixels); tex.Apply();
            File.WriteAllBytes(path,tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
        }
    }
}

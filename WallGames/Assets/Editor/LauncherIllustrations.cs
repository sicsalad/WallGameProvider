using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace WallGames.EditorTools
{
    // All art remains real PNG assets; scenes keep editable Unity UI controls.
    internal static class LauncherIllustrations
    {
        private const string Art = "Assets/Art/Games";
        private const string Ui = "Assets/Art/UI";
        private static readonly string[] Scenes = {
            "Assets/Scenes/Launcher/MainMenu.unity",
            "Assets/Scenes/Launcher/Settings.unity",
            "Assets/Scenes/Launcher/TeamSelection.unity",
            "Assets/Scenes/Launcher/TeamEditor.unity",
            "Assets/Scenes/Games/GameSelection.unity",
            "Assets/Scenes/Games/BalloonPop/BalloonMenu.unity"
        };

        public static void Apply()
        {
            Directory.CreateDirectory(Art);
            Directory.CreateDirectory(Ui);
            CreateTile("balloons", 0);
            CreateTile("bubbles", 1);
            CreateTile("fruits", 2);
            CreateTile("mole", 3);
            CreateTile("balloon-hero", 0);
            CreateLogo();
            AssetDatabase.Refresh();
            foreach (var name in new [] { "balloons", "bubbles", "fruits", "mole", "balloon-hero" })
                ConfigureSprite(Art + "/" + name + ".png");
            ConfigureSprite(Ui + "/wallgames-logo.png");

            var previous = SceneManager.GetActiveScene().path;
            foreach (var path in Scenes)
            {
                if (!File.Exists(path)) throw new FileNotFoundException("Missing launcher scene", path);
                var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                foreach (var image in UnityEngine.Object.FindObjectsByType<Image>(FindObjectsSortMode.None))
                {
                    if (image.GetComponent<Button>() == null) continue;
                    var name = image.gameObject.name;
                    string spriteName = null;
                    if (name.StartsWith("go:BalloonMenu")) spriteName = "balloons";
                    else if (name.StartsWith("go:GameSelection") && name.Contains("Bubor")) spriteName = "bubbles";
                    // Multiple buttons share the same destination; resolve by their displayed caption.
                    var caption = image.GetComponentInChildren<Text>(true);
                    var title = caption == null ? "" : caption.text;
                    if (title.Contains("Lufipukkasztó")) spriteName = "balloons";
                    else if (title.Contains("Buborékpukkasztó")) spriteName = "bubbles";
                    else if (title.Contains("Gyümölcsszeletelő")) spriteName = "fruits";
                    else if (title.Contains("Vakondos")) spriteName = "mole";
                    if (spriteName == null) continue;
                    var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(Art + "/" + spriteName + ".png");
                    if (sprite == null) continue;
                    image.sprite = sprite;
                    image.type = Image.Type.Simple;
                    image.preserveAspect = false;
                    image.color = Color.white;
                    if (caption != null)
                    {
                        caption.fontStyle = FontStyle.Bold;
                        caption.color = Color.white;
                        caption.alignment = TextAnchor.LowerCenter;
                        caption.resizeTextForBestFit = true;
                        caption.resizeTextMaxSize = 34;
                        var shadow = caption.GetComponent<Shadow>() ?? caption.gameObject.AddComponent<Shadow>();
                        shadow.effectColor = new Color(0,0,0,.98f);
                        shadow.effectDistance = new Vector2(2,-3);
                        var outline = caption.GetComponent<Outline>() ?? caption.gameObject.AddComponent<Outline>();
                        outline.effectColor = new Color(.02f,.02f,.12f,.96f);
                        outline.effectDistance = new Vector2(2,-2);
                        // Dark label plate is non-interactive and stays behind the text.
                        var parent = caption.transform.parent;
                        var existing = parent.Find("CaptionPlate");
                        if (existing == null)
                        {
                            var plate = new GameObject("CaptionPlate",typeof(RectTransform),typeof(Image));
                            plate.transform.SetParent(parent,false);
                            plate.transform.SetSiblingIndex(caption.transform.GetSiblingIndex());
                            var rt=plate.GetComponent<RectTransform>();
                            rt.anchorMin=new Vector2(0,0);
                            rt.anchorMax=new Vector2(1,.34f);
                            rt.offsetMin=new Vector2(12,7);
                            rt.offsetMax=new Vector2(-12,0);
                            var plateImage=plate.GetComponent<Image>();
                            plateImage.color=new Color(.01f,.025f,.12f,.83f);
                            plateImage.raycastTarget=false;
                        }
                    }
                }
                var logoText = GameObject.Find("Logo");
                if (logoText != null)
                {
                    // Logo art is separate from the live navigation and can be swapped in Inspector.
                    var logo = GameObject.Find("WallGamesLogoArt");
                    if (logo == null)
                    {
                        var go = new GameObject("WallGamesLogoArt",typeof(RectTransform),typeof(Image));
                        go.transform.SetParent(logoText.transform.parent,false);
                        var rt=go.GetComponent<RectTransform>();
                        rt.anchorMin=rt.anchorMax=new Vector2(.5f,.5f);
                        rt.sizeDelta=new Vector2(700,130);
                        rt.anchoredPosition=new Vector2(0,348);
                        var image=go.GetComponent<Image>();
                        image.sprite=AssetDatabase.LoadAssetAtPath<Sprite>(Ui+"/wallgames-logo.png");
                        image.preserveAspect=true;
                        image.raycastTarget=false;
                    }
                    logoText.SetActive(true);
                    var logoLabel = logoText.GetComponent<Text>();
                    if (logoLabel != null) { logoLabel.fontStyle = FontStyle.Bold; logoLabel.color = new Color(1f,.77f,.23f); }
                    var backdrop = GameObject.Find("WallGamesLogoArt");
                    if (backdrop != null) backdrop.transform.SetSiblingIndex(Mathf.Max(0,logoText.transform.GetSiblingIndex()));
                }
                if (scene.name == "MainMenu")
                    AddAvatars();
                if (scene.name == "BalloonMenu")
                    AddBalloonHero();
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
            if (!string.IsNullOrEmpty(previous) && File.Exists(previous))
                EditorSceneManager.OpenScene(previous, OpenSceneMode.Single);
        }

        private static void AddAvatars()
        {
            var card=GameObject.Find("TeamCard");
            if (card == null || card.transform.Find("AvatarRow") != null) return;
            var row=new GameObject("AvatarRow",typeof(RectTransform));
            row.transform.SetParent(card.transform,false);
            var rt=row.GetComponent<RectTransform>();
            rt.anchorMin=rt.anchorMax=new Vector2(.5f,.5f);
            rt.sizeDelta=new Vector2(400,70);
            rt.anchoredPosition=new Vector2(0,-95);
            var colors=new [] {
                new Color(.14f,.8f,1f),new Color(1f,.45f,.68f),
                new Color(1f,.7f,.18f),new Color(.35f,.88f,.52f),
                new Color(.7f,.47f,1f)
            };
            for(int i=0;i<5;i++)
            {
                var go=new GameObject("Avatar "+(i+1),typeof(RectTransform),typeof(Image));
                go.transform.SetParent(row.transform,false);
                var child=go.GetComponent<RectTransform>();
                child.anchorMin=child.anchorMax=new Vector2(.5f,.5f);
                child.sizeDelta=new Vector2(59,59);
                child.anchoredPosition=new Vector2((i-2)*75,0);
                var image=go.GetComponent<Image>();
                image.sprite=AssetDatabase.LoadAssetAtPath<Sprite>(Art+"/bubbles.png");
                image.color=colors[i];
                image.raycastTarget=false;
            }
        }

        private static void AddBalloonHero()
        {
            var card=GameObject.Find("BalloonCard");
            if(card==null || card.transform.Find("BalloonHeroArt")!=null)return;
            var go=new GameObject("BalloonHeroArt",typeof(RectTransform),typeof(Image));
            go.transform.SetParent(card.transform,false);
            var rt=go.GetComponent<RectTransform>();
            rt.anchorMin=rt.anchorMax=new Vector2(.5f,.5f);
            rt.sizeDelta=new Vector2(800,200);
            rt.anchoredPosition=new Vector2(0,95);
            var image=go.GetComponent<Image>();
            image.sprite=AssetDatabase.LoadAssetAtPath<Sprite>(Art+"/balloon-hero.png");
            image.raycastTarget=false;
            // Keep existing heading and navigation readable on top.
            go.transform.SetAsFirstSibling();
        }

        private static void ConfigureSprite(string path)
        {
            var importer=AssetImporter.GetAtPath(path) as TextureImporter;
            if(importer==null) return;
            importer.textureType=TextureImporterType.Sprite;
            importer.spriteImportMode=SpriteImportMode.Single;
            importer.alphaIsTransparency=true;
            importer.mipmapEnabled=false;
            importer.SaveAndReimport();
        }

        private static void CreateLogo()
        {
            string path=Ui+"/wallgames-logo.png";
            if(File.Exists(path)) return;
            const int w=800,h=160;
            var tex=new Texture2D(w,h,TextureFormat.RGBA32,false);
            var pixels=new Color[w*h];
            for(int y=0;y<h;y++)
            for(int x=0;x<w;x++)
            {
                float u=(float)x/w,v=(float)y/h;
                float sparkle=Mathf.Pow(Mathf.Max(0,Mathf.Sin(x*.097f+y*.141f)*Mathf.Sin(x*.041f-y*.087f)),32);
                float glow=Mathf.Exp(-Mathf.Pow((v-.48f)/.34f,2));
                pixels[y*w+x]=new Color(.2f+.45f*u+.3f*sparkle,.22f+.4f*(1-u)+.25f*sparkle,.58f+.25f*glow+.2f*sparkle,.17f+.3f*glow+.4f*sparkle);
            }
            tex.SetPixels(pixels);tex.Apply();
            File.WriteAllBytes(path,tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
        }

        private static float Circle(float x,float y,float cx,float cy,float radius)
        {
            return Mathf.Clamp01((radius-Mathf.Sqrt((x-cx)*(x-cx)+(y-cy)*(y-cy)))*.07f+.5f);
        }
        private static Color Blend(Color a,Color b,float t) => Color.Lerp(a,b,Mathf.Clamp01(t));

        private static void CreateTile(string name,int type)
        {
            string path=Art+"/"+name+".png";
            if(File.Exists(path)) return;
            const int w=640,h=320;
            var tex=new Texture2D(w,h,TextureFormat.RGBA32,false);
            var pixels=new Color[w*h];
            var colors=new [] {new Color(.96f,.12f,.3f),new Color(.1f,.82f,1f),
                new Color(.98f,.7f,.12f),new Color(.26f,.92f,.38f),new Color(.7f,.23f,1f)};
            for(int y=0;y<h;y++)
            for(int x=0;x<w;x++)
            {
                float u=(float)x/w,v=(float)y/h;
                float light=Mathf.Exp(-Mathf.Pow((u-.5f)/.48f,2)-Mathf.Pow((v-.54f)/.55f,2));
                var c=type==2?new Color(.45f,.13f,.04f):type==3?new Color(.015f,.22f,.13f):new Color(.09f,.025f,.29f);
                c=Blend(c,new Color(.28f,.12f,.65f),light*.55f);
                float ray=Mathf.Pow(Mathf.Max(0,Mathf.Sin(Mathf.Atan2(v-.5f,u-.5f)*13f)),22f)*light;
                c=Blend(c,new Color(1f,.56f,.2f),ray*.55f);
                if(type==0 || type==1)
                {
                    for(int i=0;i<5;i++)
                    {
                        float cx=new[]{.5f,.25f,.76f,.37f,.67f}[i];
                        float cy=new[]{.55f,.5f,.55f,.77f,.78f}[i];
                        float r=type==0?.17f-(i==0?0:.055f):.115f;
                        float dx=(u-cx)*1.25f,dy=v-cy;
                        float d=Mathf.Sqrt(dx*dx+dy*dy);
                        float mask=Mathf.Clamp01((r-d)*180f);
                        var fill=type==1?new Color(.22f,.79f,1f):colors[i];
                        float shine=Mathf.Exp(-Mathf.Pow((dx+r*.3f)/(.04f),2)-Mathf.Pow((dy-r*.35f)/(.045f),2));
                        c=Blend(c,Blend(fill,Color.white,shine*.82f),mask);
                        if(type==1)
                        {
                            float inner=Mathf.Clamp01((r*.83f-d)*150f);
                            c=Blend(c,new Color(.16f,.48f,.78f),mask*(1-inner)*.45f);
                        }
                    }
                }
                else if(type==2)
                {
                    // Stylized fruit silhouettes, highlights and leaves.
                    for(int i=0;i<4;i++)
                    {
                        float cx=.18f+i*.21f,cy=.53f+Mathf.Sin(i*2f)*.09f;
                        float dx=(u-cx)*1.1f,dy=v-cy;
                        float d=Mathf.Sqrt(dx*dx+dy*dy);
                        float mask=Mathf.Clamp01((.15f-d)*160f);
                        float shine=Mathf.Exp(-Mathf.Pow((dx+.045f)/.045f,2)-Mathf.Pow((dy-.05f)/.05f,2));
                        c=Blend(c,Blend(colors[i],Color.white,shine*.75f),mask);
                        float leaf=Circle((u-cx)*1.4f,v,0,.7f,.045f);
                        c=Blend(c,new Color(.16f,.8f,.17f),leaf);
                    }
                }
                else
                {
                    // Cartoon mole face peeking out of an earthy mound.
                    float mound=Mathf.Clamp01((.28f-Mathf.Sqrt(Mathf.Pow((u-.5f)*.9f,2)+Mathf.Pow((v-.18f)*1.6f,2)))*30f);
                    c=Blend(c,new Color(.37f,.17f,.07f),mound);
                    float face=Circle(u*1.1f,v,.55f,.57f,.23f);
                    c=Blend(c,new Color(.69f,.38f,.17f),face);
                    float muzzle=Circle(u*1.1f,v,.55f,.44f,.13f);
                    c=Blend(c,new Color(.96f,.72f,.42f),muzzle);
                    for(int i=0;i<2;i++)
                    {
                        float eye=Circle(u*1.1f,v,.48f+i*.14f,.64f,.038f);
                        c=Blend(c,Color.white,eye);
                        c=Blend(c,new Color(.02f,.02f,.05f),Circle(u*1.1f,v,.48f+i*.14f,.64f,.019f));
                    }
                    c=Blend(c,new Color(.08f,.025f,.03f),Circle(u*1.1f,v,.55f,.49f,.035f));
                }
                // Vignette and edge light.
                float edge=Mathf.Min(Mathf.Min(u,1-u)*w,Mathf.Min(v,1-v)*h);
                float border=Mathf.Clamp01((7f-edge)*.28f);
                c=Blend(c,new Color(.13f,.88f,1f),border*.85f);
                pixels[y*w+x]=new Color(c.r,c.g,c.b,1f);
            }
            tex.SetPixels(pixels);tex.Apply();
            File.WriteAllBytes(path,tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
        }
    }
}

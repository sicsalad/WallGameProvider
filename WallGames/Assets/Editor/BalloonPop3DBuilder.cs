using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using WallGames.Games.BalloonPop3D;

namespace WallGames.EditorTools
{
    public static class BalloonPop3DBuilder
    {
        private const string Root="Assets/Art/BalloonPop3D";
        public const string ScenePath="Assets/Scenes/Games/BalloonPop3D/BalloonPop3D.unity";
        private static Material _gloss,_white,_black,_grass,_wood,_leaf,_pink,_yellow,_sky;
        private static readonly List<Transform> Trees=new List<Transform>(),Clouds=new List<Transform>(),Birds=new List<Transform>();
        public static void Build()
        {
            if(File.Exists(ScenePath)) throw new InvalidOperationException("Balloon Pop 3D already exists; do not overwrite authored work.");
            Directory.CreateDirectory(Root);Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            _gloss=Mat("Balloon Gloss",Color.white,.82f);_white=Mat("Cream",new Color(1,.96f,.88f));_black=Mat("Ink",new Color(.025f,.035f,.06f));_grass=Mat("Meadow",new Color(.3f,.63f,.19f));_wood=Mat("Honey Wood",new Color(.69f,.42f,.2f));_leaf=Mat("Leaf",new Color(.18f,.48f,.19f));_pink=Mat("Blossom",new Color(1,.38f,.63f));_yellow=Mat("Sunshine",new Color(1,.8f,.2f));_sky=Mat("Distant Sage",new Color(.51f,.7f,.48f));
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            var cameraGo=new GameObject("Garden Camera",typeof(Camera),typeof(AudioListener));cameraGo.tag="MainCamera";cameraGo.transform.position=new Vector3(0,8,-24);var camera=cameraGo.GetComponent<Camera>();camera.fieldOfView=32;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.45f,.78f,.96f);camera.nearClipPlane=.1f;camera.farClipPlane=130;
            var data=cameraGo.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();data.renderPostProcessing=false;
            var sun=new GameObject("Warm Afternoon Sun",typeof(Light));sun.transform.rotation=Quaternion.Euler(35,-32,0);var light=sun.GetComponent<Light>();light.type=LightType.Directional;light.intensity=1.5f;light.color=new Color(1,.93f,.81f);light.shadows=LightShadows.Soft;
            RenderSettings.ambientMode=UnityEngine.Rendering.AmbientMode.Trilight;RenderSettings.ambientSkyColor=new Color(.67f,.78f,.96f);RenderSettings.ambientEquatorColor=new Color(.48f,.57f,.65f);RenderSettings.ambientGroundColor=new Color(.26f,.35f,.22f);RenderSettings.sun=light;
            Garden();
            var eventSystem=new GameObject("EventSystem",typeof(UnityEngine.EventSystems.EventSystem),typeof(UnityEngine.InputSystem.UI.InputSystemUIInputModule));
            var controller=new GameObject("Balloon Pop 3D Controller");var game=controller.AddComponent<BalloonPop3DGame>();var bridge=controller.AddComponent<WallGames.Core.Input.WallHitBridge>();
            foreach(var root in scene.GetRootGameObjects()) { var wind=root.GetComponent<GardenWindMotion>();if(wind!=null)Set(wind,"_game",game); }
            var pool=new GameObject("Pooled Balloons").transform;pool.SetParent(controller.transform);
            var prefab=CreateBalloonPrefab();
            var particles=Effect("Colored Pop",false);var fragments=Effect("Balloon Fragments",true);particles.transform.SetParent(controller.transform);fragments.transform.SetParent(controller.transform);
            var audio=controller.AddComponent<AudioSource>();audio.playOnAwake=false;audio.spatialBlend=0;
            var pop=Sound("Pop",false);var bomb=Sound("Bomb",true);
            var canvasGo=new GameObject("Balloon UI",typeof(RectTransform),typeof(Canvas),typeof(UnityEngine.UI.CanvasScaler),typeof(UnityEngine.UI.GraphicRaycaster),typeof(BalloonPop3DUI));
            var ui=canvasGo.GetComponent<BalloonPop3DUI>();var font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");ui.Build(game,font,AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/UI/neon-panel.png"),AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/UI/neon-button.png"));
            var markerRoot=new GameObject("Nonblocking Click Feedback",typeof(RectTransform));markerRoot.transform.SetParent(canvasGo.transform,false);var rt=markerRoot.GetComponent<RectTransform>();rt.anchorMin=Vector2.zero;rt.anchorMax=Vector2.one;rt.offsetMin=rt.offsetMax=Vector2.zero;
            var marker=new GameObject("Click X",typeof(RectTransform),typeof(UnityEngine.UI.Text));marker.transform.SetParent(rt,false);var text=marker.GetComponent<UnityEngine.UI.Text>();text.font=font;text.text="X";text.fontStyle=FontStyle.Bold;text.fontSize=34;text.alignment=TextAnchor.MiddleCenter;text.color=Color.yellow;text.raycastTarget=false;text.rectTransform.sizeDelta=new Vector2(44,44);marker.SetActive(false);
            Set(game,"_camera",camera);Set(game,"_prefab",prefab);Set(game,"_poolRoot",pool);Set(game,"_wallInput",bridge);Set(game,"_particles",particles);Set(game,"_fragments",fragments);Set(game,"_audio",audio);Set(game,"_popSound",pop);Set(game,"_bombSound",bomb);Set(game,"_markerRoot",rt);Set(game,"_markerPrefab",text);
            EditorSceneManager.SaveScene(scene,ScenePath);
            var buildScenes=new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);if(!buildScenes.Exists(s=>s.path==ScenePath))buildScenes.Add(new EditorBuildSettingsScene(ScenePath,true));EditorBuildSettings.scenes=buildScenes.ToArray();
            AddLauncherEntry("Assets/Scenes/Launcher/MainMenu.unity",true);AddLauncherEntry("Assets/Scenes/Games/GameSelection.unity",false);AddCentralColorEditor();
            AssetDatabase.SaveAssets();EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
        }
        private static Material Mat(string name,Color color,float smooth=.3f)
        {
            var mat=new Material(Shader.Find("Universal Render Pipeline/Lit"));mat.name=name;mat.SetColor("_BaseColor",color);mat.SetFloat("_Smoothness",smooth);mat.enableInstancing=true;AssetDatabase.CreateAsset(mat,Root+"/"+name+".mat");return mat;
        }
        private static GameObject Shape(Transform parent,string name,PrimitiveType type,Vector3 position,Vector3 scale,Material material,bool target=false)
        {
            var go=GameObject.CreatePrimitive(type);go.name=name;go.transform.SetParent(parent,false);go.transform.localPosition=position;go.transform.localScale=scale;go.GetComponent<MeshRenderer>().sharedMaterial=material;
            if(!target)UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            else { UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());go.AddComponent<MeshCollider>().sharedMesh=go.GetComponent<MeshFilter>().sharedMesh;go.layer=2; }
            return go;
}
        private static BalloonVisual CreateBalloonPrefab()
        {
            var root=new GameObject("Balloon 3D");root.layer=2;var visual=root.AddComponent<BalloonVisual>();
            var body=Shape(root.transform,"Glossy Balloon",PrimitiveType.Sphere,Vector3.zero,Vector3.one,_gloss,true);
            var knot=Shape(root.transform,"Tied Knot",PrimitiveType.Sphere,new Vector3(0,-.6f,0),new Vector3(.09f,.13f,.09f),_gloss,true);
            var lineGo=new GameObject("Flexible Cotton String",typeof(LineRenderer));lineGo.transform.SetParent(root.transform,false);var line=lineGo.GetComponent<LineRenderer>();line.useWorldSpace=false;line.widthMultiplier=.009f;line.sharedMaterial=_white;line.positionCount=9;
            var mascots=new GameObject[7];string[] names={"Cat","Dog","Bunny","Panda","Chick","Lion","Unicorn"};
            for(int i=0;i<7;i++)
            {
                var mascot=new GameObject(names[i]+" Mascot");mascot.transform.SetParent(root.transform,false);mascot.transform.localPosition=new Vector3(0,-.11f,-.46f);mascot.transform.localScale=Vector3.one*.42f;mascots[i]=mascot;
                var fur=i==0?_pink:i==1?_wood:i==4||i==5?_yellow:_white;
                if(i==5)Shape(mascot.transform,"Lion Mane",PrimitiveType.Sphere,new Vector3(0,.04f,.05f),new Vector3(1.1f,1.1f,.35f),_wood,true);
                Shape(mascot.transform,"Head",PrimitiveType.Sphere,Vector3.zero,new Vector3(.8f,.74f,.4f),fur,true);
                for(int side=-1;side<=1;side+=2)
                {
                    var ears=Shape(mascot.transform,"Ear",PrimitiveType.Sphere,new Vector3(side*.3f,i==2?.52f:.3f,0),new Vector3(i==2?.19f:.25f,i==2?.75f:i==1?.5f:.28f,.22f),i==3?_black:fur,true);ears.transform.localRotation=Quaternion.Euler(0,0,side*(i==1?22:12));
                    if(i==3)Shape(mascot.transform,"Panda Eye Patch",PrimitiveType.Sphere,new Vector3(side*.18f,.05f,-.185f),new Vector3(.23f,.26f,.08f),_black,true);
                    Shape(mascot.transform,"Bright Eye",PrimitiveType.Sphere,new Vector3(side*.17f,.06f,-.22f),new Vector3(.095f,.12f,.075f),i==3?_white:_black,true);
                    Shape(mascot.transform,"Cheek",PrimitiveType.Sphere,new Vector3(side*.23f,-.13f,-.19f),new Vector3(.13f,.08f,.04f),_pink,true);
                }
                Shape(mascot.transform,i==4?"Beak":"Nose",PrimitiveType.Sphere,new Vector3(0,-.08f,-.25f),new Vector3(i==4?.2f:.1f,.09f,.1f),i==4?_wood:_black,true);
                if(i==6){Shape(mascot.transform,"Golden Horn",PrimitiveType.Capsule,new Vector3(0,.49f,-.06f),new Vector3(.12f,.27f,.12f),_yellow,true);Shape(mascot.transform,"Rainbow Forelock",PrimitiveType.Sphere,new Vector3(-.1f,.28f,-.2f),new Vector3(.35f,.25f,.1f),_pink,true);}
                mascot.SetActive(false);
            }
            var mark=new GameObject("Bomb Spikes and Fuse");mark.transform.SetParent(root.transform,false);
            for(int i=0;i<8;i++){float angle=i*Mathf.PI/4;Shape(mark.transform,"Danger Spike",PrimitiveType.Capsule,new Vector3(Mathf.Cos(angle)*.46f,Mathf.Sin(angle)*.46f,-.14f),new Vector3(.075f,.11f,.075f),_yellow,true);}
            var fuse=Shape(mark.transform,"Fuse",PrimitiveType.Capsule,new Vector3(.1f,.63f,0),new Vector3(.05f,.16f,.05f),_wood,true);fuse.transform.localRotation=Quaternion.Euler(0,0,-22);
            Shape(mark.transform,"Fuse Spark",PrimitiveType.Sphere,new Vector3(.16f,.77f,0),Vector3.one*.13f,_yellow,true);
            Shape(mark.transform,"Warning Cross A",PrimitiveType.Cube,new Vector3(0,0,-.49f),new Vector3(.06f,.34f,.02f),_yellow,true).transform.localRotation=Quaternion.Euler(0,0,45);
            Shape(mark.transform,"Warning Cross B",PrimitiveType.Cube,new Vector3(0,0,-.49f),new Vector3(.06f,.34f,.02f),_yellow,true).transform.localRotation=Quaternion.Euler(0,0,-45);mark.SetActive(false);
            Set(visual,"_body",body.transform);Set(visual,"_renderer",body.GetComponent<MeshRenderer>());Set(visual,"_knot",knot.transform);Set(visual,"_string",line);Set(visual,"_bombMark",mark);SetArray(visual,"_mascots",mascots);
            var palette=new Material[100];for(int i=0;i<100;i++)palette[i]=Mat("Balloon Color "+(i+1),BalloonPalette.Color(i),.82f);
            SetArray(visual,"_paletteMaterials",palette);Set(visual,"_bombMaterial",_black);
            root.SetActive(false);
            var saved=PrefabUtility.SaveAsPrefabAsset(root,Root+"/Balloon3D.prefab");UnityEngine.Object.DestroyImmediate(root);return saved.GetComponent<BalloonVisual>();
        }
        private static void Garden()
        {
            Trees.Clear();Clouds.Clear();Birds.Clear();var garden=new GameObject("Storybook Garden").transform;
            Shape(garden,"Lawn",PrimitiveType.Cube,new Vector3(0,-1,18),new Vector3(65,2,60),_grass);
            for(int i=0;i<7;i++)Shape(garden,"Distant Rolling Hill",PrimitiveType.Sphere,new Vector3(-25+i*9,-1,34+i%2*6),new Vector3(19,8+i%3*2,13),_sky);
            for(int i=0;i<31;i++) { Shape(garden,"Fence Picket",PrimitiveType.Cube,new Vector3(-22+i*1.5f,1.1f,15),new Vector3(.24f,2.2f,.24f),_white); }
            Shape(garden,"Fence Upper Rail",PrimitiveType.Cube,new Vector3(0,1.65f,15.2f),new Vector3(46,.18f,.18f),_white);Shape(garden,"Fence Lower Rail",PrimitiveType.Cube,new Vector3(0,.65f,15.2f),new Vector3(46,.18f,.18f),_white);
            for(int i=0;i<10;i++)
            {
                float x=(i<5?-1:1)*(13+(i%5)*3.1f),z=10+(i%5)*3;var tree=new GameObject("Garden Tree "+i).transform;tree.SetParent(garden,false);tree.localPosition=new Vector3(x,0,z);Trees.Add(tree);
                Shape(tree,"Trunk",PrimitiveType.Cylinder,new Vector3(0,1.5f,0),new Vector3(.48f,1.5f,.48f),_wood);
                for(int n=0;n<3;n++)Shape(tree,"Round Canopy",PrimitiveType.Sphere,new Vector3((n-1)*.8f,3.4f+n%2*.8f,0),new Vector3(3.4f,3.5f,3),i%3==0?_pink:_leaf);
            }
            for(int i=0;i<18;i++)Shape(garden,"Rounded Bush",PrimitiveType.Sphere,new Vector3(-23+i*2.8f,.6f,11),new Vector3(2.5f,1.7f,1.6f),_leaf);
            for(int i=0;i<90;i++)
            {
                float x=-19+(i%30)*1.3f,z=7+(i/30)*1.3f;var flower=new GameObject("Flowerbed Blossom").transform;flower.SetParent(garden,false);flower.localPosition=new Vector3(x,.25f,z);
                Shape(flower,"Stem",PrimitiveType.Cylinder,new Vector3(0,.15f,0),new Vector3(.035f,.2f,.035f),_leaf);
                Shape(flower,"Flower Heart",PrimitiveType.Sphere,new Vector3(0,.4f,-.02f),Vector3.one*.14f,_yellow);
                for(int p=0;p<5;p++){float a=p*Mathf.PI*2/5;Shape(flower,"Petal",PrimitiveType.Sphere,new Vector3(Mathf.Cos(a)*.14f,.4f+Mathf.Sin(a)*.14f,0),new Vector3(.2f,.2f,.08f),i%2==0?_pink:_white);}
            }
            for(int i=0;i<7;i++) { var cloud=new GameObject("Drifting Cloud").transform;cloud.SetParent(garden,false);cloud.localPosition=new Vector3(-22+i*7,14+(i%3)*2,30);Clouds.Add(cloud);for(int p=0;p<4;p++)Shape(cloud,"Cloud Puff",PrimitiveType.Sphere,new Vector3(p*.95f,Mathf.Sin(p)*.35f,0),new Vector3(2.2f,1.25f,1),_white); }
            for(int i=0;i<4;i++) { var bird=new GameObject(i==3?"Garden Dragon":"Sky Bird").transform;bird.SetParent(garden,false);bird.localPosition=new Vector3(-12+i*8,12+i%2*1.5f,22);Birds.Add(bird);var m=i==3?_pink:_wood;Shape(bird,"Body",PrimitiveType.Sphere,Vector3.zero,new Vector3(.35f,.25f,.9f),m);for(int side=-1;side<=1;side+=2){var wing=Shape(bird,"Wing",PrimitiveType.Sphere,new Vector3(side*.5f,.06f,0),new Vector3(1.1f,.12f,.5f),m);wing.transform.localRotation=Quaternion.Euler(0,0,side*18);} }
            var wind=garden.gameObject.AddComponent<GardenWindMotion>();SetArray(wind,"_trees",Trees.ToArray());SetArray(wind,"_clouds",Clouds.ToArray());SetArray(wind,"_birds",Birds.ToArray());
        }
        private static ParticleSystem Effect(string name,bool fragment)
        {
            var go=new GameObject(name,typeof(ParticleSystem));var ps=go.GetComponent<ParticleSystem>();var main=ps.main;main.playOnAwake=false;main.simulationSpace=ParticleSystemSimulationSpace.World;main.startLifetime=fragment?.65f:.35f;main.startSpeed=new ParticleSystem.MinMaxCurve(1,fragment?3:5);main.startSize=fragment?.12f:.07f;main.gravityModifier=fragment?1.4f:0;main.maxParticles=1800;
            var emission=ps.emission;emission.enabled=false;var shape=ps.shape;shape.shapeType=ParticleSystemShapeType.Sphere;shape.radius=.06f;
            var col=ps.colorOverLifetime;col.enabled=true;var gradient=new Gradient();gradient.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},new[]{new GradientAlphaKey(1,0),new GradientAlphaKey(0,1)});col.color=gradient;
            var renderer=go.GetComponent<ParticleSystemRenderer>();renderer.sharedMaterial=_gloss;renderer.renderMode=ParticleSystemRenderMode.Billboard;ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);return ps;
        }
        private static AudioClip Sound(string name,bool bomb)
        {
            int sampleRate=22050,count=(int)(sampleRate*(bomb?.3f:.1f));var samples=new float[count];var rand=new System.Random(123);for(int i=0;i<count;i++){float t=i/(float)count; samples[i]=(float)((rand.NextDouble()*2-1)*Math.Exp(-t*9)+Math.Sin(i*(bomb?.025:.09))*.35)*.45f;}
            var clip=AudioClip.Create(name,count,1,sampleRate,false);clip.SetData(samples,0);AssetDatabase.CreateAsset(clip,Root+"/"+name+".asset");return clip;
        }
        private static void Set(UnityEngine.Object obj,string property,UnityEngine.Object value) { var serialized=new SerializedObject(obj);serialized.FindProperty(property).objectReferenceValue=value;serialized.ApplyModifiedPropertiesWithoutUndo(); }
        private static void SetArray<T>(UnityEngine.Object obj,string property,T[] values) where T:UnityEngine.Object {var serialized=new SerializedObject(obj);var p=serialized.FindProperty(property);p.arraySize=values.Length;for(int i=0;i<values.Length;i++)p.GetArrayElementAtIndex(i).objectReferenceValue=values[i];serialized.ApplyModifiedPropertiesWithoutUndo();}
        private static void AddLauncherEntry(string path,bool main)
        {
            var scene=EditorSceneManager.OpenScene(path,OpenSceneMode.Single);UnityEngine.UI.Button template=null;Transform canvas=null;
            foreach(var root in scene.GetRootGameObjects())foreach(var b in root.GetComponentsInChildren<UnityEngine.UI.Button>(true))if(b.name=="go:BalloonMenu"){template=b;canvas=b.transform.parent;}
            if(template==null)throw new InvalidOperationException("Original Balloon Pop entry missing");
            var entry=UnityEngine.Object.Instantiate(template,canvas);entry.name="go:BalloonPop3D";var rt=entry.GetComponent<RectTransform>();rt.anchoredPosition=main?new Vector2(70,-335):new Vector2(0,-28);rt.sizeDelta=main?new Vector2(420,64):new Vector2(850,85);foreach(var text in entry.GetComponentsInChildren<UnityEngine.UI.Text>()) {text.text="Balloon Pop 3D";text.fontSize=27;text.resizeTextMaxSize=27;}
            if(main)
            {
                foreach(var root in scene.GetRootGameObjects())foreach(var b in root.GetComponentsInChildren<UnityEngine.UI.Button>())if(b.name=="go:GameSelection" && b.GetComponent<RectTransform>().anchoredPosition.y<-300){b.GetComponent<RectTransform>().anchoredPosition=new Vector2(520,-335);b.GetComponent<RectTransform>().sizeDelta=new Vector2(420,64);}
            }
            else
            {
                foreach(var root in scene.GetRootGameObjects())foreach(var text in root.GetComponentsInChildren<UnityEngine.UI.Text>())if(text.name=="ComingSoon")text.GetComponent<RectTransform>().anchoredPosition=new Vector2(0,-142);
            }
            var bridge=new GameObject("EasyWall Menu Hit Bridge",typeof(WallGames.Core.Input.WallHitBridge));
            EditorSceneManager.SaveScene(scene);
        }
        private static void AddCentralColorEditor()
        {
            var scene=EditorSceneManager.OpenScene("Assets/Scenes/Launcher/TeamEditor.unity",OpenSceneMode.Single);UnityEngine.UI.Button template=null;UnityEngine.UI.InputField input=null;
            foreach(var root in scene.GetRootGameObjects()){foreach(var b in root.GetComponentsInChildren<UnityEngine.UI.Button>(true))if(b.name=="toggle-player")template=b;foreach(var f in root.GetComponentsInChildren<UnityEngine.UI.InputField>(true))if(f.name=="PlayerInput")input=f;}
            if(template==null||input==null)throw new InvalidOperationException("Team editor controls missing");
            var color=UnityEngine.Object.Instantiate(input,input.transform.parent);color.name="ColorInput";color.text="1";color.contentType=UnityEngine.UI.InputField.ContentType.IntegerNumber;var rt=color.GetComponent<RectTransform>();rt.anchoredPosition=new Vector2(408,-354);rt.sizeDelta=new Vector2(88,38);
            var button=UnityEngine.Object.Instantiate(template,template.transform.parent);button.name="set-player-color";button.GetComponent<RectTransform>().anchoredPosition=new Vector2(226,-354);button.GetComponent<RectTransform>().sizeDelta=new Vector2(254,38);foreach(var text in button.GetComponentsInChildren<UnityEngine.UI.Text>()){text.text="Set color (1–100)";text.fontSize=18;text.resizeTextMaxSize=18;}
            foreach(var root in scene.GetRootGameObjects())foreach(var text in root.GetComponentsInChildren<UnityEngine.UI.Text>())if(text.name=="Status"){text.GetComponent<RectTransform>().anchoredPosition=new Vector2(-166,-354);text.GetComponent<RectTransform>().sizeDelta=new Vector2(480,38);}
            new GameObject("EasyWall Menu Hit Bridge",typeof(WallGames.Core.Input.WallHitBridge));EditorSceneManager.SaveScene(scene);
        }
    }
}

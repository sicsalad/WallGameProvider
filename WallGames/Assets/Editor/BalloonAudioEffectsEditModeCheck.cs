using System;
using System.IO;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using WallGames.Games.BalloonPop3D;
using WallGames.Core.Audio;

namespace WallGames.EditorTools
{
    public static class BalloonAudioEffectsEditModeCheck
    {
        private const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
        [Serializable] private sealed class Report { public bool success;public string error;public string mode="Edit Mode preview only; no domain reload or Play Mode requested";public string[] checks;public string preview="Assets/Tests/BalloonPop3D/BombEffectsPreview.png"; }
        private static void Check(List<string> checks,bool value,string description){checks.Add((value?"PASS ":"FAIL ")+description);if(!value)throw new InvalidOperationException(description);}
        private static T Ref<T>(UnityEngine.Object obj,string property) where T:UnityEngine.Object=>new SerializedObject(obj).FindProperty(property).objectReferenceValue as T;
        private static void Set(UnityEngine.Object obj,string property,UnityEngine.Object value){var so=new SerializedObject(obj);so.FindProperty(property).objectReferenceValue=value;so.ApplyModifiedPropertiesWithoutUndo();}
        private static void Backing(object obj,string property,object value){obj.GetType().GetField("<"+property+">k__BackingField",Private).SetValue(obj,value);}
        private static void AuditScene(List<string> checks,string path,string trackName)
        {
            var scene=EditorSceneManager.OpenPreviewScene(path);
            try
            {
                SceneMusic music=null;BalloonPop3DGame game=null;int listeners=0;
                foreach(var root in scene.GetRootGameObjects())
                {
                    foreach(var m in root.GetComponentsInChildren<SceneMusic>(true))music=m;
                    foreach(var g in root.GetComponentsInChildren<BalloonPop3DGame>(true))game=g;
                    listeners+=root.GetComponentsInChildren<AudioListener>(true).Length;
                }
                Check(checks,music!=null&&music.Track!=null&&music.Track.name==trackName,"Saved "+trackName+" track is wired in "+Path.GetFileName(path));
                Check(checks,Ref<AudioSource>(music,"_first")!=null&&Ref<AudioSource>(music,"_second")!=null,"Two music sources are wired for crossfaded looping");
                Check(checks,listeners==1,"Exactly one AudioListener in "+Path.GetFileName(path));
                Check(checks,music.Track.loadType==AudioClipLoadType.Streaming,"Long music uses streaming instead of full decompression");
                if(game!=null)Check(checks,Ref<SceneMusic>(game,"_music")==music&&Ref<BalloonPopEffects>(game,"_effects")!=null,"Game controller is connected to music and enhanced effects");
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }
        private static BalloonVisual Balloon(GameObject prefab,Transform parent,Camera camera,float x,int color,bool bomb=false,bool small=false)
        {
            var balloon=UnityEngine.Object.Instantiate(prefab,parent).GetComponent<BalloonVisual>();
            balloon.Configure(new BalloonSpawn {index=-1,x=x,color=color,bomb=bomb,small=small,speed=80,radius=45,depth=4,phase=1,mascot=-1},.9f);
            balloon.Pose(camera,0,470/80f);return balloon;
        }
        [MenuItem("WallGames/Verify Music And Pop Effects Safely (Edit Mode)")]
        public static string Verify()
        {
            if(EditorApplication.isPlaying||EditorApplication.isCompiling)throw new InvalidOperationException("Run this check in stable Edit Mode");
            var report=new Report();var checks=new List<string>();var utility=new PreviewRenderUtility();BalloonPopEffects effects=null;
            try
            {
                AuditScene(checks,"Assets/Scenes/Launcher/MainMenu.unity","MainMenuMusic");
                AuditScene(checks,"Assets/Scenes/Games/BalloonPop3D/BalloonPop3D.unity","GardenMusic");
                foreach(var item in new[]{new KeyValuePair<string,float>("LatexPopTight",.21f),new KeyValuePair<string,float>("BombBurstTight",.75f)})
                {
                    var clip=AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/BalloonPop3D/"+item.Key+".wav");
                    Check(checks,clip!=null&&Mathf.Abs(clip.length-item.Value)<.001f,item.Key+" has the requested short duration");
                    clip.LoadAudioData();var samples=new float[clip.samples*clip.channels];Check(checks,clip.GetData(samples,0),"SFX samples are readable");float peak=0;foreach(var sample in samples)peak=Mathf.Max(peak,Mathf.Abs(sample));Check(checks,peak>.01f,item.Key+" contains audible non-silent samples");
                }
                var camera=utility.camera;camera.transform.position=new Vector3(0,0,-12);camera.transform.rotation=Quaternion.identity;camera.fieldOfView=32;camera.aspect=1.6f;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.025f,.055f,.12f);camera.nearClipPlane=.1f;camera.farClipPlane=100;
                utility.lights[0].intensity=1.4f;utility.lights[0].transform.rotation=Quaternion.Euler(35,-30,0);utility.lights[1].intensity=.6f;
                var root=new GameObject("Isolated audio and FX verification");utility.AddSingleGO(root);
                var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/BalloonPop3D/Balloon3D.prefab");
                Check(checks,prefab!=null,"Balloon prefab is available");var regular=Balloon(prefab,root.transform,camera,640,0,false,true);
                regular.BeginPop();bool allDisabled=true;foreach(var collider in regular.GetComponentsInChildren<Collider>(true))if(collider.enabled)allDisabled=false;
                Check(checks,allDisabled,"Hit colliders disable immediately during tension");
                Check(checks,!regular.AdvancePop(.02f),"Regular balloon remains visible after 20 ms");float ratio=regular.transform.localScale.x/regular.PopDiameter;Check(checks,ratio>=1.15f&&ratio<=1.2f,"Regular tension inflates to 115–120%");regular.BeginPop();Check(checks,regular.AdvancePop(.02f),"Regular rupture occurs at 35 ms and repeated BeginPop cannot reset it");
                var controllerGo=new GameObject("Scoring fixture");controllerGo.transform.SetParent(root.transform,false);var game=controllerGo.AddComponent<BalloonPop3DGame>();
                var settings=new BalloonPreferences {cooperative=false,duration=60};var players=new List<BalloonPlayer>{new BalloonPlayer{name="Ruby",color=0},new BalloonPlayer{name="Azure",color=1}};
                Backing(game,"Settings",settings);Backing(game,"Players",players);Backing(game,"State",BalloonRoundState.Playing);
                var live=(List<BalloonVisual>)typeof(BalloonPop3DGame).GetField("_live",Private).GetValue(game);
                var scored=Balloon(prefab,root.transform,camera,640,0,false,true);live.Add(scored);game.Pop(scored);game.Pop(scored);Check(checks,players[0].points==3&&players[0].hits==1,"Accepted regular hit scores exactly once to its color owner");live.Clear();
                var bomb=Balloon(prefab,root.transform,camera,640,0,true);var near=Balloon(prefab,root.transform,camera,760,1,false,true);var otherBomb=Balloon(prefab,root.transform,camera,680,1,true);var far=Balloon(prefab,root.transform,camera,1000,0);
                live.AddRange(new[]{bomb,near,otherBomb,far});game.Pop(bomb);
                Check(checks,bomb.IsPopping&&near.IsPopping&&!otherBomb.IsPopping&&!far.IsPopping,"Bomb affects only nearby ordinary balloons; no bomb-to-bomb chain");
                Check(checks,!bomb.AdvancePop(.17f)&&bomb.AdvancePop(.02f),"Bomb anticipation lasts 180 ms");
                Check(checks,!near.AdvancePop(.19f)&&near.AdvancePop(.17f),"Nearby rupture is delayed until the expanding shockwave reaches it");
                Check(checks,players[1].points==3&&players[1].hits==1,"Bomb credits the nearby balloon's color owner exactly once");
                foreach(Transform child in root.transform)child.gameObject.SetActive(false);
                var effectGo=new GameObject("Preview effects");effectGo.transform.SetParent(root.transform,false);effects=effectGo.AddComponent<BalloonPopEffects>();
                Set(effects,"_camera",camera);string folder="Assets/Art/BalloonPop3D/Effects/";
                Set(effects,"_starMesh",AssetDatabase.LoadAssetAtPath<Mesh>(folder+"Sharp Burst.asset"));Set(effects,"_ringMesh",AssetDatabase.LoadAssetAtPath<Mesh>(folder+"Shockwave Ring.asset"));Set(effects,"_rubberMesh",AssetDatabase.LoadAssetAtPath<Mesh>(folder+"Curved Rubber.asset"));
                var sphere=GameObject.CreatePrimitive(PrimitiveType.Sphere);var puff=sphere.GetComponent<MeshFilter>().sharedMesh;UnityEngine.Object.DestroyImmediate(sphere);Set(effects,"_puffMesh",puff);
                Set(effects,"_glowMaterial",AssetDatabase.LoadAssetAtPath<Material>(folder+"Burst Glow.mat"));Set(effects,"_rubberMaterial",AssetDatabase.LoadAssetAtPath<Material>(folder+"Rubber Fragments.mat"));Set(effects,"_smokeMaterial",AssetDatabase.LoadAssetAtPath<Material>(folder+"Smoke.mat"));
                var so=new SerializedObject(effects);so.FindProperty("_capacity").intValue=4;so.ApplyModifiedPropertiesWithoutUndo();typeof(BalloonPopEffects).GetMethod("Awake",Private).Invoke(effects,null);
                effects.Play(Vector3.zero,1.5f,Color.black,true,.5f);effects.Advance(.17f);
                var array=(Array)typeof(BalloonPopEffects).GetField("_pool",Private).GetValue(effects);var first=array.GetValue(0);var ring=(Transform)first.GetType().GetField("ring").GetValue(first);float radiusA=ring.localScale.x;
                Check(checks,((Transform[])first.GetType().GetField("rubber").GetValue(first)).Length==8,"Burst uses eight curved rubber fragments");
                effects.Play(new Vector3(0,0,1),1.5f,Color.black,true,1.4f);effects.Advance(.17f);var second=array.GetValue(1);var ringB=(Transform)second.GetType().GetField("ring").GetValue(second);
                float depthA=12,depthB=13;Check(checks,Mathf.Abs(radiusA/depthA-ringB.localScale.x/depthB)<.0001f,"Burst-size changes do not alter the screen-space shockwave radius");
                effects.SetPaused(true);int before=effects.ActiveCount;effects.Advance(1);Check(checks,effects.ActiveCount==before,"Paused shockwaves and fragments do not advance");effects.SetPaused(false);
                effects.Clear();effects.Play(Vector3.zero,1.5f,Color.black,true,1);effects.Advance(.17f);effects.Play(new Vector3(2.8f,0,0),1.1f,new Color(1,.25f,.35f),false,1);effects.Advance(.03f);
                utility.BeginPreview(new Rect(0,0,960,600),GUIStyle.none);utility.Render(true);var texture=utility.EndPreview();var rt=texture as RenderTexture;
                if(rt!=null)
                {
                    camera.cullingMask=~0;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.025f,.055f,.12f);
                    var request=new UnityEngine.Rendering.Universal.UniversalRenderPipeline.SingleCameraRequest { destination=rt };
                    if(UnityEngine.Rendering.RenderPipeline.SupportsRenderRequest(camera,request))UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(camera,request);
                    var previous=RenderTexture.active;RenderTexture.active=rt;var image=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);image.Apply();
                    float peak=0;foreach(var pixel in image.GetPixels())peak=Mathf.Max(peak,pixel.maxColorComponent);
                    Directory.CreateDirectory("Assets/Tests/BalloonPop3D");File.WriteAllBytes(report.preview,image.EncodeToPNG());UnityEngine.Object.DestroyImmediate(image);RenderTexture.active=previous;
                    Check(checks,peak>.65f,"FX preview contains rendered content rather than a blank image");
                }
                effects.Advance(.65f);Check(checks,effects.ActiveCount==0,"Bomb aftermath finishes within the 0.8-second total sequence");
                report.success=true;
            }
            catch(Exception ex){report.error=ex.ToString();report.success=false;}
            finally
            {
                if(effects!=null)
                {
                    var field=typeof(BalloonPopEffects).GetField("_pool",Private);var pool=field.GetValue(effects) as Array;
                    if(pool!=null)foreach(var e in pool)if(e!=null)foreach(var name in new[]{"glow","rubberColor","smoke"}){var material=e.GetType().GetField(name).GetValue(e) as Material;if(material!=null)UnityEngine.Object.DestroyImmediate(material);}
                    field.SetValue(effects,null);
                }
                utility.Cleanup();
            }
            report.checks=checks.ToArray();string json=JsonUtility.ToJson(report,true);Directory.CreateDirectory("Assets/Tests/BalloonPop3D");File.WriteAllText("Assets/Tests/BalloonPop3D/AudioEffectsEditModeResults.json",json);return json;
        }
    }
}

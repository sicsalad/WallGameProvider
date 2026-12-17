using System;
using System.IO;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using WallGames.Games.BalloonPop3D;
using WallGames.Core.Audio;

namespace WallGames.EditorTools
{
    public static class BalloonPopAudioEffectsUpgrade
    {
        private const string Folder="Assets/Art/BalloonPop3D/Effects";
        [MenuItem("WallGames/Apply Balloon Pop 3D Audio and Effects")]
        public static void Apply()
        {
            Directory.CreateDirectory(Folder);
            var glow=Material("Burst Glow",Color.white,true,true);
            var rubber=Material("Rubber Fragments",Color.white,true,false);
            var smoke=Material("Smoke",new Color(.32f,.35f,.42f,.5f),true,false);
            var flash=Material("White Tension",Color.white,false,false);
            var bombFlash=Material("Bomb Tension",new Color(1,.85f,.12f),false,false);
            var star=Star();var ring=Ring();var fragment=Rubber();
            var sphere=GameObject.CreatePrimitive(PrimitiveType.Sphere);var puff=sphere.GetComponent<MeshFilter>().sharedMesh;UnityEngine.Object.DestroyImmediate(sphere);
            var prefab=PrefabUtility.LoadPrefabContents("Assets/Art/BalloonPop3D/Balloon3D.prefab");
            var visual=prefab.GetComponent<BalloonVisual>();Set(visual,"_flashMaterial",flash);Set(visual,"_bombFlashMaterial",bombFlash);
            PrefabUtility.SaveAsPrefabAsset(prefab,"Assets/Art/BalloonPop3D/Balloon3D.prefab");PrefabUtility.UnloadPrefabContents(prefab);
            var pop=Trim("Assets/Audio/BalloonPop3D/LatexPop.wav","Assets/Audio/BalloonPop3D/LatexPopTight.wav",.21f);
            var bomb=Trim("Assets/Audio/BalloonPop3D/BombBurst.wav","Assets/Audio/BalloonPop3D/BombBurstTight.wav",.75f);
            var scene=EditorSceneManager.OpenScene("Assets/Scenes/Games/BalloonPop3D/BalloonPop3D.unity");
            BalloonPop3DGame game=null;Camera camera=null;
            foreach(var root in scene.GetRootGameObjects())
            {
                var controller=root.GetComponent<BalloonPop3DGame>();if(controller!=null)game=controller;
                var view=root.GetComponent<Camera>();if(view!=null)camera=view;
            }
            if(game==null||camera==null)throw new InvalidOperationException("Balloon Pop 3D scene is not configured");
            var effects=game.GetComponent<BalloonPopEffects>();if(effects==null)effects=game.gameObject.AddComponent<BalloonPopEffects>();
            Set(effects,"_camera",camera);Set(effects,"_starMesh",star);Set(effects,"_ringMesh",ring);Set(effects,"_rubberMesh",fragment);Set(effects,"_puffMesh",puff);Set(effects,"_glowMaterial",glow);Set(effects,"_rubberMaterial",rubber);Set(effects,"_smokeMaterial",smoke);
            var music=Music(scene,"Balloon Pop 3D Music","Assets/Audio/BalloonPop3D/GardenMusic.wav",.12f);
            Set(game,"_music",music);Set(game,"_effects",effects);Set(game,"_popSound",pop);Set(game,"_bombSound",bomb);
            EditorSceneManager.SaveScene(scene);
            scene=EditorSceneManager.OpenScene("Assets/Scenes/Launcher/MainMenu.unity");
            bool hasListener=false;Camera menuCamera=null;
            foreach(var root in scene.GetRootGameObjects()){if(root.GetComponentInChildren<AudioListener>(true)!=null)hasListener=true;var view=root.GetComponent<Camera>();if(view!=null)menuCamera=view;}
            if(!hasListener){if(menuCamera==null)throw new InvalidOperationException("Main Menu camera missing");menuCamera.gameObject.AddComponent<AudioListener>();}
            Music(scene,"WallGames Main Menu Music","Assets/Audio/WallGames/MainMenuMusic.wav",.18f);
            EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
        }
        private static SceneMusic Music(UnityEngine.SceneManagement.Scene scene,string name,string clipPath,float volume)
        {
            GameObject go=null;foreach(var root in scene.GetRootGameObjects())if(root.name==name)go=root;
            if(go==null)go=new GameObject(name);
            var music=go.GetComponent<SceneMusic>();if(music==null)music=go.AddComponent<SceneMusic>();
            var sources=go.GetComponents<AudioSource>();while(sources.Length<2){go.AddComponent<AudioSource>();sources=go.GetComponents<AudioSource>();}
            foreach(var source in sources){source.playOnAwake=false;source.loop=false;source.spatialBlend=0;source.priority=200;source.volume=0;}
            var clip=AssetDatabase.LoadAssetAtPath<AudioClip>(clipPath);if(clip==null)throw new FileNotFoundException("Generated music missing",clipPath);
            Set(music,"_track",clip);Set(music,"_first",sources[0]);Set(music,"_second",sources[1]);
            var so=new SerializedObject(music);so.FindProperty("_volume").floatValue=volume;so.ApplyModifiedPropertiesWithoutUndo();return music;
        }
        private static Material Material(string name,Color color,bool transparent,bool additive)
        {
            string path=Folder+"/"+name+".mat";var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(mat==null){mat=new Material(Shader.Find(transparent?"Universal Render Pipeline/Unlit":"Universal Render Pipeline/Lit"));AssetDatabase.CreateAsset(mat,path);}
            mat.SetColor("_BaseColor",color);mat.SetFloat("_Cull",0);
            if(transparent)
            {
                mat.SetFloat("_Surface",1);mat.SetFloat("_ZWrite",0);mat.SetFloat("_SrcBlend",(float)UnityEngine.Rendering.BlendMode.SrcAlpha);mat.SetFloat("_DstBlend",(float)(additive?UnityEngine.Rendering.BlendMode.One:UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");mat.SetOverrideTag("RenderType","Transparent");mat.renderQueue=3000;
            }
            else {mat.SetFloat("_Smoothness",.8f);mat.SetColor("_EmissionColor",color*.4f);mat.EnableKeyword("_EMISSION");}
            EditorUtility.SetDirty(mat);return mat;
        }
        private static Mesh Star()
        {
            string path=Folder+"/Sharp Burst.asset";var existing=AssetDatabase.LoadAssetAtPath<Mesh>(path);if(existing!=null)return existing;
            var vertices=new Vector3[17];var triangles=new int[48];
            for(int i=0;i<16;i++){float a=i*Mathf.PI/8;vertices[i+1]=new Vector3(Mathf.Cos(a),Mathf.Sin(a),0)*(i%2==0?1:.28f);triangles[i*3]=0;triangles[i*3+1]=(i+1)%16+1;triangles[i*3+2]=i+1;}
            return Mesh("Sharp Burst",vertices,triangles,path);
        }
        private static Mesh Ring()
        {
            string path=Folder+"/Shockwave Ring.asset";var existing=AssetDatabase.LoadAssetAtPath<Mesh>(path);if(existing!=null)return existing;
            var vertices=new Vector3[128];var triangles=new int[384];
            for(int i=0;i<64;i++){float a=i*Mathf.PI*2/64;var dir=new Vector3(Mathf.Cos(a),Mathf.Sin(a),0);vertices[i*2]=dir*.965f;vertices[i*2+1]=dir;int next=(i+1)%64*2,j=i*6;triangles[j]=i*2;triangles[j+1]=next;triangles[j+2]=i*2+1;triangles[j+3]=i*2+1;triangles[j+4]=next;triangles[j+5]=next+1;}
            return Mesh("Shockwave Ring",vertices,triangles,path);
        }
        private static Mesh Rubber()
        {
            string path=Folder+"/Curved Rubber.asset";var existing=AssetDatabase.LoadAssetAtPath<Mesh>(path);if(existing!=null)return existing;
            var vertices=new Vector3[18];var triangles=new int[48];
            for(int i=0;i<9;i++){float a=-.9f+i*.225f;var dir=new Vector3(Mathf.Cos(a),Mathf.Sin(a),.16f*Mathf.Sin(a*2));vertices[i*2]=dir*.6f;vertices[i*2+1]=dir; if(i<8){int j=i*6,k=i*2;triangles[j]=k;triangles[j+1]=k+2;triangles[j+2]=k+1;triangles[j+3]=k+1;triangles[j+4]=k+2;triangles[j+5]=k+3;}}
            return Mesh("Curved Rubber",vertices,triangles,path);
        }
        private static Mesh Mesh(string name,Vector3[] vertices,int[] triangles,string path)
        {var mesh=new Mesh{name=name,vertices=vertices,triangles=triangles};mesh.RecalculateNormals();mesh.RecalculateBounds();AssetDatabase.CreateAsset(mesh,path);return mesh;}
        private static AudioClip Trim(string sourcePath,string target,float duration)
        {
            var existing=AssetDatabase.LoadAssetAtPath<AudioClip>(target);if(existing!=null)return existing;
            var clip=AssetDatabase.LoadAssetAtPath<AudioClip>(sourcePath);clip.LoadAudioData();var data=new float[clip.samples*clip.channels];if(!clip.GetData(data,0))throw new InvalidOperationException("Cannot read generated SFX");
            int start=0;while(start<data.Length&&Mathf.Abs(data[start])<.025f)start++;
            start=Mathf.Max(0,start/clip.channels-(int)(clip.frequency*.002f));int frames=Mathf.Min((int)(duration*clip.frequency),clip.samples-start);
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            using(var writer=new BinaryWriter(File.Create(target)))
            {
                int bytes=frames*clip.channels*2;writer.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));writer.Write(36+bytes);writer.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));writer.Write(16);writer.Write((short)1);writer.Write((short)clip.channels);writer.Write(clip.frequency);writer.Write(clip.frequency*clip.channels*2);writer.Write((short)(clip.channels*2));writer.Write((short)16);writer.Write(System.Text.Encoding.ASCII.GetBytes("data"));writer.Write(bytes);
                for(int i=0;i<frames;i++){float fade=Mathf.Clamp01((frames-1-i)/(clip.frequency*.012f));for(int c=0;c<clip.channels;c++)writer.Write((short)(Mathf.Clamp(data[(start+i)*clip.channels+c]*fade,-1,1)*32767));}
            }
            AssetDatabase.ImportAsset(target,ImportAssetOptions.ForceSynchronousImport);return AssetDatabase.LoadAssetAtPath<AudioClip>(target);
        }
        private static void Set(UnityEngine.Object obj,string property,UnityEngine.Object value){var so=new SerializedObject(obj);so.FindProperty(property).objectReferenceValue=value;so.ApplyModifiedPropertiesWithoutUndo();}
    }
}

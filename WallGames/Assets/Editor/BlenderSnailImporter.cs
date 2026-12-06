using WallGames.Core.Services;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using WallGames.Characters;

namespace WallGames.EditorTools
{
    public static class BlenderSnailImporter
    {
        private const string ModelPath = "Assets/Characters/FantasySnail/Models/FantasySnail.fbx";
        private const string PrefabPath = "Assets/Characters/FantasySnail/FantasySnailBlender.prefab";

        private const float AnimationSpeed = 1f;
        private const float CrawlSpeed = 0.15f;
        private const float StretchAmount = 0.045f;
        private const float EyeSwayDegrees = 2f;

        [MenuItem("WallGames/Fantasy Snail/Setup Imported Blender Model")]
        public static void Setup()
        {
            AssetDatabase.Refresh();
            var importer = AssetImporter.GetAtPath(ModelPath) as ModelImporter;
            if (importer != null && !importer.isReadable)
            {
                importer.isReadable = true;
                importer.SaveAndReimport();
            }
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (!model)
            {
                EditorUtility.DisplayDialog("Fantasy Snail", "FBX missing. Run WallGames/Tools/GenerateSnail.ps1 first.", "OK");
                return;
            }

            var root = new GameObject("FantasySnailBlender");
            var child = (GameObject)PrefabUtility.InstantiatePrefab(model);
            child.transform.SetParent(root.transform, false);
            var controller = root.AddComponent<FantasySnail>();
            root.AddComponent<SnailFaceTexture>();
            root.AddComponent<SnailServiceRegistration>();
            root.AddComponent<SnailKeyboardController>();
            controller.body = Find(child.transform, "BodyPivot");
            controller.head = Find(child.transform, "HeadPivot");
            controller.shell = Find(child.transform, "ShellPivot");
            controller.leftStalk = Find(child.transform, "LeftStalkPivot");
            controller.rightStalk = Find(child.transform, "RightStalkPivot");
            controller.leftPupil = Find(child.transform, "LeftPupil");
            controller.rightPupil = Find(child.transform, "RightPupil");
            ApplyDefaults(controller);
            RemoveLegacyMouthMeshes(child.transform);
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.RemoveMonoBehavioursWithMissingScript(t.gameObject);
            if (!controller.body || !controller.head || !controller.shell)
            {
                Debug.LogError("FBX hierarchy is incomplete; inspect exported object names.");
                Object.DestroyImmediate(root);
                return;
            }
            SnailTextureBuilder.GenerateTextures();
            SnailTextureBuilder.ApplyTo(root);
            AssignFaceMaterials(root);
            var saved = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            if (!saved) return;
            Selection.activeObject = null;
            foreach (var old in Object.FindObjectsByType<FantasySnail>(FindObjectsSortMode.None))
                Object.DestroyImmediate(old.gameObject);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(saved);
            instance.transform.position = Vector3.zero;
            foreach (var t in instance.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.RemoveMonoBehavioursWithMissingScript(t.gameObject);
            Selection.activeObject = null;
            var camera = Camera.main;
            if (camera)
            {
                camera.transform.position = new Vector3(3.5f, 2.4f, 4.7f);
                camera.transform.LookAt(new Vector3(0, .8f, 0));
            }
            EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            Debug.Log("Blender snail prefab saved. Save the scene with Ctrl+S.");
        }

        private static void AssignFaceMaterials(GameObject root)
        {
            var face = root.GetComponent<SnailFaceTexture>();
            if (!face) face = root.AddComponent<SnailFaceTexture>();
            const string folder = "Assets/Characters/FantasySnail/Textures/";
            var happy = AssetDatabase.LoadAssetAtPath<Material>(folder + "SnailHeadHappy.mat");
            var sad = AssetDatabase.LoadAssetAtPath<Material>(folder + "SnailHeadSad.mat");
            var surprised = AssetDatabase.LoadAssetAtPath<Material>(folder + "SnailHeadSurprised.mat");
            if (!happy || !sad || !surprised)
            {
                Debug.LogError("[SnailFaceTexture] Missing generated head materials.");
                return;
            }
            face.SetExpressionMaterials(happy, sad, surprised);
            EditorUtility.SetDirty(face);
        }

        private static void ApplyDefaults(FantasySnail controller)
        {
            controller.animationSpeed = AnimationSpeed;
            controller.crawlSpeed = CrawlSpeed;
            controller.moveForward = false;
            controller.animateCrawling = true;
            controller.stretchAmount = StretchAmount;
            controller.eyeSwayDegrees = EyeSwayDegrees;
            controller.emotion = SnailEmotion.Happy;
            controller.demoExpressions = true;
            controller.expressionInterval = 5f;
            controller.expressionTransitionSpeed = 4f;
            EditorUtility.SetDirty(controller);
        }

        [MenuItem("WallGames/Fantasy Snail/Enable Keyboard Controls on Prefab")]
        public static void EnableKeyboardControls()
        {
            if (!AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath))
            {
                EditorUtility.DisplayDialog("Fantasy Snail", "Prefab not found. Run Setup Imported Blender Model first.", "OK");
                return;
            }
            var root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                if (!root.GetComponent<SnailFaceTexture>())
                    root.AddComponent<SnailFaceTexture>();
                if (!root.GetComponent<SnailServiceRegistration>())
                    root.AddComponent<SnailServiceRegistration>();
                if (!root.GetComponent<SnailKeyboardController>())
                    root.AddComponent<SnailKeyboardController>();
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                AssetDatabase.SaveAssets();
                Debug.Log("Snail keyboard controller saved to prefab.");
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        [MenuItem("WallGames/Fantasy Snail/Apply Animation Defaults to Prefab")]
        public static void ApplyDefaultsToExistingPrefab()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (!prefab)
            {
                EditorUtility.DisplayDialog("Fantasy Snail", "Prefab not found. Run Setup Imported Blender Model first.", "OK");
                return;
            }

            var root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                var controller = root.GetComponent<FantasySnail>();
                if (!controller)
                {
                    Debug.LogError("FantasySnail component missing from Prefab.");
                    return;
                }
                ApplyDefaults(controller);
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                AssetDatabase.SaveAssets();
                Debug.Log("Animation settings saved to FantasySnailBlender.prefab.");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void RemoveLegacyMouthMeshes(Transform model)
        {
            foreach (var name in new[] { "MouthHappy", "MouthSad", "MouthSurprised", "Open smile", "Smile upper lip", "Tongue" })
            {
                var old = Find(model, name);
                if (old) Object.DestroyImmediate(old.gameObject);
            }
        }

        private static Transform Find(Transform parent, string name)
        {
            if (parent.name == name) return parent;
            foreach (Transform child in parent)
            {
                var result = Find(child, name);
                if (result) return result;
            }
            return null;
        }
    }
}
#endif

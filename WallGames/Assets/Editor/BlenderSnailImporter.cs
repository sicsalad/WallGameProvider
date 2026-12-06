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

        [MenuItem("WallGames/Fantasy Snail/Setup Imported Blender Model")]
        public static void Setup()
        {
            AssetDatabase.Refresh();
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
            controller.body = Find(child.transform, "BodyPivot");
            controller.head = Find(child.transform, "HeadPivot");
            controller.shell = Find(child.transform, "ShellPivot");
            controller.leftStalk = Find(child.transform, "LeftStalkPivot");
            controller.rightStalk = Find(child.transform, "RightStalkPivot");
            controller.leftPupil = Find(child.transform, "LeftPupil");
            controller.rightPupil = Find(child.transform, "RightPupil");
            if (!controller.body || !controller.head || !controller.shell)
            {
                Debug.LogError("FBX hierarchy is incomplete; inspect exported object names.");
                Object.DestroyImmediate(root);
                return;
            }
            var saved = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            if (!saved) return;
            foreach (var old in Object.FindObjectsByType<FantasySnail>(FindObjectsSortMode.None))
                Object.DestroyImmediate(old.gameObject);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(saved);
            instance.transform.position = Vector3.zero;
            Selection.activeGameObject = instance;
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

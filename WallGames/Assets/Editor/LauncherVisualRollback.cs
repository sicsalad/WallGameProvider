using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace WallGames.EditorTools
{
    // One-time rollback of the illustrated tiles. Preserves scene structure and navigation.
    internal static class LauncherVisualRollback
    {
        private static readonly string[] Paths = {
            "Assets/Scenes/Launcher/MainMenu.unity",
            "Assets/Scenes/Launcher/Settings.unity",
            "Assets/Scenes/Launcher/TeamSelection.unity",
            "Assets/Scenes/Launcher/TeamEditor.unity",
            "Assets/Scenes/Games/GameSelection.unity",
            "Assets/Scenes/Games/BalloonPop/BalloonMenu.unity"
        };

        public static void Apply()
        {
            var previous = SceneManager.GetActiveScene().path;
            var buttonSprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/UI/neon-button.png");
            if (buttonSprite == null) throw new FileNotFoundException("Missing neon-button.png");
            foreach (var path in Paths)
            {
                if (!File.Exists(path)) throw new FileNotFoundException("Missing launcher scene", path);
                var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                foreach (var image in UnityEngine.Object.FindObjectsByType<Image>(FindObjectsSortMode.None))
                {
                    if (image == null || image.GetComponent<Button>() == null) continue;
                    var caption = image.GetComponentInChildren<Text>(true);
                    if (caption == null || caption.gameObject == null) continue;
                    var label = caption.text;
                    if (!(label.Contains("Lufipukkasztó") || label.Contains("Buborékpukkasztó") ||
                          label.Contains("Gyümölcsszeletelő") || label.Contains("Vakondos"))) continue;
                    image.sprite = buttonSprite;
                    image.type = Image.Type.Sliced;
                    image.color = Color.white;
                    caption.fontStyle = FontStyle.Normal;
                    caption.alignment = TextAnchor.MiddleCenter;
                    caption.resizeTextMaxSize = label.Contains("Lufipukkasztó") ? 31 : 29;
                    foreach (var effect in caption.GetComponents<Shadow>())
                        if (effect != null) UnityEngine.Object.DestroyImmediate(effect);
                    var plate = image.transform.Find("CaptionPlate");
                    if (plate != null) UnityEngine.Object.DestroyImmediate(plate.gameObject);
                }
                foreach (var goName in new [] { "WallGamesLogoArt", "AvatarRow", "BalloonHeroArt" })
                {
                    var go = GameObject.Find(goName);
                    if (go != null) UnityEngine.Object.DestroyImmediate(go);
                }
                var logo = GameObject.Find("Logo");
                if (logo != null) logo.SetActive(true);
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
            if (!string.IsNullOrEmpty(previous) && File.Exists(previous))
                EditorSceneManager.OpenScene(previous, OpenSceneMode.Single);
        }
    }
}

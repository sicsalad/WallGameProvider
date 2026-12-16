using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using WallGames.Games.BalloonPop;

namespace WallGames.EditorTools
{
    internal static class BalloonPopMigration
    {
        public static void Apply()
        {
            const string path="Assets/Scenes/Games/BalloonPop/BalloonMenu.unity";
            if(!File.Exists(path))throw new FileNotFoundException("Missing BalloonMenu scene",path);
            var previous=SceneManager.GetActiveScene().path;
            var scene=EditorSceneManager.OpenScene(path,OpenSceneMode.Single);
            var controller=GameObject.Find("ScreenController");
            if(controller==null)throw new InvalidOperationException("ScreenController not found");
            var launcher=controller.GetComponent<WallGames.Launcher.LauncherScreen>();
            if(launcher!=null)UnityEngine.Object.DestroyImmediate(launcher);
            if(controller.GetComponent<BalloonPopGame>()==null)controller.AddComponent<BalloonPopGame>();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            if(!string.IsNullOrEmpty(previous)&&File.Exists(previous))
                EditorSceneManager.OpenScene(previous,OpenSceneMode.Single);
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace WallGames.EditorTools
{
    public static class WallGamesChanges
    {
        private const string Registry = "ProjectSettings/WallGamesAppliedChanges.json";
        [Serializable] private sealed class RegistryData { public List<string> applied = new List<string>(); }
        private sealed class Change
        {
            public string Id; public string Description; public Action Apply;
            public Change(string id,string description,Action apply) { Id=id;Description=description;Apply=apply; }
        }
        [MenuItem("WallGames/01 - Változtatások érvényesítése",false,1)]
        public static void ApplyPending()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorUtility.DisplayDialog("WallGames","Lépj ki a Play módból!","OK"); return;
            }
            var registry=ReadRegistry();
            var applied=new HashSet<string>(registry.applied,StringComparer.Ordinal);
            int done=0,skipped=0;
            foreach (var change in BuildChanges())
            {
                if (applied.Contains(change.Id)) { skipped++; continue; }
                try
                {
                    Debug.Log("[WallGames] Applying "+change.Id+": "+change.Description);
                    change.Apply();
                    AssetDatabase.SaveAssets();
                    AssetDatabase.Refresh();
                    registry.applied.Add(change.Id);
                    WriteRegistry(registry);
                    applied.Add(change.Id);
                    done++;
                }
                catch(Exception e)
                {
                    Debug.LogError("[WallGames] Failed "+change.Id+"\n"+e);
                    EditorUtility.DisplayDialog("WallGames","Hiba: "+change.Id+"\n"+e.Message,"OK");
                    return;
                }
            }
            EditorUtility.DisplayDialog("WallGames",done==0?
                "Nincs új módosítás. Korábban végrehajtva: "+skipped:
                "Új módosítások: "+done+"\nKorábban végrehajtva: "+skipped,"OK");
        }
        private static IEnumerable<Change> BuildChanges()
        {
            yield return new Change("2026-12-launcher-scenes-v1",
                "Create six editable scenes, generated background and build order",LauncherSceneMigration.Apply);
            yield return new Change("2026-12-launcher-input-camera-v1",
                "Repair Input System UI module and add cameras to launcher scenes",LauncherSceneMigration.RepairInputAndCamera);
            yield return new Change("2026-12-launcher-visual-design-v1",
                "Add neon artwork and upgrade the existing editable scene UI",LauncherSceneMigration.ApplyVisualDesign);
            yield return new Change("2026-12-restore-neon-ui-v1",
                "Restore the previous neon launcher design",LauncherVisualRollback.Apply);
            yield return new Change("2026-12-balloonpop-native-v1",
                "Install native Unity BalloonPop gameplay",BalloonPopMigration.Apply);
        }
        private static RegistryData ReadRegistry()
        {
            if (!File.Exists(Registry)) return new RegistryData();
            var data=JsonUtility.FromJson<RegistryData>(File.ReadAllText(Registry));
            if (data==null || data.applied==null) throw new InvalidDataException("Invalid registry: "+Registry);
            return data;
        }
        private static void WriteRegistry(RegistryData data)
        {
            Directory.CreateDirectory("ProjectSettings");
            var temp=Registry+".tmp";
            File.WriteAllText(temp,JsonUtility.ToJson(data,true));
            if (File.Exists(Registry)) File.Delete(Registry);
            File.Move(temp,Registry);
        }
    }
}

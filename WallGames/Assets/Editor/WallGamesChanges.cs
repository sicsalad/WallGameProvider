using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace WallGames.EditorTools
{
    /// <summary>
    /// Single permanent entry point for one-time, versioned project migrations.
    /// New changes are added to BuildChanges, not to the Unity menu.
    /// </summary>
    public static class WallGamesChanges
    {
        private const string Registry = "ProjectSettings/WallGamesAppliedChanges.json";

        [Serializable]
        private sealed class RegistryData
        {
            public List<string> applied = new List<string>();
        }

        private sealed class Change
        {
            public readonly string Id;
            public readonly string Description;
            public readonly Action Apply;
            public Change(string id, string description, Action apply)
            {
                Id = id;
                Description = description;
                Apply = apply;
            }
        }

        [MenuItem("WallGames/01 - Változtatások érvényesítése", false, 1)]
        public static void ApplyPending()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorUtility.DisplayDialog("WallGames", "Lépj ki a Play módból a változtatások alkalmazásához.", "OK");
                return;
            }

            var registry = ReadRegistry();
            var applied = new HashSet<string>(registry.applied, StringComparer.Ordinal);
            var pending = 0;
            var completed = 0;

            foreach (var change in BuildChanges())
            {
                if (applied.Contains(change.Id))
                    continue;

                pending++;
                try
                {
                    Debug.Log("[WallGames] Applying " + change.Id + ": " + change.Description);
                    change.Apply();
                    AssetDatabase.SaveAssets();
                    AssetDatabase.Refresh();
                    registry.applied.Add(change.Id);
                    applied.Add(change.Id);
                    WriteRegistry(registry);
                    completed++;
                    Debug.Log("[WallGames] Completed: " + change.Id);
                }
                catch (Exception ex)
                {
                    Debug.LogError("[WallGames] Change failed: " + change.Id + "\n" + ex);
                    EditorUtility.DisplayDialog("WallGames", "A módosítás megszakadt: " + change.Id + "\n" + ex.Message + "\nA sikeres korábbi lépések megmaradtak.", "OK");
                    return;
                }
            }

            EditorUtility.DisplayDialog("WallGames",
                pending == 0 ? "Minden változtatás már érvényesítve van. Nem történt módosítás." :
                "Sikeresen érvényesítve: " + completed + " módosítás.",
                "OK");
        }

        private static IEnumerable<Change> BuildChanges()
        {
            // Future releases register immutable migration IDs here.
            // Example:
            // yield return new Change("2026-12-launcher-scenes-v1",
            //     "Create separate launcher scenes", LauncherSceneMigration.Apply);
            yield break;
        }

        private static RegistryData ReadRegistry()
        {
            if (!File.Exists(Registry)) return new RegistryData();
            try
            {
                var data = JsonUtility.FromJson<RegistryData>(File.ReadAllText(Registry));
                return data != null && data.applied != null ? data : new RegistryData();
            }
            catch (Exception ex)
            {
                throw new InvalidDataException("A WallGames változásnapló nem olvasható: " + Registry, ex);
            }
        }

        private static void WriteRegistry(RegistryData data)
        {
            var directory = Path.GetDirectoryName(Registry);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            var temporary = Registry + ".tmp";
            File.WriteAllText(temporary, JsonUtility.ToJson(data, true));
            if (File.Exists(Registry)) File.Delete(Registry);
            File.Move(temporary, Registry);
        }
    }
}

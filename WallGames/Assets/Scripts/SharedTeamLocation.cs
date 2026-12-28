using System;
using System.IO;
using UnityEngine;

namespace WallGames
{
    public static class SharedTeamLocation
    {
        private static bool initialized;
        private static string ManagedRoot
        {
            get
            {
                var configured = Environment.GetEnvironmentVariable("EASYWALL_TEAMS_ROOT");
                if (!string.IsNullOrWhiteSpace(configured)) return configured;
                var root = Directory.GetParent(Application.dataPath)?.Parent;
                if (root != null && File.Exists(Path.Combine(root.FullName, "EasyWall.install")))
                    return Path.Combine(root.FullName, "Data", "MiniGames", "Teams");
                return null;
            }
        }
        public static bool IsManaged => ManagedRoot != null;
        public static string Resolve()
        {
            var legacy = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EasyWall", "MiniGames", "Teams");
            var managed = ManagedRoot;
            if (managed != null) return managed;
            // Ignore older Unity-only defaults; this is the same root as EasyWall in development.
            var custom = PlayerPrefs.GetString("WallGames.TeamsFolderOverride.v2", "");
            return string.IsNullOrWhiteSpace(custom) ? legacy : custom;
        }
        public static void InitializeActiveTeam()
        {
            if (initialized) return;
            initialized = true;
            var team = Environment.GetEnvironmentVariable("EASYWALL_ACTIVE_TEAM");
            if (!string.IsNullOrWhiteSpace(team))
            {
                PlayerPrefs.SetString("WallGames.ActiveTeam", team);
                PlayerPrefs.Save();
            }
        }
    }
}

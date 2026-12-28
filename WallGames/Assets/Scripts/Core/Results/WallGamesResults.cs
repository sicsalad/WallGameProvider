using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using WallGames.Core.Events;

namespace WallGames.Core.Results
{
    [Serializable] public sealed class WallGamePlayerResult { public string name; public int color, points, hits, placement; }
    [Serializable] public sealed class WallGameResult
    {
        public string id, gameName, teamName, mode, completedUtc;
        public int durationSeconds, points, hits;
        public List<WallGamePlayerResult> players = new List<WallGamePlayerResult>();
    }
    public static class WallGamesResults
    {
        public static event Action<WallGameResult> Completed;
        public static WallGameResult Last { get; private set; }
        public static string LastSaveError { get; private set; }
        public static string Folder => global::WallGames.SharedTeamLocation.IsManaged
            ? Path.GetFullPath(Path.Combine(global::WallGames.SharedTeamLocation.Resolve(), "..", "..", "WallGames", "Results"))
            : Path.Combine(Application.persistentDataPath,"Results");
        public static void Submit(WallGameResult result)
        {
            if (result == null) throw new ArgumentNullException(nameof(result));
            result.id = Guid.NewGuid().ToString("N"); result.completedUtc = DateTime.UtcNow.ToString("O");
            Last = result; LastSaveError = "";
            try { Directory.CreateDirectory(Folder); File.WriteAllText(Path.Combine(Folder,result.id+".json"),JsonUtility.ToJson(result,true)); }
            catch(Exception ex) { LastSaveError = ex.Message; Debug.LogError("[WallGames Results] " + ex.Message); }
            Completed?.Invoke(result);
            AppEvents.Publish("game-result",new AppEventArg(result));
        }
        public static List<WallGameResult> ReadAll()
        {
            var list=new List<WallGameResult>();
            if(!Directory.Exists(Folder)) return list;
            foreach(var file in Directory.GetFiles(Folder,"*.json"))
                try { var entry=JsonUtility.FromJson<WallGameResult>(File.ReadAllText(file)); if(entry!=null) list.Add(entry); } catch(Exception ex) { Debug.LogWarning(ex.Message); }
            list.Sort((a,b)=>string.CompareOrdinal(b.completedUtc,a.completedUtc)); return list;
        }
    }
}

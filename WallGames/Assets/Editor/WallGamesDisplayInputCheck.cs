using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using WallGames.Core.Input;
using WallGames.Games;

namespace WallGames.EditorTools
{
    public static class WallGamesDisplayInputCheck
    {
        [MenuItem("WallGames/Ellenőrzés - kijelző és találatok")]
        public static void Run()
        {
            void Check(bool ok, string description)
            {
                if (!ok) throw new InvalidOperationException("WallGames check failed: " + description);
                Debug.Log("[WallGames check] " + description);
            }
            Check(WallHitBridge.TryParseHit("0.25;0.75\r\n", out var hit) &&
                hit == new Vector2(.25f,.75f), "Named Pipe coordinate format");
            Check(!WallHitBridge.TryParseHit("NaN;0.5",out _) &&
                !WallHitBridge.TryParseHit("0.5;Infinity",out _) &&
                !WallHitBridge.TryParseHit("1.1;0.5",out _), "Invalid coordinates rejected");
            foreach (var size in new[] { new Vector2Int(1920,1080), new Vector2Int(3840,2160), new Vector2Int(1024,768) })
            {
                Check(WallHitBridge.DisplayPoint(new Vector2(.5f,.5f), size.x,size.y) ==
                    new Vector2(size.x/2f,size.y/2f), "Center maps to native buffer " + size);
                Check(WallHitBridge.DisplayPoint(new Vector2(0,0), size.x,size.y) ==
                    new Vector2(0,size.y-1), "Top-left maps to valid pixel " + size);
                Check(WallHitBridge.DisplayPoint(new Vector2(1,1), size.x,size.y) ==
                    new Vector2(size.x-1,0), "Bottom-right maps to valid pixel " + size);
            }
            Check(HitTestScreen.MarkerLifetimeSeconds == 30, "Hit markers expire after 30 seconds");
            Check(EditorBuildSettings.scenes.Any(s => s.enabled && s.path == "Assets/Scenes/Games/HitTest.unity"), "Hit test scene in build");
            Debug.Log("[WallGames check] All display/input checks passed.");
        }
    }
}

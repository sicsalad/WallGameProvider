using UnityEngine;
using WallGames.Core.Events;
using WallGames.Core.Input;
using WallGames.Core.Services;

namespace WallGames.Core
{
    public static class WallGamesLifecycle
    {
        private static bool stopping;
        public static bool IsStopping => stopping;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            stopping = false;
            Application.wantsToQuit -= BeforeQuit;
            Application.wantsToQuit += BeforeQuit;
        }

        public static void Quit()
        {
            if (stopping) return;
            Cleanup();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private static void RunCleanup(System.Action action)
        {
            try { action(); } catch (System.Exception ex) { Debug.LogWarning("[WallGames exit] " + ex.Message); }
        }

        private static bool BeforeQuit() { Cleanup(); return true; }

        private static void Cleanup()
        {
            if (stopping) return;
            stopping = true;
            // Stop receiving before allowing Unity to destroy the scene and dispose InputActions.
            RunCleanup(WallHitBridge.Shutdown);
            RunCleanup(InputHandling.Shutdown);
            RunCleanup(AppEvents.ClearAll);
            RunCleanup(ServiceHost.Clear);
            RunCleanup(PlayerPrefs.Save);
        }
    }
}

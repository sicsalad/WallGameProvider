using UnityEngine;
using WallGames.Characters;
using WallGames.Core.Events;
using WallGames.Core.Services;
using WallGames.Core.UI;

namespace WallGames.Core
{
    /// <summary>Initializes the shared input runner and snail UI without manual scene wiring.</summary>
    public sealed class WallGamesBootstrap : MonoBehaviour
    {
        private UIHandler ui;
        private FantasySnail snail;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Initialize()
        {
            Input.InputHandling.EnsureInitialized();
            if (FindFirstObjectByType<WallGamesBootstrap>()) return;
            if (!FindFirstObjectByType<FantasySnail>()) return;
            new GameObject("[WallGamesBootstrap]").AddComponent<WallGamesBootstrap>();
        }
        private void Awake()
        {
            snail = FindFirstObjectByType<FantasySnail>();
            if (!snail) { Destroy(gameObject); return; }
            ui = gameObject.AddComponent<UIHandler>();
        }
        private void OnEnable()
        {
            AppEvents.Subscribe("snail.ui.happy", Happy);
            AppEvents.Subscribe("snail.ui.sad", Sad);
            AppEvents.Subscribe("snail.ui.surprised", Surprised);
            AppEvents.Subscribe("snail.ui.auto", Auto);
            AppEvents.Subscribe("snail.ui.crawl", Crawl);
            AppEvents.Subscribe("snail.ui.reset", Reset);
        }
        private void OnDisable()
        {
            AppEvents.Unsubscribe("snail.ui.happy", Happy);
            AppEvents.Unsubscribe("snail.ui.sad", Sad);
            AppEvents.Unsubscribe("snail.ui.surprised", Surprised);
            AppEvents.Unsubscribe("snail.ui.auto", Auto);
            AppEvents.Unsubscribe("snail.ui.crawl", Crawl);
            AppEvents.Unsubscribe("snail.ui.reset", Reset);
        }
        private static bool GetService(out ISnailControlService s) => ServiceHost.TryGet(out s);
        private void Happy(AppEventArg _) { if (GetService(out var s)) s.SetEmotion(SnailEmotion.Happy); }
        private void Sad(AppEventArg _) { if (GetService(out var s)) s.SetEmotion(SnailEmotion.Sad); }
        private void Surprised(AppEventArg _) { if (GetService(out var s)) s.SetEmotion(SnailEmotion.Surprised); }
        private void Auto(AppEventArg _) { if (snail) snail.demoExpressions = true; }
        private void Crawl(AppEventArg _) { if (snail && GetService(out var s)) s.SetCrawling(!snail.animateCrawling); }
        private void Reset(AppEventArg _)
        {
            if (!snail) return;
            snail.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            snail.SetMoving(false);
        }
    }
}

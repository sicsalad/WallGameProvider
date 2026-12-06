using UnityEngine;
using WallGames.Characters;
using WallGames.Core.Events;

namespace WallGames.Core.Services
{
    public interface ISnailControlService
    {
        void SetEmotion(SnailEmotion emotion);
        void SetCrawling(bool enabled);
        void Move(float distance);
        void Turn(float degrees);
    }

    /// <summary>One entry point for keyboard, UI and future EasyWall input.</summary>
    public sealed class SnailControlService : ISnailControlService
    {
        private readonly FantasySnail snail;
        public SnailControlService(FantasySnail snail) { this.snail = snail; }
        public void SetEmotion(SnailEmotion emotion)
        {
            if (!snail) return;
            snail.SetEmotion(emotion);
            AppEvents.Publish(AppEventType.SnailEmotionChanged, new AppEventArg(emotion));
        }
        public void SetCrawling(bool enabled)
        {
            if (!snail) return;
            snail.animateCrawling = enabled;
            AppEvents.Publish(AppEventType.SnailCrawlToggle, new AppEventArg(enabled));
        }
        public void Move(float distance)
        {
            if (!snail) return;
            var direction = snail.transform.forward;
            if (snail.head && snail.shell)
            {
                direction = snail.head.position - snail.shell.position;
                direction.y = 0f;
                if (direction.sqrMagnitude < .0001f) direction = snail.transform.forward;
            }
            snail.transform.position += direction.normalized * distance;
            AppEvents.Publish(AppEventType.SnailMove, new AppEventArg(distance));
        }
        public void Turn(float degrees)
        {
            if (!snail) return;
            snail.transform.Rotate(Vector3.up, degrees, Space.Self);
            AppEvents.Publish(AppEventType.SnailTurn, new AppEventArg(degrees));
        }
    }

    [DefaultExecutionOrder(-200)]
    public sealed class SnailServiceRegistration : MonoBehaviour
    {
        private ISnailControlService service;
        private void OnEnable()
        {
            var snail = GetComponent<FantasySnail>();
            if (!snail) return;
            service = new SnailControlService(snail);
            ServiceHost.Register<ISnailControlService>(service);
        }
        private void OnDisable()
        {
            if (ServiceHost.TryGet<ISnailControlService>(out var current) && ReferenceEquals(current, service))
                ServiceHost.Unregister<ISnailControlService>();
        }
    }
}

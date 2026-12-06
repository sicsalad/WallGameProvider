using UnityEngine;
using WallGames.Core.Input;
using WallGames.Core.Services;

namespace WallGames.Characters
{
    [RequireComponent(typeof(FantasySnail))]
    public sealed class SnailKeyboardController : MonoBehaviour
    {
        public bool enableKeyboard = true;
        [Min(0f)] public float turnDegreesPerSecond = 130f;
        [Min(0f)] public float movementSpeed = 1.2f;
        private FantasySnail snail;
        private Vector3 startPosition;
        private Quaternion startRotation;

        private void Awake()
        {
            snail = GetComponent<FantasySnail>();
            startPosition = transform.position;
            startRotation = transform.rotation;
        }

        private void OnEnable()
        {
            InputHandling.ActivateInputKey("Digit1", Happy, InputEventTriggerType.Press);
            InputHandling.ActivateInputKey("Digit2", Sad, InputEventTriggerType.Press);
            InputHandling.ActivateInputKey("Digit3", Surprised, InputEventTriggerType.Press);
            InputHandling.ActivateInputKey("Digit4", Auto, InputEventTriggerType.Press);
            InputHandling.ActivateInputKey("Space", ToggleCrawl, InputEventTriggerType.Press);
            InputHandling.ActivateInputKey("R", ResetPosition, InputEventTriggerType.Press);
        }
        private void OnDisable()
        {
            InputHandling.DeactivateInputKey("Digit1", Happy, InputEventTriggerType.Press);
            InputHandling.DeactivateInputKey("Digit2", Sad, InputEventTriggerType.Press);
            InputHandling.DeactivateInputKey("Digit3", Surprised, InputEventTriggerType.Press);
            InputHandling.DeactivateInputKey("Digit4", Auto, InputEventTriggerType.Press);
            InputHandling.DeactivateInputKey("Space", ToggleCrawl, InputEventTriggerType.Press);
            InputHandling.DeactivateInputKey("R", ResetPosition, InputEventTriggerType.Press);
        }
        private bool TryService(out ISnailControlService service)
        {
            service = null;
            if (!enableKeyboard || !snail) return false;
            if (!ServiceHost.TryGet(out service)) service = new SnailControlService(snail);
            return true;
        }
        private void Happy() { if (TryService(out var s)) { s.SetEmotion(SnailEmotion.Happy); Debug.Log("[SnailInput] 1: Happy"); } }
        private void Sad() { if (TryService(out var s)) s.SetEmotion(SnailEmotion.Sad); }
        private void Surprised() { if (TryService(out var s)) s.SetEmotion(SnailEmotion.Surprised); }
        private void Auto() { if (enableKeyboard && snail) snail.demoExpressions = true; }
        private void ToggleCrawl() { if (TryService(out var s)) s.SetCrawling(!snail.animateCrawling); }
        private void ResetPosition()
        {
            if (!enableKeyboard || !snail) return;
            transform.SetPositionAndRotation(startPosition, startRotation);
            snail.SetMoving(false);
        }
        private void Update()
        {
            if (!TryService(out var s)) return;
            float turn = (Down("D") || Down("RightArrow") ? 1f : 0f)
                       - (Down("A") || Down("LeftArrow") ? 1f : 0f);
            float move = (Down("W") || Down("UpArrow") ? 1f : 0f)
                       - (Down("S") || Down("DownArrow") ? 1f : 0f);
            snail.moveForward = false;
            if (turn != 0f) s.Turn(turn * turnDegreesPerSecond * Time.deltaTime);
            if (move != 0f) s.Move(move * movementSpeed * Time.deltaTime);
        }
        private static bool Down(string key) => InputHandling.IsInputKeyPressed(key);
    }
}

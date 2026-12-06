using UnityEngine;
using WallGames.Core.Events;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace WallGames.Characters
{
    /// <summary>Keyboard controls for the Unity snail demo. Does not require Inspector setup.</summary>
    [RequireComponent(typeof(FantasySnail))]
    public sealed class SnailKeyboardController : MonoBehaviour
    {
        public bool enableKeyboard = true;
        [Min(0f)] public float turnDegreesPerSecond = 95f;
        [Min(0f)] public float movementSpeed = .35f;

        private FantasySnail snail;
        private Vector3 startPosition;
        private Quaternion startRotation;

        private void Awake()
        {
            snail = GetComponent<FantasySnail>();
            startPosition = transform.position;
            startRotation = transform.rotation;
        }

        private void Update()
        {
            if (!enableKeyboard || !snail) return;
            if (Pressed(KeyCode.Alpha1)) { snail.SetHappy(); AppEvents.Publish(AppEventType.SnailEmotionChanged, new AppEventArg(SnailEmotion.Happy)); }
            if (Pressed(KeyCode.Alpha2)) { snail.SetSad(); AppEvents.Publish(AppEventType.SnailEmotionChanged, new AppEventArg(SnailEmotion.Sad)); }
            if (Pressed(KeyCode.Alpha3)) { snail.SetSurprised(); AppEvents.Publish(AppEventType.SnailEmotionChanged, new AppEventArg(SnailEmotion.Surprised)); }
            if (Pressed(KeyCode.Alpha4)) snail.demoExpressions = true;
            if (Pressed(KeyCode.Space)) { snail.animateCrawling = !snail.animateCrawling; AppEvents.Publish(AppEventType.SnailCrawlToggle, new AppEventArg(snail.animateCrawling)); }
            if (Pressed(KeyCode.R))
            {
                transform.SetPositionAndRotation(startPosition, startRotation);
                snail.SetMoving(false);
            }

            float turn = (Held(KeyCode.D) || Held(KeyCode.RightArrow) ? 1f : 0f)
                       - (Held(KeyCode.A) || Held(KeyCode.LeftArrow) ? 1f : 0f);
            float advance = (Held(KeyCode.W) || Held(KeyCode.UpArrow) ? 1f : 0f)
                          - (Held(KeyCode.S) || Held(KeyCode.DownArrow) ? 1f : 0f);
            transform.Rotate(0f, turn * turnDegreesPerSecond * Time.deltaTime, 0f, Space.Self);
            // Disable the older automatic forward motion while manually steering.
            snail.moveForward = false;
            transform.Translate(Vector3.forward * (advance * movementSpeed * Time.deltaTime), Space.Self);
        }

        private static bool Pressed(KeyCode key)
        {
#if ENABLE_INPUT_SYSTEM
            var k = Keyboard.current;
            if (k == null) return false;
            switch (key)
            {
                case KeyCode.Alpha1: return k.digit1Key.wasPressedThisFrame;
                case KeyCode.Alpha2: return k.digit2Key.wasPressedThisFrame;
                case KeyCode.Alpha3: return k.digit3Key.wasPressedThisFrame;
                case KeyCode.Alpha4: return k.digit4Key.wasPressedThisFrame;
                case KeyCode.Space: return k.spaceKey.wasPressedThisFrame;
                case KeyCode.R: return k.rKey.wasPressedThisFrame;
                default: return false;
            }
#elif ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetKeyDown(key);
#else
            return false;
#endif
        }

        private static bool Held(KeyCode key)
        {
#if ENABLE_INPUT_SYSTEM
            var k = Keyboard.current;
            if (k == null) return false;
            switch (key)
            {
                case KeyCode.W: return k.wKey.isPressed;
                case KeyCode.A: return k.aKey.isPressed;
                case KeyCode.S: return k.sKey.isPressed;
                case KeyCode.D: return k.dKey.isPressed;
                case KeyCode.UpArrow: return k.upArrowKey.isPressed;
                case KeyCode.DownArrow: return k.downArrowKey.isPressed;
                case KeyCode.LeftArrow: return k.leftArrowKey.isPressed;
                case KeyCode.RightArrow: return k.rightArrowKey.isPressed;
                default: return false;
            }
#elif ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetKey(key);
#else
            return false;
#endif
        }
    }
}

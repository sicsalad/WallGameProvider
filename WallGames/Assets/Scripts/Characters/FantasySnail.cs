using UnityEngine;

namespace WallGames.Characters
{
    /// <summary>Subtle cohesive snail locomotion. All geometry moves together.</summary>
    public sealed class FantasySnail : MonoBehaviour
    {
        public Transform body;
        public Transform head;
        public Transform leftStalk;
        public Transform rightStalk;
        public Transform shell;
        public Transform leftPupil;
        public Transform rightPupil;

        [Min(0f)] public float animationSpeed = 1f;
        [Min(0f)] public float crawlSpeed = .15f;
        public bool moveForward = false;
        public bool animateCrawling = true;
        [Range(0f, .05f)] public float stretchAmount = .018f;
        [Range(0f, 5f)] public float eyeSwayDegrees = 2f;

        private Vector3 restScale;
        private Quaternion leftRest, rightRest;
        private float clock;
        private bool retreating;

        private void Awake()
        {
            restScale = transform.localScale;
            if (leftStalk) leftRest = leftStalk.localRotation;
            if (rightStalk) rightRest = rightStalk.localRotation;
        }

        public void SetRetreat(bool value) => retreating = value;
        public void OnHit() => SetRetreat(true);
        public void OnRelease() => SetRetreat(false);
        public void SetMoving(bool moving) => moveForward = moving;

        private void Update()
        {
            clock += Time.deltaTime * animationSpeed;
            float wave = animateCrawling ? Mathf.Sin(clock * 2.4f) : 0f;
            // Small longitudinal stretch applied to the ENTIRE character:
            // body, shell, head, eyes and mouth never separate.
            float length = 1f + stretchAmount * wave;
            transform.localScale = Vector3.Scale(restScale, new Vector3(1f, length, 1f));
            // No jumping pupils, detached head movement or bouncing shell.
            float swayL = Mathf.Sin(clock * 1.15f) * eyeSwayDegrees;
            float swayR = Mathf.Sin(clock * 1.07f + 1.2f) * eyeSwayDegrees;
            if (leftStalk) leftStalk.localRotation = leftRest * Quaternion.Euler(0, 0, swayL);
            if (rightStalk) rightStalk.localRotation = rightRest * Quaternion.Euler(0, 0, swayR);
            if (moveForward && !retreating)
                transform.Translate(Vector3.forward * (crawlSpeed * Time.deltaTime), Space.Self);
        }
    }
}

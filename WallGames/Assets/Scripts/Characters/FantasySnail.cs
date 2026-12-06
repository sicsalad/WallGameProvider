using UnityEngine;

namespace WallGames.Characters
{
    /// <summary>Lightweight animation controller for the saved FantasySnail prefab.</summary>
    public sealed class FantasySnail : MonoBehaviour
    {
        public Transform body;
        public Transform head;
        public Transform leftStalk;
        public Transform rightStalk;
        public Transform shell;
        public Transform leftPupil;
        public Transform rightPupil;
        public float animationSpeed = 1f;

        private Vector3 headRest;
        private Vector3 bodyRest;
        private Vector3 shellRest;
        private Vector3 leftPupilRest, rightPupilRest;
        private float clock;
        private float retreat;
        private Quaternion headRestRotation, shellRestRotation, leftStalkRestRotation, rightStalkRestRotation;
        private bool isRetreating;

        private void Awake()
        {
            if (head) { headRest = head.localPosition; headRestRotation = head.localRotation; }
            if (body) bodyRest = body.localScale;
            if (shell) { shellRest = shell.localPosition; shellRestRotation = shell.localRotation; }
            if (leftStalk) leftStalkRestRotation = leftStalk.localRotation;
            if (rightStalk) rightStalkRestRotation = rightStalk.localRotation;
            if (leftPupil) leftPupilRest = leftPupil.localPosition;
            if (rightPupil) rightPupilRest = rightPupil.localPosition;
        }

        public void SetRetreat(bool value) => isRetreating = value;
        public void OnHit() => SetRetreat(true);
        public void OnRelease() => SetRetreat(false);

        private void Update()
        {
            clock += Time.deltaTime * animationSpeed;
            retreat = Mathf.MoveTowards(retreat, isRetreating ? 1f : 0f, Time.deltaTime * 2.8f);
            float wave = Mathf.Sin(clock * 3.1f);
            if (body) body.localScale = Vector3.Scale(bodyRest,
                new Vector3(1f + wave * .018f, 1f - wave * .022f, 1f + wave * .015f));
            if (head)
            {
                head.localPosition = headRest + new Vector3(0, -.06f * retreat + .012f * wave, -.08f * retreat);
                head.localRotation = headRestRotation * Quaternion.Euler(0, Mathf.Sin(clock * 1.3f) * 2.5f, 0);
                head.localScale = Vector3.one * (1f - retreat * .08f);
            }
            if (shell) shell.localPosition = shellRest + new Vector3(0, Mathf.Sin(clock * 2f) * .004f, 0);
            if (leftStalk) leftStalk.localRotation = leftStalkRestRotation * Quaternion.Euler(Mathf.Sin(clock * 2f) * 2f, 0, Mathf.Sin(clock * 1.8f) * 3f);
            if (rightStalk) rightStalk.localRotation = rightStalkRestRotation * Quaternion.Euler(Mathf.Sin(clock * 2.2f) * 5f, 0, -Mathf.Sin(clock * 1.9f) * 8f);
            if (leftPupil) leftPupil.localPosition = leftPupilRest + new Vector3(Mathf.Sin(clock * .9f) * .025f, 0, 0);
            if (rightPupil) rightPupil.localPosition = new Vector3(Mathf.Sin(clock * .9f) * .025f, 0, .185f);
        }
    }
}

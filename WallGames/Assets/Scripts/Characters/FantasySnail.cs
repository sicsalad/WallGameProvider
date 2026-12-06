using UnityEngine;

namespace WallGames.Characters
{
    public enum SnailEmotion { Happy, Sad, Surprised }

    public sealed class FantasySnail : MonoBehaviour
    {
        public Transform body, head, leftStalk, rightStalk, shell, leftPupil, rightPupil;
        [Min(0f)] public float animationSpeed = 1f;
        [Min(0f)] public float crawlSpeed = .15f;
        public bool moveForward = false;
        public bool animateCrawling = true;
        [Range(0f, .05f)] public float stretchAmount = .018f;
        [Range(0f, 5f)] public float eyeSwayDegrees = 2f;

        [Header("Expressions")]
        public SnailEmotion emotion = SnailEmotion.Happy;
        public bool demoExpressions = true;
        [Min(1f)] public float expressionInterval = 5f;
        [Range(.5f, 10f)] public float expressionTransitionSpeed = 4f;

        private Transform mouthShape, lipShape, tongueShape;
        private Transform happyMouth, sadMouth, surprisedMouth;
        private Vector3 mouthScale, lipScale, tongueScale;
        private Quaternion lipRotation;
        private float mouthBlend, surpriseBlend;
        private Mesh animatedMesh;
        private Vector3[] originalVertices, vertices;
        private int forwardAxis;
        private float axisMin, axisMax;
        private Quaternion leftRest, rightRest;
        private Vector3 leftPupilRest, rightPupilRest;
        private float clock;
        private bool retreating;

        private void Awake()
        {
            happyMouth = FindDeep(transform, "MouthHappy");
            sadMouth = FindDeep(transform, "MouthSad");
            surprisedMouth = FindDeep(transform, "MouthSurprised");
            mouthShape = FindDeep(transform, "Open smile");
            lipShape = FindDeep(transform, "Smile upper lip");
            tongueShape = FindDeep(transform, "Tongue");
            if (mouthShape) mouthScale = mouthShape.localScale;
            if (lipShape) { lipScale = lipShape.localScale; lipRotation = lipShape.localRotation; }
            if (tongueShape) tongueScale = tongueShape.localScale;
            if (leftPupil) leftPupilRest = leftPupil.localScale;
            if (rightPupil) rightPupilRest = rightPupil.localScale;
            if (leftStalk) leftRest = leftStalk.localRotation;
            if (rightStalk) rightRest = rightStalk.localRotation;
            if (!body) return;
            MeshFilter filter = null;
            foreach (var candidate in body.GetComponentsInChildren<MeshFilter>())
                if (candidate.name == "UnifiedOrganicSkin") { filter = candidate; break; }
            if (!filter || !filter.sharedMesh) return;
            if (!filter.sharedMesh.isReadable)
            {
                Debug.LogWarning("[FantasySnail] Body mesh is not readable. Re-run Setup Imported Blender Model to enable Read/Write.");
                return;
            }
            animatedMesh = Instantiate(filter.sharedMesh);
            animatedMesh.name = "Crawling organic skin (instance)";
            filter.mesh = animatedMesh;
            originalVertices = animatedMesh.vertices;
            vertices = new Vector3[originalVertices.Length];
            Vector3 size = animatedMesh.bounds.size;
            forwardAxis = size.z > size.y ? 2 : 1;
            axisMin = float.PositiveInfinity;
            axisMax = float.NegativeInfinity;
            foreach (var v in originalVertices)
            {
                float value = forwardAxis == 2 ? v.z : v.y;
                axisMin = Mathf.Min(axisMin, value);
                axisMax = Mathf.Max(axisMax, value);
            }
        }

        public void SetRetreat(bool value) => retreating = value;
        public void OnHit() => retreating = true;
        public void OnRelease() => retreating = false;
        public void SetMoving(bool moving) => moveForward = moving;
        public void SetEmotion(SnailEmotion value)
        {
            demoExpressions = false;
            emotion = value;
        }

        public void SetHappy() => SetEmotion(SnailEmotion.Happy);
        public void SetSad() => SetEmotion(SnailEmotion.Sad);
        public void SetSurprised() => SetEmotion(SnailEmotion.Surprised);

        private static Transform FindDeep(Transform parent, string target)
        {
            if (parent.name == target) return parent;
            foreach (Transform child in parent)
            {
                var found = FindDeep(child, target);
                if (found) return found;
            }
            return null;
        }

        private void Update()
        {
            clock += Time.deltaTime * animationSpeed;
            if (demoExpressions)
            {
                int index = Mathf.FloorToInt(clock / Mathf.Max(1f, expressionInterval)) % 3;
                emotion = (SnailEmotion)index;
            }
            if (happyMouth && sadMouth && surprisedMouth)
            {
                happyMouth.gameObject.SetActive(emotion == SnailEmotion.Happy);
                sadMouth.gameObject.SetActive(emotion == SnailEmotion.Sad);
                surprisedMouth.gameObject.SetActive(emotion == SnailEmotion.Surprised);
            }
            float targetSad = emotion == SnailEmotion.Sad ? 1f : 0f;
            float targetSurprise = emotion == SnailEmotion.Surprised ? 1f : 0f;
            mouthBlend = Mathf.MoveTowards(mouthBlend, targetSad, Time.deltaTime * expressionTransitionSpeed);
            surpriseBlend = Mathf.MoveTowards(surpriseBlend, targetSurprise, Time.deltaTime * expressionTransitionSpeed);
            // Change the whole mouth, not just its color. The lip rotates to
            // an inverted arc for sadness; surprise forms a round O mouth.
            if (mouthShape)
            {
                Vector3 target = Vector3.Scale(mouthScale,
                    new Vector3(Mathf.Lerp(1f, .55f, surpriseBlend),
                                1f,
                                Mathf.Lerp(1f - .35f * mouthBlend, 1.65f, surpriseBlend)));
                mouthShape.localScale = Vector3.Lerp(mouthShape.localScale, target, Time.deltaTime * 8f);
            }
            if (lipShape)
            {
                lipShape.localRotation = lipRotation * Quaternion.Euler(mouthBlend * 180f, 0f, 0f);
                lipShape.localScale = Vector3.Scale(lipScale, new Vector3(1f - surpriseBlend * .65f, 1f, 1f));
            }
            if (tongueShape)
                tongueShape.localScale = Vector3.Scale(tongueScale,
                    new Vector3(1f - surpriseBlend * .4f, 1f, 1f - mouthBlend * .6f));
            if (animatedMesh != null && animatedMesh.isReadable && originalVertices != null)
            {
                float span = Mathf.Max(.001f, axisMax - axisMin);
                for (int i = 0; i < originalVertices.Length; i++)
                {
                    Vector3 v = originalVertices[i];
                    float coord = forwardAxis == 2 ? v.z : v.y;
                    float t = Mathf.Clamp01((coord - axisMin) / span);
                    // Wave confined to central body, with fixed ends.
                    float mask = Mathf.Pow(Mathf.Sin(Mathf.PI * t), 2f);
                    float wave = Mathf.Sin(clock * 2.4f - t * Mathf.PI * 3f);
                    float displacement = animateCrawling ? stretchAmount * span * mask * wave : 0f;
                    if (forwardAxis == 2) v.z += displacement;
                    else v.y += displacement;
                    vertices[i] = v;
                }
                animatedMesh.vertices = vertices;
                animatedMesh.RecalculateNormals();
                animatedMesh.RecalculateBounds();
            }
            if (leftStalk)
                leftStalk.localRotation = leftRest * Quaternion.Euler(0, 0,
                    Mathf.Sin(clock * 1.15f) * eyeSwayDegrees);
            if (rightStalk)
                rightStalk.localRotation = rightRest * Quaternion.Euler(0, 0,
                    Mathf.Sin(clock * 1.07f + 1.2f) * eyeSwayDegrees);
            if (leftPupil) leftPupil.localScale = leftPupilRest * (1f + .035f * Mathf.Sin(clock * .83f));
            if (rightPupil) rightPupil.localScale = rightPupilRest * (1f + .035f * Mathf.Sin(clock * .87f + .8f));
            if (moveForward && !retreating)
                transform.Translate(Vector3.forward * (crawlSpeed * Time.deltaTime), Space.Self);
        }

        private void OnDestroy()
        {
            if (animatedMesh) Destroy(animatedMesh);
        }
    }
}

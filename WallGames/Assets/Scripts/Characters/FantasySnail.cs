using UnityEngine;

namespace WallGames.Characters
{
    public sealed class FantasySnail : MonoBehaviour
    {
        public Transform body, head, leftStalk, rightStalk, shell, leftPupil, rightPupil;
        [Min(0f)] public float animationSpeed = 1f;
        [Min(0f)] public float crawlSpeed = .15f;
        public bool moveForward = false;
        public bool animateCrawling = true;
        [Range(0f, .05f)] public float stretchAmount = .018f;
        [Range(0f, 5f)] public float eyeSwayDegrees = 2f;

        private Mesh animatedMesh;
        private Vector3[] originalVertices, vertices;
        private int forwardAxis;
        private float axisMin, axisMax;
        private Quaternion leftRest, rightRest;
        private float clock;
        private bool retreating;

        private void Awake()
        {
            if (leftStalk) leftRest = leftStalk.localRotation;
            if (rightStalk) rightRest = rightStalk.localRotation;
            if (!body) return;
            MeshFilter filter = null;
            foreach (var candidate in body.GetComponentsInChildren<MeshFilter>())
                if (candidate.name == "UnifiedOrganicSkin") { filter = candidate; break; }
            if (!filter || !filter.sharedMesh) return;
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

        private void Update()
        {
            clock += Time.deltaTime * animationSpeed;
            if (animatedMesh != null)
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
            if (moveForward && !retreating)
                transform.Translate(Vector3.forward * (crawlSpeed * Time.deltaTime), Space.Self);
        }

        private void OnDestroy()
        {
            if (animatedMesh) Destroy(animatedMesh);
        }
    }
}

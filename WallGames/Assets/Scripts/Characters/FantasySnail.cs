using UnityEngine;

namespace WallGames.Characters
{
    /// <summary>First procedural fantasy snail prototype. Press Play in the starter scene.</summary>
    public sealed class FantasySnail : MonoBehaviour
    {
        private Transform body, head, eyeLeft, eyeRight, shell;
        private float timeAlive;
        private bool retreating;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (FindFirstObjectByType<FantasySnail>() != null) return;
            var root = new GameObject("FantasySnail");
            root.AddComponent<FantasySnail>();
            SetupCamera();
        }

        private static Material Mat(string name, Color color, float smoothness = .4f)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            var mat = new Material(shader) { name = name, color = color };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", smoothness);
            return mat;
        }

        private static Transform Shape(Transform parent, string name, PrimitiveType type,
            Vector3 position, Vector3 scale, Material material)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = material;
            var collider = go.GetComponent<Collider>();
            if (collider != null) Destroy(collider);
            return go.transform;
        }

        private void Start()
        {
            var orange = Mat("Warm apricot", new Color(1f, .43f, .18f), .55f);
            var belly = Mat("Peach underside", new Color(1f, .72f, .36f));
            var violet = Mat("Iridescent purple", new Color(.40f, .22f, .82f), .75f);
            var turquoise = Mat("Turquoise spiral", new Color(.18f, .86f, .88f), .75f);
            var gold = Mat("Golden trim", new Color(1f, .73f, .18f), .8f);
            var white = Mat("Eye whites", Color.white, .65f);
            var black = Mat("Pupils", new Color(.045f, .035f, .08f), .85f);

            body = Shape(transform, "Soft crawling body", PrimitiveType.Sphere,
                new Vector3(0, .35f, 0), new Vector3(1.25f, .55f, 2.15f), orange);
            Shape(transform, "Foot", PrimitiveType.Sphere,
                new Vector3(0, .16f, 0), new Vector3(1.30f, .27f, 2.18f), belly);
            head = new GameObject("Animated head").transform;
            head.SetParent(transform, false);
            head.localPosition = new Vector3(0, .45f, .88f);
            Shape(head, "Face", PrimitiveType.Sphere, new Vector3(0, .20f, .13f),
                new Vector3(.94f, .91f, .78f), orange);

            eyeLeft = Eye(head, -.34f, orange, white, black);
            eyeRight = Eye(head, .34f, orange, white, black);
            Shape(head, "Smile", PrimitiveType.Sphere, new Vector3(0, .01f, .52f),
                new Vector3(.38f, .055f, .055f), black);

            shell = new GameObject("Animated spiral shell").transform;
            shell.SetParent(transform, false);
            shell.localPosition = new Vector3(0, .89f, -.34f);
            Shape(shell, "Shell body", PrimitiveType.Sphere, Vector3.zero,
                new Vector3(1.52f, 1.65f, 1.45f), violet);
            // Visible raised spiral on both sides of the shell.
            Spiral(shell, -.80f, turquoise, gold, -1);
            Spiral(shell, .80f, turquoise, gold, 1);

            var floor = Shape(transform, "Display ground", PrimitiveType.Cylinder,
                new Vector3(0, -.10f, 0), new Vector3(4.5f, .08f, 4.5f),
                Mat("Meadow", new Color(.18f, .48f, .38f)));
            floor.SetParent(null, true);
            floor.name = "FantasySnail display ground";
        }

        private static Transform Eye(Transform head, float x, Material skin, Material white, Material black)
        {
            var pivot = new GameObject(x < 0 ? "Left eye stalk" : "Right eye stalk").transform;
            pivot.SetParent(head, false);
            pivot.localPosition = new Vector3(x, .48f, .06f);
            Shape(pivot, "Stalk", PrimitiveType.Capsule, new Vector3(0, .35f, 0),
                new Vector3(.12f, .48f, .12f), skin);
            Shape(pivot, "Eyeball", PrimitiveType.Sphere, new Vector3(0, .76f, .08f),
                new Vector3(.38f, .38f, .36f), white);
            Shape(pivot, "Pupil", PrimitiveType.Sphere, new Vector3(0, .75f, .26f),
                new Vector3(.19f, .23f, .10f), black);
            return pivot;
        }

        private static void Spiral(Transform parent, float side, Material accent, Material trim, int direction)
        {
            const int count = 140;
            const int sides = 8;
            var vertices = new Vector3[(count + 1) * (sides + 1)];
            var triangles = new int[count * sides * 6];
            for (int i = 0; i <= count; i++)
            {
                float t = i / (float)count;
                float angle = t * Mathf.PI * 4.3f;
                float radius = .07f + .60f * t;
                var center = new Vector3(side, Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius);
                float thickness = .035f + .055f * t;
                for (int j = 0; j <= sides; j++)
                {
                    float a = j * Mathf.PI * 2f / sides;
                    vertices[i * (sides + 1) + j] = center +
                        new Vector3(Mathf.Cos(a) * thickness * direction,
                            Mathf.Sin(a) * thickness, 0);
                }
            }
            int k = 0;
            for (int i = 0; i < count; i++)
                for (int j = 0; j < sides; j++)
                {
                    int a = i * (sides + 1) + j, b = a + sides + 1;
                    triangles[k++] = a; triangles[k++] = b; triangles[k++] = a + 1;
                    triangles[k++] = a + 1; triangles[k++] = b; triangles[k++] = b + 1;
                }
            var mesh = new Mesh { name = "Spiral ridge", vertices = vertices, triangles = triangles };
            mesh.RecalculateNormals();
            var go = new GameObject(side < 0 ? "Left spiral" : "Right spiral");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = accent;
        }

        private static void SetupCamera()
        {
            var camera = Camera.main;
            if (camera == null)
            {
                var obj = new GameObject("FantasySnail Camera");
                camera = obj.AddComponent<Camera>();
                obj.tag = "MainCamera";
            }
            camera.transform.position = new Vector3(4.2f, 2.8f, 5.3f);
            camera.transform.LookAt(new Vector3(0, .7f, 0));
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.12f, .19f, .27f);
            if (FindFirstObjectByType<Light>() == null)
            {
                var light = new GameObject("FantasySnail Sun").AddComponent<Light>();
                light.type = LightType.Directional;
                light.intensity = 1.6f;
                light.transform.rotation = Quaternion.Euler(45, -35, 0);
            }
        }

        private void Update()
        {
            timeAlive += Time.deltaTime;
            #if ENABLE_INPUT_SYSTEM
            if (UnityEngine.InputSystem.Keyboard.current != null &&
                UnityEngine.InputSystem.Keyboard.current.spaceKey.wasPressedThisFrame) retreating = !retreating;
#elif ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.Space)) retreating = !retreating;
#endif
            if (body == null) return;
            float wave = Mathf.Sin(timeAlive * 3f);
            body.localScale = new Vector3(1.25f + wave * .025f, .55f, 2.15f - wave * .045f);
            head.localRotation = Quaternion.Euler(0, Mathf.Sin(timeAlive * 1.4f) * 7f, 0);
            head.localScale = Vector3.Lerp(head.localScale,
                retreating ? new Vector3(.6f, .6f, .6f) : Vector3.one, Time.deltaTime * 5f);
            eyeLeft.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(timeAlive * 2.3f) * 9f);
            eyeRight.localRotation = Quaternion.Euler(0, 0, -Mathf.Sin(timeAlive * 2.1f) * 9f);
            shell.localRotation = Quaternion.Euler(Mathf.Sin(timeAlive * 2f) * 2f, 0, 0);
            transform.rotation = Quaternion.Euler(0, Mathf.Sin(timeAlive * .4f) * 14f, 0);
        }
    }
}

#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using WallGames.Characters;

namespace WallGames.EditorTools
{
    /// <summary>Builds persistent meshes, materials and a reusable prefab. No Blender required.</summary>
    public static class FantasySnailBuilder
    {
        private const string Root = "Assets/Characters/FantasySnail";
        private const string MeshDir = Root + "/Meshes";
        private const string MatDir = Root + "/Materials";
        private const string PrefabPath = Root + "/FantasySnail.prefab";

        [MenuItem("WallGames/Fantasy Snail/Generate Prefab and Place in Scene")]
        public static void Generate()
        {
            Ensure(Root); Ensure(MeshDir); Ensure(MatDir);
            var apricot = MaterialAsset("ApricotSkin", new Color(1f, .43f, .20f), .45f);
            var cream = MaterialAsset("WarmCream", new Color(1f, .76f, .44f), .55f);
            var plum = MaterialAsset("RoyalViolet", new Color(.36f, .17f, .70f), .78f);
            var teal = MaterialAsset("LagoonTurquoise", new Color(.13f, .82f, .80f), .78f);
            var gold = MaterialAsset("HoneyGold", new Color(1f, .67f, .15f), .72f);
            var ivory = MaterialAsset("IvoryEyes", new Color(1f, .97f, .88f), .65f);
            var iris = MaterialAsset("EmeraldIris", new Color(.08f, .46f, .42f), .78f);
            var pupil = MaterialAsset("MidnightPupil", new Color(.035f, .025f, .065f), .82f);
            var shine = MaterialAsset("EyeSparkle", Color.white, .92f);
            var blush = MaterialAsset("RosyCheeks", new Color(.95f, .25f, .28f), .55f);

            var root = new GameObject("FantasySnail");
            var controller = root.AddComponent<FantasySnail>();

            // Smooth sculpted body: cross-section varies along the length.
            var body = MeshObject(root.transform, "OrganicBody", BodyMesh(), apricot);
            body.localPosition = new Vector3(0, .28f, 0);
            controller.body = body;
            Ellipsoid(root.transform, "SoftFoot", new Vector3(0, .16f, 0), new Vector3(1.30f, .24f, 2.40f), cream);

            var head = new GameObject("AnimatedHead").transform;
            head.SetParent(root.transform, false);
            head.localPosition = new Vector3(0, .53f, .89f);
            controller.head = head;
            Ellipsoid(head, "CheerfulFace", new Vector3(0, .18f, .07f), new Vector3(.94f, .87f, .81f), apricot);
            Ellipsoid(head, "LeftCheek", new Vector3(-.36f, .08f, .39f), new Vector3(.18f, .11f, .09f), blush);
            Ellipsoid(head, "RightCheek", new Vector3(.36f, .08f, .39f), new Vector3(.18f, .11f, .09f), blush);
            // Curved smile as a fine tube, not a straight black line.
            var smilePoints = new Vector3[21];
            for (int i = 0; i < smilePoints.Length; i++)
            {
                float u = (i / 20f) * 2f - 1f;
                smilePoints[i] = new Vector3(u * .24f, -.06f + .11f * u * u, .475f - .05f * u * u);
            }
            MeshObject(head, "CurvedSmile", TubeMesh(smilePoints, .021f, 9), pupil);

            controller.leftStalk = Eye(head, -.32f, apricot, ivory, iris, pupil, shine, out var lp);
            controller.rightStalk = Eye(head, .32f, apricot, ivory, iris, pupil, shine, out var rp);
            controller.leftPupil = lp; controller.rightPupil = rp;

            var shell = new GameObject("AnimatedShell").transform;
            shell.SetParent(root.transform, false);
            shell.localPosition = new Vector3(0, .90f, -.34f);
            controller.shell = shell;
            // A real volumetric coiled tube with increasing radius, rather than a sphere.
            var coil = MeshObject(shell, "VolumetricCoiledShell", ShellMesh(), plum);
            coil.localRotation = Quaternion.Euler(0, 0, 90);
            // Gold edging follows the visible outer coil.
            var edge = new Vector3[150];
            for (int i = 0; i < edge.Length; i++)
            {
                float t = i / (float)(edge.Length - 1);
                float a = t * Mathf.PI * 3.8f;
                float r = .09f + .46f * t;
                edge[i] = new Vector3(.70f, Mathf.Sin(a) * r, Mathf.Cos(a) * r);
            }
            MeshObject(shell, "GoldenSpiralRelief", TubeMesh(edge, .044f, 10), gold);
            var other = new Vector3[edge.Length];
            for (int i = 0; i < edge.Length; i++) other[i] = new Vector3(-edge[i].x, edge[i].y, edge[i].z);
            MeshObject(shell, "GoldenSpiralReliefBack", TubeMesh(other, .044f, 10), teal);

            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (existing != null) AssetDatabase.DeleteAsset(PrefabPath);
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            if (prefab == null) { Debug.LogError("FantasySnail prefab could not be saved."); return; }

            foreach (var old in Object.FindObjectsByType<FantasySnail>(FindObjectsSortMode.None))
                Object.DestroyImmediate(old.gameObject);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            instance.transform.position = Vector3.zero;
            Selection.activeGameObject = instance;
            SetupCameraAndLight();
            EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            Debug.Log("FantasySnail prefab generated and placed in the active scene. Save the scene (Ctrl+S).");
        }

        private static void Ensure(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = Path.GetDirectoryName(path).Replace('\\', '/');
            Ensure(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        private static Material MaterialAsset(string name, Color color, float smoothness)
        {
            var path = MatDir + "/" + name + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit");
                if (!shader) shader = Shader.Find("Standard");
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.color = color;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Transform MeshObject(Transform parent, string name, Mesh mesh, Material material)
        {
            string path = MeshDir + "/" + name + ".asset";
            var previous = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (previous != null) AssetDatabase.DeleteAsset(path);
            mesh.name = name;
            AssetDatabase.CreateAsset(mesh, path);
            var obj = new GameObject(name);
            obj.transform.SetParent(parent, false);
            obj.AddComponent<MeshFilter>().sharedMesh = mesh;
            obj.AddComponent<MeshRenderer>().sharedMaterial = material;
            return obj.transform;
        }

        private static Transform Ellipsoid(Transform parent, string name, Vector3 position, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = scale;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go.transform;
        }

        private static Transform Eye(Transform head, float x, Material skin, Material white,
            Material iris, Material black, Material glint, out Transform pupil)
        {
            var pivot = new GameObject(x < 0 ? "LeftAnimatedStalk" : "RightAnimatedStalk").transform;
            pivot.SetParent(head, false);
            pivot.localPosition = new Vector3(x, .48f, -.04f);
            var stalkPoints = new Vector3[12];
            for (int i = 0; i < stalkPoints.Length; i++)
            {
                float t = i / 11f;
                stalkPoints[i] = new Vector3(x < 0 ? -.07f * t : .07f * t, .02f + t * .70f, 0);
            }
            MeshObject(pivot, x < 0 ? "LeftCurvedStalk" : "RightCurvedStalk",
                TubeMesh(stalkPoints, .085f, 12), skin);
            Ellipsoid(pivot, "EyeWhite", new Vector3(0, .78f, .07f), new Vector3(.43f, .42f, .40f), white);
            Ellipsoid(pivot, "Iris", new Vector3(0, .78f, .268f), new Vector3(.25f, .27f, .095f), iris);
            pupil = Ellipsoid(pivot, "AnimatedPupil", new Vector3(0, .78f, .34f), new Vector3(.135f, .18f, .055f), black);
            Ellipsoid(pivot, "EyeGlint", new Vector3(-.06f, .86f, .389f), new Vector3(.065f, .07f, .026f), glint);
            return pivot;
        }

        private static Mesh BodyMesh()
        {
            const int rings = 34, sides = 28;
            var verts = new Vector3[(rings + 1) * (sides + 1)];
            var uv = new Vector2[verts.Length];
            var triangles = new int[rings * sides * 6];
            for (int i = 0; i <= rings; i++)
            {
                float t = i / (float)rings;
                float z = Mathf.Lerp(-1.16f, 1.18f, t);
                float width = (.22f + .49f * Mathf.Sin(Mathf.PI * Mathf.Pow(t, .7f))) *
                              Mathf.SmoothStep(0f, 1f, Mathf.Min(1f, (1f - t) * 14f));
                float height = .24f + .13f * Mathf.Sin(t * Mathf.PI);
                for (int j = 0; j <= sides; j++)
                {
                    float a = j * Mathf.PI * 2f / sides;
                    int index = i * (sides + 1) + j;
                    verts[index] = new Vector3(Mathf.Cos(a) * width, Mathf.Sin(a) * height, z);
                    uv[index] = new Vector2(j / (float)sides, t);
                }
            }
            FillTris(triangles, rings, sides);
            return Finish(verts, uv, triangles);
        }

        private static Mesh ShellMesh()
        {
            const int rings = 220, sides = 24;
            var verts = new Vector3[(rings + 1) * (sides + 1)];
            var uv = new Vector2[verts.Length];
            var tris = new int[rings * sides * 6];
            for (int i = 0; i <= rings; i++)
            {
                float t = i / (float)rings;
                float angle = t * Mathf.PI * 4.2f;
                float radius = .05f + t * .52f;
                float tube = .035f + t * .38f;
                Vector3 center = new Vector3(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius, -.13f * t);
                Vector3 radial = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0);
                for (int j = 0; j <= sides; j++)
                {
                    float a = j * Mathf.PI * 2f / sides;
                    int index = i * (sides + 1) + j;
                    verts[index] = center + radial * (Mathf.Cos(a) * tube) + Vector3.forward * (Mathf.Sin(a) * tube);
                    uv[index] = new Vector2(j / (float)sides, t * 4f);
                }
            }
            FillTris(tris, rings, sides);
            return Finish(verts, uv, tris);
        }

        private static Mesh TubeMesh(Vector3[] path, float radius, int sides)
        {
            int rings = path.Length - 1;
            var verts = new Vector3[path.Length * (sides + 1)];
            var uv = new Vector2[verts.Length];
            var tris = new int[rings * sides * 6];
            for (int i = 0; i < path.Length; i++)
            {
                Vector3 tangent = (path[Mathf.Min(i + 1, rings)] - path[Mathf.Max(0, i - 1)]).normalized;
                Vector3 refAxis = Mathf.Abs(Vector3.Dot(tangent, Vector3.up)) > .95f ? Vector3.forward : Vector3.up;
                Vector3 right = Vector3.Cross(tangent, refAxis).normalized;
                Vector3 up = Vector3.Cross(tangent, right).normalized;
                for (int j = 0; j <= sides; j++)
                {
                    float a = j * Mathf.PI * 2f / sides;
                    int k = i * (sides + 1) + j;
                    verts[k] = path[i] + radius * (Mathf.Cos(a) * right + Mathf.Sin(a) * up);
                    uv[k] = new Vector2(j / (float)sides, i / (float)rings);
                }
            }
            FillTris(tris, rings, sides);
            return Finish(verts, uv, tris);
        }

        private static void FillTris(int[] tris, int rings, int sides)
        {
            int k = 0;
            for (int i = 0; i < rings; i++)
                for (int j = 0; j < sides; j++)
                {
                    int a = i * (sides + 1) + j, b = a + sides + 1;
                    tris[k++] = a; tris[k++] = a + 1; tris[k++] = b;
                    tris[k++] = a + 1; tris[k++] = b + 1; tris[k++] = b;
                }
        }

        private static Mesh Finish(Vector3[] verts, Vector2[] uv, int[] tris)
        {
            var mesh = new Mesh();
            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.vertices = verts; mesh.uv = uv; mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void SetupCameraAndLight()
        {
            var camera = Camera.main;
            if (!camera)
            {
                var go = new GameObject("FantasySnailCamera");
                go.tag = "MainCamera";
                camera = go.AddComponent<Camera>();
            }
            camera.transform.position = new Vector3(3.8f, 2.5f, 4.8f);
            camera.transform.LookAt(new Vector3(0, .65f, 0));
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.12f, .19f, .27f);
            if (!Object.FindFirstObjectByType<Light>())
            {
                var sun = new GameObject("FantasySnailSun").AddComponent<Light>();
                sun.type = LightType.Directional;
                sun.intensity = 1.6f;
                sun.transform.rotation = Quaternion.Euler(45, -35, 0);
            }
        }
    }
}
#endif

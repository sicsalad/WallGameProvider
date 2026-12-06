#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;

namespace WallGames.EditorTools
{
    /// <summary>Generates persistent PNG textures and material assets and assigns them to the imported snail.</summary>
    public static class SnailTextureBuilder
    {
        private const string Folder = "Assets/Characters/FantasySnail/Textures";
        private const string PrefabPath = "Assets/Characters/FantasySnail/FantasySnailBlender.prefab";
        private const int Size = 1024;

        [MenuItem("WallGames/Fantasy Snail/Generate and Apply Textures")]
        public static void GenerateAndApply()
        {
            GenerateTextures();
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (!asset)
            {
                Debug.LogWarning("Snail textures generated. Run Setup Imported Blender Model to create the prefab.");
                return;
            }
            var root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                ApplyTo(root);
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                AssetDatabase.SaveAssets();
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            Debug.Log("Snail PNG textures and materials saved to prefab.");
        }

        public static void GenerateTextures()
        {
            Directory.CreateDirectory(Folder);
            SaveTexture("SnailSkin.png", false);
            SaveTexture("SnailShell.png", true);
            SaveNormal("SnailSkinNormal.png", false);
            SaveNormal("SnailShellNormal.png", true);
            AssetDatabase.Refresh();
            MakeMaterial("SnailSkin.mat", "SnailSkin.png", "SnailSkinNormal.png", .38f);
            MakeMaterial("SnailShell.mat", "SnailShell.png", "SnailShellNormal.png", .45f);
            for (int i = 0; i < 3; i++)
            {
                string name = new[] { "Happy", "Sad", "Surprised" }[i];
                SaveHeadExpression(name, i);
                MakeMaterial("SnailHead" + name + ".mat", "SnailHead" + name + ".png", "SnailSkinNormal.png", .38f); 

            }
            AssetDatabase.SaveAssets();
        }

        public static void ApplyTo(GameObject root)
        {
            var skin = AssetDatabase.LoadAssetAtPath<Material>(Folder + "/SnailSkin.mat");
            var shell = AssetDatabase.LoadAssetAtPath<Material>(Folder + "/SnailShell.mat");
            if (!skin || !shell) { Debug.LogError("Generate textures first."); return; }
            int assigned = 0;
            foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                Material material = null;
                if (renderer.name.Contains("UnifiedOrganicSkin")) material = skin;
                if (renderer.name.Contains("Single continuous conical shell coil")) material = shell;
                if (!material) continue;
                var meshFilter = renderer.GetComponent<MeshFilter>();
                if (!meshFilter || !meshFilter.sharedMesh || meshFilter.sharedMesh.uv.Length == 0)
                {
                    Debug.LogWarning("Mesh has no UV coordinates: " + renderer.name + ". Regenerate FBX with updated Blender script.");
                    continue;
                }
                var materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++) materials[i] = material;
                if (renderer.name.Contains("UnifiedOrganicSkin"))
                {
                    if (materials.Length < 2) { Debug.LogError("Head material slot missing. Regenerate FBX."); continue; }
                    int faceSlot = FindFaceSubmesh(meshFilter.sharedMesh);
                    materials[faceSlot] = AssetDatabase.LoadAssetAtPath<Material>(Folder + "/SnailHeadHappy.mat");
                    Debug.Log("[SnailUV] Face submesh=" + faceSlot + ", triangles=" + (meshFilter.sharedMesh.GetTriangles(faceSlot).Length / 3));
                }
                renderer.sharedMaterials = materials;
                assigned++;
            }
            Debug.Log("Textured snail mesh renderers: " + assigned);
        }

        public static int FindFaceSubmesh(Mesh mesh)
        {
            // Blender selects roughly 607 face polygons, while the rest of the
            // continuous body is much larger. FBX may reorder material slots.
            // Never assume the face is material slot 1 after Unity import.
            int best = -1;
            int smallest = int.MaxValue;
            for (int i = 0; i < mesh.subMeshCount; i++)
            {
                int count = mesh.GetTriangles(i).Length;
                if (count > 0 && count < smallest)
                {
                    smallest = count;
                    best = i;
                }
            }
            return Mathf.Max(0, best);
        }

        private static void SaveHeadExpression(string name, int mode)
        {
            var skin = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            skin.LoadImage(File.ReadAllBytes(Folder + "/SnailSkin.png"));
            var pixels = skin.GetPixels();
            int size = skin.width;
            Color ink = new Color(.055f, .025f, .025f, 1f);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = (x + .5f) / size, v = (y + .5f) / size;
                float px = (u - .43f) / .175f;
                float py = (v - .48f) / .12f;
                float distance;
                if (mode == 2)
                    distance = Mathf.Abs(Mathf.Sqrt(px * px / .32f + py * py / .75f) - 1f) * .19f;
                else
                {
                    float curve = (mode == 0 ? 1f : -1f) * (.72f * px * px - .28f);
                    distance = Mathf.Abs(py - curve);
                }
                float alpha = Mathf.Clamp01((.12f - distance) * 22f);
                if (mode != 2) alpha *= Mathf.Clamp01((1.0f - Mathf.Abs(px)) * 14f);
                pixels[y * size + x] = Color.Lerp(pixels[y * size + x], ink, alpha);
            }
            skin.SetPixels(pixels);
            skin.Apply();
            File.WriteAllBytes(Folder + "/SnailHead" + name + ".png", skin.EncodeToPNG());
            Object.DestroyImmediate(skin);
            AssetDatabase.ImportAsset(Folder + "/SnailHead" + name + ".png", ImportAssetOptions.ForceUpdate);
        }

        private static void MakeMaterial(string name, string png, string normalPng, float smoothness)
        {
            string path = Folder + "/" + name;
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material)
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit");
                if (!shader) shader = Shader.Find("Standard");
                if (!shader) { Debug.LogError("No compatible Lit shader found."); return; }
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(Folder + "/" + png);
            var normal = AssetDatabase.LoadAssetAtPath<Texture2D>(Folder + "/" + normalPng);
            if (material.HasProperty("_BumpMap"))
            {
                material.SetTexture("_BumpMap", normal);
                material.SetFloat("_BumpScale", .35f);
                material.EnableKeyword("_NORMALMAP");
            }
            if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", texture);
            if (material.HasProperty("_MainTex")) material.SetTexture("_MainTex", texture);
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", Color.white);
            if (material.HasProperty("_Color")) material.SetColor("_Color", Color.white);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
            if (material.HasProperty("_Glossiness")) material.SetFloat("_Glossiness", smoothness);
            EditorUtility.SetDirty(material);
        }

        private static void SaveTexture(string name, bool isShell)
        {
            var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false, false);
            var pixels = new Color[Size * Size];
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float u = (float)x / Size, v = (float)y / Size;
                float coarse = Fractal(u * 7f, v * 7f, 4);
                float fine = Fractal(u * 57f, v * 57f, 3);
                Color color;
                if (isShell)
                {
                    float streaks = Mathf.Sin((u * 30f + coarse * .15f) * 6.283185f);
                    float bands = Mathf.Sin((u * 4f + coarse * .12f) * 6.283185f);
                    float mix = Mathf.Clamp01(.49f + .08f * streaks + .12f * bands + .14f * (fine - .5f));
                    color = Color.Lerp(new Color(.29f,.075f,.038f), new Color(.90f,.44f,.18f), mix);
                }
                else
                {
                    float spots = Mathf.Pow(Mathf.Clamp01(Fractal(u * 23f, v * 23f, 3) - .52f) * 4f, 2.4f);
                    float mix = Mathf.Clamp01(.70f + .16f * (fine - .5f) - .42f * spots);
                    color = Color.Lerp(new Color(.20f,.38f,.065f), new Color(.75f,.86f,.36f), mix);
                }
                pixels[y * Size + x] = color;
            }
            texture.SetPixels(pixels);
            texture.Apply();
            File.WriteAllBytes(Folder + "/" + name, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
        }

        private static void SaveNormal(string name, bool shell)
        {
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            var pixels = new Color[Size * Size];
            float step = 1f / Size;
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float u = (float)x / Size, v = (float)y / Size;
                float dx = Relief(u + step, v, shell) - Relief(u - step, v, shell);
                float dy = Relief(u, v + step, shell) - Relief(u, v - step, shell);
                Vector3 n = new Vector3(-dx * 10f, -dy * 10f, 1f).normalized;
                pixels[y * Size + x] = new Color(n.x * .5f + .5f, n.y * .5f + .5f, n.z * .5f + .5f, 1f);
            }
            tex.SetPixels(pixels);
            tex.Apply();
            File.WriteAllBytes(Folder + "/" + name, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(Folder + "/" + name, ImportAssetOptions.ForceUpdate);
            var importer = AssetImporter.GetAtPath(Folder + "/" + name) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = TextureImporterType.NormalMap;
                importer.sRGBTexture = false;
                importer.SaveAndReimport();
            }
        }

        private static float Relief(float u, float v, bool shell)
        {
            float grain = Fractal(u * 80f, v * 80f, 3) - .5f;
            if (!shell) return grain * .22f + (Fractal(u * 20f, v * 20f, 3) - .5f) * .16f;
            float drift = (Fractal(u * 4f, v * 4f, 3) - .5f) * .10f;
            return .22f * Mathf.Sin((u * 30f + drift) * Mathf.PI * 2f) + .12f * grain;
        }

        private static float Fractal(float x, float y, int octaves)
        {
            float sum = 0, amp = .5f, total = 0;
            for (int i = 0; i < octaves; i++)
            {
                sum += Mathf.PerlinNoise(x, y) * amp;
                total += amp;
                x *= 2.03f; y *= 2.03f; amp *= .5f;
            }
            return sum / total;
        }
    }
}
#endif

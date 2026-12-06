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
                renderer.sharedMaterials = materials;
                assigned++;
            }
            Debug.Log("Textured snail mesh renderers: " + assigned);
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

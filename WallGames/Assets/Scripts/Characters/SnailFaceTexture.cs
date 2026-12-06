using UnityEngine;

namespace WallGames.Characters
{
    /// <summary>Transparent texture decal for cartoon mouth expressions; no thick 3D mouth tubes.</summary>
    public sealed class SnailFaceTexture : MonoBehaviour
    {
        private const int Size = 256;
        private GameObject decal;
        private Material material;
        private Texture2D[] textures;
        private FantasySnail snail;
        private SnailEmotion previous = (SnailEmotion)(-1);

        private void Start()
        {
            snail = GetComponent<FantasySnail>();
            if (!snail || !snail.head) return;
            foreach (var name in new[] { "MouthHappy", "MouthSad", "MouthSurprised", "Open smile", "Smile upper lip", "Tongue" })
            {
                var old = Find(snail.head, name);
                if (old) old.gameObject.SetActive(false);
            }
            decal = GameObject.CreatePrimitive(PrimitiveType.Quad);
            decal.name = "Textured facial expression";
            Destroy(decal.GetComponent<Collider>());
            decal.transform.SetParent(transform, true);
            decal.transform.position = transform.position;
            decal.transform.rotation = Quaternion.identity;
            decal.transform.localScale = new Vector3(.56f, .30f, 1f);
            var shader = Shader.Find("Sprites/Default");
            if (!shader) shader = Shader.Find("Unlit/Transparent");
            material = new Material(shader);
            if (!shader) { Debug.LogError("[SnailFaceTexture] No transparent shader available."); return; }
            material.SetOverrideTag("RenderType", "Transparent");
            if (material.HasProperty("_Cull")) material.SetFloat("_Cull", 0f);
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            if (material.HasProperty("_Surface"))
            {
                material.SetFloat("_Surface", 1f);
                material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                material.SetFloat("_ZWrite", 0f);
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            }
            decal.GetComponent<MeshRenderer>().sharedMaterial = material;
            Debug.Log("[SnailFaceTexture] Camera-facing diagnostic mouth decal initialized.");
            textures = new[] { MakeTexture(0), MakeTexture(1), MakeTexture(2) };
        }

        private void LateUpdate()
        {
            if (!decal || !snail) return;
            var camera = Camera.main;
            if (camera)
            {
                // Use rendered world-space bounds, not imported FBX pivot coordinates.
                // FBX pivots may carry scale/axis conversions and be far from visible geometry.
                MeshRenderer skin = null;
                foreach (var renderer in GetComponentsInChildren<MeshRenderer>())
                {
                    if (renderer.name.Contains("UnifiedOrganicSkin"))
                    {
                        skin = renderer;
                        break;
                    }
                }
                if (skin)
                {
                    var bounds = skin.bounds;
                    var towardCamera = (camera.transform.position - bounds.center).normalized;
                    // Place the smile on the front-visible side of the upper body.
                    var anchor = bounds.center + Vector3.up * (bounds.extents.y * .38f);
                    decal.transform.position = anchor + towardCamera * (bounds.extents.magnitude * .85f);
                    decal.transform.rotation = Quaternion.LookRotation(-towardCamera, camera.transform.up);
                    float faceSize = Mathf.Max(.12f, Mathf.Min(bounds.size.x, bounds.size.y) * .32f);
                    decal.transform.localScale = new Vector3(faceSize, faceSize * .55f, 1f);
                }
            }
            if (previous == snail.emotion) return;
            previous = snail.emotion;
            var tex = textures[Mathf.Clamp((int)previous, 0, 2)];
            if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", tex);
            if (material.HasProperty("_MainTex")) material.SetTexture("_MainTex", tex);
            if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", tex);
        }

        private static Texture2D MakeTexture(int mode)
        {
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            var pixels = new Color[Size * Size];
            var ink = new Color(.07f, .035f, .025f, 1f);
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float u = (x - Size * .5f) / (Size * .5f);
                float v = (y - Size * .5f) / (Size * .5f);
                float distance;
                if (mode == 2)
                    distance = Mathf.Abs(Mathf.Sqrt((u / .26f) * (u / .26f) + (v / .65f) * (v / .65f)) - 1f) * .26f;
                else
                {
                    float curve = (mode == 0 ? 1f : -1f) * (.75f * u * u - .35f);
                    distance = Mathf.Abs(v - curve);
                }
                float alpha = Mathf.Clamp01((.085f - distance) * 55f);
                if (mode != 2) alpha *= Mathf.Clamp01((1.02f - Mathf.Abs(u)) * 30f);
                pixels[y * Size + x] = new Color(ink.r, ink.g, ink.b, alpha);
            }
            tex.SetPixels(pixels);
            tex.Apply();
            return tex;
        }

        private static Transform Find(Transform parent, string name)
        {
            if (parent.name == name) return parent;
            foreach (Transform child in parent)
            {
                var result = Find(child, name);
                if (result) return result;
            }
            return null;
        }

        private void OnDestroy()
        {
            if (textures != null) foreach (var tex in textures) if (tex) Destroy(tex);
            if (material) Destroy(material);
        }
    }
}

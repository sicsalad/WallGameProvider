using UnityEngine;

namespace WallGames.Characters
{
    /// <summary>Changes the material of the face region of the continuous body mesh.</summary>
    public sealed class SnailFaceTexture : MonoBehaviour
    {
        private FantasySnail snail;
        private MeshRenderer skinRenderer;
        private Material[] expressions;
        private SnailEmotion previous = (SnailEmotion)(-1);

        private void Start()
        {
            snail = GetComponent<FantasySnail>();
            if (!snail) return;
            foreach (var renderer in GetComponentsInChildren<MeshRenderer>(true))
                if (renderer.name.Contains("UnifiedOrganicSkin")) { skinRenderer = renderer; break; }
            if (!skinRenderer || skinRenderer.sharedMaterials.Length < 2)
            {
                Debug.LogError("[SnailFaceTexture] Head material slot missing. Run GenerateSnail.ps1 then Setup Imported Blender Model.");
                enabled = false;
                return;
            }
            expressions = new[]
            {
                Resources.Load<Material>("FantasySnail/HeadHappy"),
                Resources.Load<Material>("FantasySnail/HeadSad"),
                Resources.Load<Material>("FantasySnail/HeadSurprised")
            };
            // The importer assigns the happy material. Other variants are loaded
            // from persistent material assets via the editor-generated Resources copies.
            if (!expressions[0] || !expressions[1] || !expressions[2])
            {
                Debug.LogError("[SnailFaceTexture] Expression materials missing from Resources/FantasySnail.");
                enabled = false;
            }
        }

        private void LateUpdate()
        {
            if (!enabled || !skinRenderer || !snail || previous == snail.emotion) return;
            previous = snail.emotion;
            var materials = skinRenderer.sharedMaterials;
            materials[1] = expressions[Mathf.Clamp((int)previous, 0, 2)];
            skinRenderer.sharedMaterials = materials;
        }
    }
}

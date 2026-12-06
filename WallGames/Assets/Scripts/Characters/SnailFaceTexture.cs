using UnityEngine;

namespace WallGames.Characters
{
    /// <summary>Changes the material of the face region of the continuous body mesh.</summary>
    public sealed class SnailFaceTexture : MonoBehaviour
    {
        private FantasySnail snail;
        private MeshRenderer skinRenderer;
        [SerializeField] private Material happyMaterial;
        [SerializeField] private Material sadMaterial;
        [SerializeField] private Material surprisedMaterial;
        private Material[] expressions;

        public void SetExpressionMaterials(Material happy, Material sad, Material surprised)
        {
            happyMaterial = happy;
            sadMaterial = sad;
            surprisedMaterial = surprised;
        }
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
            expressions = new[] { happyMaterial, sadMaterial, surprisedMaterial };
            if (!expressions[0] || !expressions[1] || !expressions[2])
            {
                Debug.LogError("[SnailFaceTexture] Expression materials not assigned to prefab. Run Setup Imported Blender Model.");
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

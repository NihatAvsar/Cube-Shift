using UnityEngine;

namespace CubeShift.Tiles
{
    /// <summary>Pick the stronger light/dark silhouette for the actual authored surface.</summary>
    internal static class TileSymbolInk
    {
        internal static readonly Color Light = new Color32(249, 246, 226, 255);
        internal static readonly Color Dark = new Color32(23, 32, 50, 255);
        private static readonly int BaseId = Shader.PropertyToID("_BaseColor");
        private static readonly int OldId = Shader.PropertyToID("_Color");
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        private static readonly float LightLuma = Luma(Light), DarkLuma = Luma(Dark);

        private static float Luma(Color c) =>
            .2126f * Mathf.GammaToLinearSpace(Mathf.Clamp01(c.r)) +
            .7152f * Mathf.GammaToLinearSpace(Mathf.Clamp01(c.g)) +
            .0722f * Mathf.GammaToLinearSpace(Mathf.Clamp01(c.b));

        public static Color ForBackground(Color color)
        {
            float y = Luma(color);
            return (LightLuma + .05f) / (y + .05f) >= (y + .05f) / (DarkLuma + .05f) ? Light : Dark;
        }

        public static Color ForRenderer(Renderer surface, MaterialPropertyBlock block, Color fallback)
        {
            if (surface == null) return ForBackground(fallback);
            surface.GetPropertyBlock(block);
            if (block.HasColor(BaseId)) return ForBackground(block.GetColor(BaseId));
            if (block.HasColor(OldId)) return ForBackground(block.GetColor(OldId));
            Material mat = surface.sharedMaterial;
            if (mat != null && mat.HasProperty(BaseId)) return ForBackground(mat.GetColor(BaseId));
            if (mat != null && mat.HasProperty(OldId)) return ForBackground(mat.GetColor(OldId));
            return ForBackground(fallback);
        }

        public static void Paint(Renderer mark, MaterialPropertyBlock block, Color ink)
        {
            if (mark == null) return;
            mark.GetPropertyBlock(block);
            block.SetColor(BaseId, ink);
            block.SetColor(OldId, ink);
            block.SetColor(EmissionId, ink * .1f);
            mark.SetPropertyBlock(block);
        }
    }
}

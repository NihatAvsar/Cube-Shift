using UnityEngine;

namespace CubeShift.Tiles
{
    /// <summary>
    /// A compact, silent memento for a mutable puzzle tile. Saving does not play effects and
    /// restoring does not notify other tiles: each linked door/bridge restores its own state.
    /// Only these tiles are recorded, once per manual input, not once per animation frame.
    /// </summary>
    public abstract class ReversibleTile : TileBase
    {
        private Renderer surface;
        private MaterialPropertyBlock baseline;
        private MaterialPropertyBlock working;
        private Renderer[] parts;
        private Collider[] physicalParts;
        private bool[] visibleByDefault, collidableByDefault;
        private Renderer symbol, pips;
        private Color defaultInk;
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        public abstract int CaptureTurnState();
        public abstract void RestoreTurnState(int state);
        public virtual void OnPlayerTurnCompleted() { }

        internal void BindSymbols(Renderer main, Renderer secondary, Color baselineInk)
        {
            symbol = main; pips = secondary; defaultInk = baselineInk;
        }

        private void PaintSymbols(Color color)
        {
            if (symbol == null && pips == null) return;
            working ??= new MaterialPropertyBlock();
            TileSymbolInk.Paint(symbol, working, color);
            TileSymbolInk.Paint(pips, working, color);
        }

        protected void TintSurface(Color color)
        {
            if (!CacheSurface()) return;
            surface.GetPropertyBlock(working);
            working.SetColor(BaseColor, color);
            working.SetColor(ColorId, color);
            surface.SetPropertyBlock(working);
            PaintSymbols(TileSymbolInk.ForBackground(color));
        }

        protected void RestoreSurfaceTint()
        {
            if (surface != null && baseline != null)
                surface.SetPropertyBlock(baseline.isEmpty ? null : baseline);
            PaintSymbols(defaultInk);
        }

        protected void SetSurfacePresent(bool present)
        {
            // Cache on first gameplay change, after the builder has added any symbols.
            if (parts == null)
            {
                parts = GetComponentsInChildren<Renderer>(true);
                physicalParts = GetComponentsInChildren<Collider>(true);
                visibleByDefault = new bool[parts.Length];
                collidableByDefault = new bool[physicalParts.Length];
                for (int i = 0; i < parts.Length; i++) visibleByDefault[i] = parts[i].enabled;
                for (int i = 0; i < physicalParts.Length; i++) collidableByDefault[i] = physicalParts[i].enabled;
            }
            for (int i = 0; i < parts.Length; i++)
                if (parts[i] != null) parts[i].enabled = present && visibleByDefault[i];
            for (int i = 0; i < physicalParts.Length; i++)
                if (physicalParts[i] != null) physicalParts[i].enabled = present && collidableByDefault[i];
        }

        private bool CacheSurface()
        {
            if (baseline != null) return surface != null;
            surface = GetComponent<Renderer>();
            if (surface == null) surface = GetComponentInChildren<Renderer>(true);
            if (surface == null) return false;
            baseline = new MaterialPropertyBlock();
            working = new MaterialPropertyBlock();
            surface.GetPropertyBlock(baseline);
            return true;
        }
    }
}

using CubeShift.Core;
using CubeShift.LevelDesign;
using CubeShift.Player;
using UnityEngine;

namespace CubeShift.Tiles
{
    /// <summary>Closed bridges block entry. A visual deck can shrink; the floor sensor never does.</summary>
    [DisallowMultipleComponent]
    public sealed class ToggleBridgeTile : ReversibleTile
    {
        [SerializeField] private string linkId;
        [SerializeField] private bool startsActive = true;
        [SerializeField] private bool isActive = true;
        [SerializeField] private GameObject visual;
        [SerializeField] private Collider tileCollider;
        [SerializeField, Range(0f, 1f)] private float inactiveVisualScale = 0.2f;
        private bool initialized;
        private Transform deck;
        private Vector3 openScale;

        public string LinkId => linkId;
        public bool IsActive => isActive;
        public Transform SymbolParent => deck != null ? deck : transform;
        public override int CaptureTurnState() => isActive ? 1 : 0;
        public override void RestoreTurnState(int state) { SetActiveState(state != 0); }

        private void Awake() { SetActiveState(startsActive); }

        public override bool CanPlayerEnter(PlayerCubeController player) => base.CanPlayerEnter(player) && isActive;

        protected override void HandlePlayerLanded(PlayerCubeController player)
        {
            if (isActive) LevelManager.Instance?.RegisterObjective(LevelObjective.ToggleBridge);
        }

        public void Configure(string newLinkId, bool newStartsActive)
        {
            linkId = newLinkId;
            startsActive = newStartsActive;
            SetActiveState(startsActive);
        }

        public void ActivateBridge() { SetActiveState(true); }
        public void DeactivateBridge() { SetActiveState(false); }
        public void ToggleBridge() { SetActiveState(!isActive); }

        public void SetActiveState(bool state)
        {
            if (!initialized) InitializeVisual();
            isActive = state;
            if (deck != null)
                deck.localScale = state ? openScale : openScale * Mathf.Clamp(inactiveVisualScale, 0.12f, 0.7f);
            else if (state) RestoreSurfaceTint();
            else TintSurface(new Color(0.13f, 0.18f, 0.23f));
        }

        private void InitializeVisual()
        {
            initialized = true;
            if (tileCollider == null) tileCollider = GetComponentInChildren<Collider>(true);
            if (visual != null && visual != gameObject &&
                (tileCollider == null || !tileCollider.transform.IsChildOf(visual.transform)))
                deck = visual.transform;

            // Shipped prefabs share one transform for mesh and BoxCollider. Mirror just the
            // rendered mesh once rather than rescaling that transform (or its collider).
            if (deck == null && Application.isPlaying)
            {
                MeshFilter sourceFilter = GetComponent<MeshFilter>();
                MeshRenderer sourceRenderer = GetComponent<MeshRenderer>();
                if (sourceFilter != null && sourceRenderer != null)
                {
                    GameObject surface = new GameObject("BridgeDeck", typeof(MeshFilter), typeof(MeshRenderer));
                    deck = surface.transform;
                    deck.SetParent(transform, false);
                    surface.GetComponent<MeshFilter>().sharedMesh = sourceFilter.sharedMesh;
                    MeshRenderer renderer = surface.GetComponent<MeshRenderer>();
                    renderer.sharedMaterials = sourceRenderer.sharedMaterials;
                    renderer.shadowCastingMode = sourceRenderer.shadowCastingMode;
                    renderer.receiveShadows = sourceRenderer.receiveShadows;
                    sourceRenderer.enabled = false;
                }
            }
            if (deck != null) openScale = deck.localScale;
        }
    }
}

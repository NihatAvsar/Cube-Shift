using CubeShift.Core;
using CubeShift.LevelDesign;
using CubeShift.Player;
using UnityEngine;
using UnityEngine.Events;

namespace CubeShift.Tiles
{
    /// <summary>
    /// Safe to think while standing on a crack. Leave it on turn T and it is missing for the
    /// rest of T and all of T+1, then solid for T+2. Ice/jump substeps do not age the floor.
    /// </summary>
    public sealed class BreakableTile : ReversibleTile
    {
        private const int Solid = 0, Cracked = 1, Absent = 2, JustCollapsed = 3;
        [SerializeField] private bool breakWhenRedFaceLands = true;
        [SerializeField] private bool requireRedBottomFace;
        [SerializeField] private Color crackedColor = new Color(1f, 0.46f, 0.18f);
        [SerializeField] private UnityEvent onBroken;
        private int state;

        public bool IsBroken => state != Solid;
        public bool IsCracked => state == Cracked;
        public int RemainingAbsentTurns => state == JustCollapsed ? 2 : state == Absent ? 1 : 0;
        public override bool ProvidesFloor => state == Solid || state == Cracked;
        public override TileEffectType EffectType => TileEffectType.Breakable;
        public override int CaptureTurnState() => state;

        public override void RestoreTurnState(int saved)
        {
            state = Mathf.Clamp(saved, Solid, JustCollapsed);
            SetSurfacePresent(ProvidesFloor);
            if (IsCracked) TintSurface(crackedColor);
            else RestoreSurfaceTint();
        }

        protected override void HandlePlayerLanded(PlayerCubeController player)
        {
            if (breakWhenRedFaceLands && CanBreak(player)) Break();
        }

        public bool CanBreak(PlayerCubeController player) =>
            player != null && (!requireRedBottomFace || player.BottomFace == CubeFace.Red);

        public void Break()
        {
            if (state != Solid) return;
            RestoreTurnState(Cracked);
            GameplayFeedback.Fracture(transform.position);
            LevelManager.Instance?.RegisterObjective(LevelObjective.RedBreakable);
            onBroken?.Invoke();
        }

        public override void OnPlayerLeft(PlayerCubeController player)
        {
            if (state == Cracked) RestoreTurnState(JustCollapsed);
        }

        public override void OnPlayerTurnCompleted()
        {
            if (state == JustCollapsed) state = Absent;
            else if (state == Absent) RestoreTurnState(Solid);
        }
    }
}

using CubeShift.Core;
using CubeShift.LevelDesign;
using CubeShift.Player;
using UnityEngine;
using UnityEngine.Events;

namespace CubeShift.Tiles
{
    /// <summary>One entry, one exit. Departure is logical, not a delayed coroutine.</summary>
    [DisallowMultipleComponent]
    public sealed class OneTimeTile : ReversibleTile
    {
        [SerializeField] private bool breakAfterLeaving = true;
        [SerializeField] private bool hasBeenSteppedOn;
        [SerializeField] private bool isBroken;
        [SerializeField] private UnityEvent onBroken;

        public bool HasBeenSteppedOn => hasBeenSteppedOn;
        public bool IsBroken => isBroken;
        public override bool ProvidesFloor => !isBroken;
        public override TileEffectType EffectType => TileEffectType.Breakable;
        public override int CaptureTurnState() => (hasBeenSteppedOn ? 1 : 0) | (isBroken ? 2 : 0);

        private void Start()
        {
            if (isBroken) SetSurfacePresent(false);
        }

        public override void RestoreTurnState(int state)
        {
            hasBeenSteppedOn = (state & 1) != 0;
            isBroken = (state & 2) != 0;
            SetSurfacePresent(!isBroken);
        }

        public override bool CanPlayerEnter(PlayerCubeController player) => base.CanPlayerEnter(player) && !isBroken;

        protected override void HandlePlayerLanded(PlayerCubeController player)
        {
            if (!isBroken) hasBeenSteppedOn = true;
        }

        public override void OnPlayerLeft(PlayerCubeController player)
        {
            if (breakAfterLeaving && hasBeenSteppedOn) BreakTile();
        }

        public void BreakTile()
        {
            if (isBroken) return;
            isBroken = true;
            SetSurfacePresent(false);
            LevelManager.Instance?.RegisterObjective(LevelObjective.OneTime);
            GameplayFeedback.Fracture(transform.position);
            onBroken?.Invoke();
        }
    }
}

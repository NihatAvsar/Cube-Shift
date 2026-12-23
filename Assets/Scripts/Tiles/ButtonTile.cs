using System.Collections;
using CubeShift.Core;
using CubeShift.LevelDesign;
using CubeShift.Player;
using UnityEngine;
using UnityEngine.Events;

namespace CubeShift.Tiles
{
    /// <summary>A button opens its linked doors only with the required landing face.</summary>
    public sealed class ButtonTile : ReversibleTile
    {
        [System.Serializable]
        public sealed class PlayerCubeEvent : UnityEvent<PlayerCubeController> { }

        [SerializeField] private bool requireYellowBottomFace;
        [SerializeField] private RequiredCubeFace requiredFace = RequiredCubeFace.Any;
        [SerializeField] private bool triggerOnce = true;
        [SerializeField] private bool logDebugMessages;
        [SerializeField] private Color activatedColor = new Color(0.2f, 1f, 0.35f);
        [SerializeField] private Color rejectedColor = new Color(1f, 0.2f, 0.15f);
        [SerializeField, Min(0.05f)] private float rejectedFlashDuration = 0.25f;
        [SerializeField] private DoorTile[] controlledDoors = System.Array.Empty<DoorTile>();
        [SerializeField] private PlayerCubeEvent onActivated;
        [SerializeField] private UnityEvent onRejected;

        private CircuitFeedbackView circuitFeedback;
        private bool hasActivated;
        private Coroutine feedbackRoutine;

        public bool HasActivated => hasActivated;
        public RequiredCubeFace RequiredFace => requiredFace == RequiredCubeFace.Any && requireYellowBottomFace
            ? RequiredCubeFace.Yellow : requiredFace;
        public override TileEffectType EffectType => TileEffectType.Button;
        public override int CaptureTurnState() => hasActivated ? 1 : 0;

        public override void RestoreTurnState(int state)
        {
            CancelFeedback();
            hasActivated = state != 0;
            if (hasActivated) TintSurface(activatedColor);
            else RestoreSurfaceTint();
        }

        protected override void HandlePlayerLanded(PlayerCubeController player)
        {
            if (triggerOnce && hasActivated) return;
            if (RequiredFace.Matches(player.BottomFace))
            {
                RestoreTurnState(1);
                GameplayFeedback.Switch(transform.position, activatedColor);
                LevelManager.Instance?.RegisterObjective(LevelObjective.YellowButton);
                if (controlledDoors != null)
                    foreach (DoorTile door in controlledDoors)
                        if (door != null) door.Open();
                GameplayFeedback.CircuitActivated(circuitFeedback,this);
                onActivated?.Invoke(player);
                return;
            }

            if (logDebugMessages) Debug.Log($"Button needs {RequiredFace}; got {player.BottomFace}.", this);
            CancelFeedback();
            GameplayFeedback.PlayReject();
            if (!PresentationSettings.ReducedEffects)
                feedbackRoutine = StartCoroutine(ShowRejection());
            else if (hasActivated)
                TintSurface(activatedColor);
            else
                RestoreSurfaceTint();
            GameplayFeedback.CircuitRejected(circuitFeedback,this,RequiredFace,player.BottomFace);
            onRejected?.Invoke();
        }

        internal void SetCircuitFeedback(CircuitFeedbackView view) { circuitFeedback = view; }
        public void ConfigureRequiredFace(RequiredCubeFace face) { requiredFace = face; }
        public void ResetButton() { RestoreTurnState(0); }
        public void SetControlledDoors(DoorTile[] doors) { controlledDoors = doors ?? System.Array.Empty<DoorTile>(); }

        private void CancelFeedback()
        {
            if (feedbackRoutine != null) StopCoroutine(feedbackRoutine);
            feedbackRoutine = null;
        }

        private IEnumerator ShowRejection()
        {
            TintSurface(rejectedColor);
            yield return new WaitForSeconds(rejectedFlashDuration);
            if (hasActivated) TintSurface(activatedColor);
            else RestoreSurfaceTint();
            feedbackRoutine = null;
        }
    }
}

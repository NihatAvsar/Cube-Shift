using CubeShift.Core;
using CubeShift.LevelDesign;
using CubeShift.Player;
using UnityEngine;
using UnityEngine.Events;

namespace CubeShift.Tiles
{
    [DisallowMultipleComponent]
    public sealed class PressurePlateTile : ReversibleTile
    {
        [SerializeField] private string linkId;
        [SerializeField] private RequiredCubeFace requiredFace = RequiredCubeFace.Any;
        [SerializeField] private PlateActivationMode activationMode = PlateActivationMode.ActivateOnly;
        [SerializeField] private bool singleUse;
        [SerializeField] private bool hasBeenUsed;
        [SerializeField] private bool requirePlayerLandedFully = true;
        [SerializeField] private bool logDebugMessages;
        [SerializeField] private ToggleBridgeTile[] controlledBridges = System.Array.Empty<ToggleBridgeTile>();
        [SerializeField] private UnityEvent onActivated;
        [SerializeField] private UnityEvent onRejected;
        [SerializeField] private Color usedColor = new Color(0.20f, 0.82f, 0.71f);

        private CircuitFeedbackView circuitFeedback;

        public string LinkId => linkId;
        public RequiredCubeFace RequiredFace => requiredFace;
        public PlateActivationMode ActivationMode => activationMode;
        public bool SingleUse => singleUse;
        public bool HasBeenUsed => hasBeenUsed;
        public override TileEffectType EffectType => TileEffectType.Button;
        public override int CaptureTurnState() => hasBeenUsed ? 1 : 0;

        public override void RestoreTurnState(int state)
        {
            hasBeenUsed = state != 0;
            if (hasBeenUsed) TintSurface(usedColor);
            else RestoreSurfaceTint();
        }

        public void Configure(string newLinkId, RequiredCubeFace newRequiredFace, PlateActivationMode newActivationMode,
            bool newSingleUse, bool newRequirePlayerLandedFully = true)
        {
            linkId = newLinkId;
            requiredFace = newRequiredFace;
            activationMode = newActivationMode;
            singleUse = newSingleUse;
            requirePlayerLandedFully = newRequirePlayerLandedFully;
            RestoreTurnState(0);
        }

        internal void SetCircuitFeedback(CircuitFeedbackView view) { circuitFeedback = view; }

        public void SetControlledBridges(ToggleBridgeTile[] bridges)
        {
            controlledBridges = bridges ?? System.Array.Empty<ToggleBridgeTile>();
        }

        protected override void HandlePlayerLanded(PlayerCubeController player)
        {
            if ((singleUse && hasBeenUsed) || (requirePlayerLandedFully && (player.IsMoving || player.IsFalling))) return;
            if (!requiredFace.Matches(player.BottomFace))
            {
                if (logDebugMessages) Debug.Log($"Plate {linkId} needs {requiredFace}; got {player.BottomFace}.", this);
                GameplayFeedback.PlayReject();
                GameplayFeedback.CircuitRejected(circuitFeedback,this,requiredFace,player.BottomFace);
                onRejected?.Invoke();
                return;
            }

            RestoreTurnState(1);
            GameplayFeedback.PlaySwitch();
            LevelManager.Instance?.RegisterObjective(LevelObjective.PressurePlate);
            if (controlledBridges != null)
                foreach (ToggleBridgeTile bridge in controlledBridges)
                {
                    if (bridge == null) continue;
                    switch (activationMode)
                    {
                        case PlateActivationMode.ActivateOnly: bridge.ActivateBridge(); break;
                        case PlateActivationMode.DeactivateOnly: bridge.DeactivateBridge(); break;
                        case PlateActivationMode.Toggle: bridge.ToggleBridge(); break;
                    }
                }

            GameplayFeedback.CircuitActivated(circuitFeedback,this);
            onActivated?.Invoke();
        }
    }
}

using CubeShift.Core;
using CubeShift.Player;
using UnityEngine;

namespace CubeShift.Tiles
{
    /// <summary>Only a real, stable landing can request victory. A padlock shows missing objectives.</summary>
    public sealed class GoalTile : TileBase
    {
        [SerializeField] private LevelManager levelManager;
        [SerializeField] private bool showRuntimeMarker = true;
        [SerializeField] private bool logDebugMessages;
        private GameObject readyMark, lockedMark;
        private bool? lastReady;
        private Vector3 baseScale;
        public override TileEffectType EffectType => TileEffectType.Goal;

        public void BindRuntimeMarkers(GameObject ready, GameObject locked)
        {
            readyMark = ready;
            lockedMark = locked;
            baseScale = ready != null ? ready.transform.localScale : Vector3.one;
            lastReady = null;
            RefreshMarker();
        }

        private void Update()
        {
            if (readyMark == null && lockedMark == null) return;
            RefreshMarker();
            if (readyMark != null && readyMark.activeSelf)
            {
                float factor = PresentationSettings.ReducedEffects ? 1f : 1f + Mathf.Sin(Time.time * 2.3f) * .035f;
                readyMark.transform.localScale = baseScale * factor;
            }
        }

        private void RefreshMarker()
        {
            if (levelManager == null) levelManager = LevelManager.Instance;
            bool ready = levelManager == null || levelManager.CanCompleteActiveLevel();
            if (lastReady == ready) return;
            lastReady = ready;
            if (readyMark != null) readyMark.SetActive(showRuntimeMarker && ready);
            if (lockedMark != null) lockedMark.SetActive(showRuntimeMarker && !ready);
        }

        protected override void HandlePlayerLanded(PlayerCubeController player)
        {
            if (!player.IsLandingOn(this)) return;
            if (levelManager == null) levelManager = player.Manager != null ? player.Manager : LevelManager.Instance;
            if (levelManager == null) return;
            if (!levelManager.CanCompleteActiveLevel())
            {
                if (logDebugMessages) Debug.Log("Exit locked: complete the remaining stage objectives.", this);
                GameplayFeedback.PlayReject();
                return;
            }
            levelManager.CompleteLevel();
        }
    }
}

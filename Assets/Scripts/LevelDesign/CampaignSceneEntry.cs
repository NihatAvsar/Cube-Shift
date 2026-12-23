using CubeShift.Core;
using UnityEngine;

namespace CubeShift.LevelDesign
{
    /// <summary>Each numbered scene selects one authored board and shares the same gameplay rig.
    /// ScriptableObject data is authoritative; there is no second, stale baked copy of its tiles.</summary>
    [DefaultExecutionOrder(-900)]
    public sealed class CampaignSceneEntry : MonoBehaviour
    {
        [SerializeField] private GameObject gameplayRig;
        [SerializeField] private LevelData level;
        public LevelData Data => level;
        public GameObject RigPrefab => gameplayRig;

        private void Awake()
        {
            if (gameplayRig == null || level == null)
            {
                Debug.LogError("[Cube Shift] Campaign entry needs both the gameplay rig and a level asset.", this);
                return;
            }
            // Instantiate at the scene root so persistent UI can manage its own lifecycle.
            GameObject rig = Instantiate(gameplayRig);
            rig.name = "Campaign rig";
            LevelBuilder builder = rig.GetComponentInChildren<LevelBuilder>(true);
            if (builder == null)
            {
                Debug.LogError("[Cube Shift] Missing LevelBuilder on the campaign rig.", rig);
                return;
            }
            builder.BindCampaignLevel(level);
            rig.GetComponent<CampaignEnvironment>()?.Present(level);
        }
    }
}

using CubeShift.Core;
using CubeShift.LevelDesign;
using CubeShift.Player;
using UnityEngine;

namespace CubeShift.Tiles
{
    /// <summary>Cross two cells. Intermediate landing effects are not triggered.</summary>
    public sealed class JumpTile : TileBase
    {
        [SerializeField, Min(2)] private int jumpDistance = 2;
        [SerializeField] private bool requireGreenBottomFace;
        [SerializeField] private bool logDebugMessages;
        public override TileEffectType EffectType => TileEffectType.Jump;

        protected override void HandlePlayerLanded(PlayerCubeController player)
        {
            if ((requireGreenBottomFace && player.BottomFace != CubeFace.Green) || player.LastMoveDirection == Vector2Int.zero) return;
            if (player.TryForcedMove(player.LastMoveDirection, Mathf.Max(2, jumpDistance), false))
            {
                LevelManager.Instance?.RegisterObjective(LevelObjective.GreenJump);
                GameplayFeedback.PlayJump();
            }
            else if (logDebugMessages) Debug.Log("Launch blocked; cube remains on the jump pad.", this);
        }
    }
}

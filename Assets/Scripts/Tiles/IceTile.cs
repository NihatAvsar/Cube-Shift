using CubeShift.Core;
using CubeShift.LevelDesign;
using CubeShift.Player;
using UnityEngine;

namespace CubeShift.Tiles
{
    /// <summary>Carry the incoming direction. A dead end is not a successful slide.</summary>
    public sealed class IceTile : TileBase
    {
        public override TileEffectType EffectType => TileEffectType.Ice;
        protected override void HandlePlayerLanded(PlayerCubeController player)
        {
            if (player.LastMoveDirection == Vector2Int.zero || !player.TryForcedMove(player.LastMoveDirection)) return;
            LevelManager.Instance?.RegisterObjective(LevelObjective.IceSlide);
            GameplayFeedback.PlayIce();
        }
    }
}

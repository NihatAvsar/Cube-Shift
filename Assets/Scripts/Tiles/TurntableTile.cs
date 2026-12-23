using CubeShift.Core;
using CubeShift.LevelDesign;
using CubeShift.Player;

namespace CubeShift.Tiles
{
    /// <summary>One clockwise yaw per actual landing, not per frame or passed-over cell.</summary>
    public sealed class TurntableTile : TileBase
    {
        public override TileEffectType EffectType => TileEffectType.Turntable;
        protected override void HandlePlayerLanded(PlayerCubeController player)
        {
            if (!player.TryTurntable()) return;
            (player.Manager != null ? player.Manager : LevelManager.Instance)?.RegisterObjective(LevelObjective.Turntable);
            GameplayFeedback.PlayTurntable();
        }
    }
}

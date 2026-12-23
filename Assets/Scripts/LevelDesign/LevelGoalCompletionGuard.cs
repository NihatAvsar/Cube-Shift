using CubeShift.Core;
using UnityEngine;

namespace CubeShift.LevelDesign
{
    /// <summary>
    /// Compatibility shell for old authored scenes. GoalTile alone handles landings; a broad
    /// world-space radius must never complete another cell, a jumping cube, or a locked goal.
    /// </summary>
    public sealed class LevelGoalCompletionGuard : MonoBehaviour
    {
        private void Awake() { enabled = false; }
        public void Configure(LevelData data, Transform playerTarget, LevelManager manager) { enabled = false; }
    }
}

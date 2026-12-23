using System.Collections.Generic;
using CubeShift.Core;
using UnityEngine;

namespace CubeShift.LevelDesign
{
    [CreateAssetMenu(fileName = "Level_New", menuName = "Cube Shift/Level Data")]
    public sealed class LevelData : ScriptableObject
    {
        [SerializeField] private string levelName = "New Level";
        [SerializeField] private string displayName;
        [SerializeField] private string displayNameTr;
        [SerializeField, TextArea(1, 3)] private string playerHint;
        [SerializeField, TextArea(1, 3)] private string playerHintTr;
        [Tooltip("Verified number of player inputs in the authored par route. Legacy assets may use 0 for no par.")]
        [SerializeField, Min(1)] private int parMoves;
        [SerializeField, Min(1)] private int width = 18;
        [SerializeField, Min(1)] private int height = 11;
        [SerializeField, Min(0.01f)] private float tileSize = 1f;
        [SerializeField] private Vector2Int startPosition;
        [SerializeField] private LevelObjective requiredObjectives = LevelObjective.RedBreakable
            | LevelObjective.YellowButton
            | LevelObjective.GreenJump
            | LevelObjective.IceSlide;
        [SerializeField] private List<LevelTileEntry> tiles = new();
        [SerializeField, TextArea(5, 16)] private string notes;
        [SerializeField, TextArea(3, 12)] private string verifiedSolution;

        public string LevelName => levelName;
        public string EnglishDisplayName => string.IsNullOrWhiteSpace(displayName) ? levelName : displayName;
        public string EnglishPlayerHint => playerHint ?? string.Empty;
        public string DisplayName => CampaignLocale.T(EnglishDisplayName,
            string.IsNullOrWhiteSpace(displayNameTr) ? EnglishDisplayName : displayNameTr);
        public string PlayerHint => CampaignLocale.T(EnglishPlayerHint,
            string.IsNullOrWhiteSpace(playerHintTr) ? EnglishPlayerHint : playerHintTr);
        public int ParMoves => Mathf.Max(0, parMoves);
        public int Width => width;
        public int Height => height;
        public float TileSize => tileSize;
        public Vector2Int StartPosition => startPosition;
        public LevelObjective RequiredObjectives => requiredObjectives;
        public IReadOnlyList<LevelTileEntry> Tiles => tiles;
        public string Notes => notes;
        public string VerifiedSolution => verifiedSolution;

#if UNITY_EDITOR
        public void SetEditorData(
            string newName,
            int newWidth,
            int newHeight,
            float newTileSize,
            Vector2Int newStart,
            LevelObjective objectives,
            List<LevelTileEntry> newTiles,
            string newNotes,
            string newSolution)
        {
            levelName = newName;
            width = newWidth;
            height = newHeight;
            tileSize = newTileSize;
            startPosition = newStart;
            requiredObjectives = objectives;
            tiles = newTiles;
            notes = newNotes;
            verifiedSolution = newSolution;
        }
#endif
    }
}

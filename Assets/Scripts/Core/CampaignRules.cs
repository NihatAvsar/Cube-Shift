using System;

namespace CubeShift.Core
{
    /// <summary>Campaign bounds and grading, independent of Unity, animation speed and frame rate.</summary>
    public static class CampaignRules
    {
        public const int LevelCount = 50;
        public const int ChapterSize = 10;

        public static bool IsLevel(int number) => number >= 1 && number <= LevelCount;
        public static int ClampLevel(int number) => Math.Max(1, Math.Min(LevelCount, number));
        public static int NextLevel(int finished) => ClampLevel(ClampLevel(finished) + 1);

        // All shipped levels have a solver-certified par. A hand-authored test scene without
        // one can still be finished, but doesn't award mastery against a fictitious target.
        public static int Grade(int moves, int par)
        {
            if (par <= 0 || moves < 1) return 1;
            if (moves <= par) return 3;
            return moves <= GradeAMoveLimit(par) ? 2 : 1;
        }

        public static int GradeAMoveLimit(int par)
        {
            if (par <= 0) return 0;
            // At least two spare moves on the introductory puzzles, and 35% on longer routes.
            long extra = Math.Max(2L, (par * 35L + 99L) / 100L);
            return (int)Math.Min(int.MaxValue, par + extra);
        }

        // Only exact campaign scene names count. The menu, sample and mechanics sandboxes
        // must never unlock levels just because their build index or name contains digits.
        public static int SceneNumber(string sceneName)
        {
            if (sceneName == null || sceneName.Length != 8 ||
                !sceneName.StartsWith("Level_", StringComparison.Ordinal) ||
                sceneName[6] < '0' || sceneName[6] > '9' ||
                sceneName[7] < '0' || sceneName[7] > '9') return 0;
            int number = (sceneName[6] - '0') * 10 + sceneName[7] - '0';
            return IsLevel(number) ? number : 0;
        }
    }
}

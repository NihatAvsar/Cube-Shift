using UnityEngine;

namespace CubeShift.Core
{
    /// <summary>PlayerPrefs schema from the original campaign; bounds are enforced at its edges.</summary>
    public static class ProgressManager
    {
        /// <summary>False in isolated QA; true only when local device storage reported a failure.</summary>
        public static bool IsSessionOnly => CampaignPreferences.SessionOnly;
        public static bool PreservedOlderSave => CampaignPreferences.PreservedOlderSave;
        /// <summary>User-triggered one-shot retry; never deletes unrelated platform preferences.</summary>
        public static bool TrySaveSession() => CampaignPreferences.TrySaveSession();

        public const int CampaignLevelCount = CampaignRules.LevelCount;
        private const string UnlockedLevelKey = "CubeShift.Progress.UnlockedLevel";
        private const string LastPlayedLevelKey = "CubeShift.Progress.LastPlayedLevel";
        private const string CompletedPrefix = "CubeShift.Progress.Completed.";
        // Historic results describe the old 25 layouts, not the redesigned Atlas.
        // Keep them readable (and untouched on normal updates), but never compare
        // them against a new puzzle's par or discard a new, legitimate record.
        private const string LegacyStars = "CubeShift.Progress.Stars.";
        private const string LegacyTime = "CubeShift.Progress.BestTime.";
        private const string LegacyMoves = "CubeShift.Progress.BestMoves.";
        private const string StarsPrefix = "CubeShift.Atlas.v1.Stars.";
        private const string BestTimePrefix = "CubeShift.Atlas.v1.BestTime.";
        private const string BestMovesPrefix = "CubeShift.Atlas.v1.BestMoves.";

#if UNITY_EDITOR
        /// <summary>For QA play sessions only. Changes are discarded on the next play session.</summary>
        public static void BeginTemporarySession() { CampaignPreferences.BeginTemporarySession(); CampaignLocale.RefreshFromStore(); }
        /// <summary>Seeds historic records in the batch editor's in-memory store only.
        /// Never writes to the real product's PlayerPrefs.</summary>
        public static void SeedLegacyForQA(int number, int stars, int moves, float seconds)
        {
            if (!Application.isBatchMode) throw new System.InvalidOperationException("Legacy QA fixture requires an isolated batch run.");
            if (!HadPreviousLayout(number)) throw new System.ArgumentOutOfRangeException(nameof(number));
            CampaignPreferences.SetInt(CompletedPrefix + number, 1);
            CampaignPreferences.SetInt(LegacyStars + number, Mathf.Clamp(stars, 1, 3));
            CampaignPreferences.SetInt(LegacyMoves + number, Mathf.Max(0, moves));
            CampaignPreferences.SetFloat(LegacyTime + number, Mathf.Max(0f, seconds));
            CampaignPreferences.SetInt(UnlockedLevelKey, Mathf.Max(UnlockedLevel, CampaignRules.NextLevel(number)));
        }
#endif
        // A 25-level save that unlocked the old non-existent level 26 now legitimately
        // reaches the first expansion level, with no migration and no lost records.
        public static int UnlockedLevel => CampaignRules.ClampLevel(CampaignPreferences.GetInt(UnlockedLevelKey, 1));
        public static int LastPlayedLevel => Mathf.Min(UnlockedLevel,
            CampaignRules.ClampLevel(CampaignPreferences.GetInt(LastPlayedLevelKey, UnlockedLevel)));

        public static bool IsUnlocked(int number) => CampaignRules.IsLevel(number) && number <= UnlockedLevel;
        public static bool IsCompleted(int number) => CampaignRules.IsLevel(number) && CampaignPreferences.GetInt(CompletedPrefix + number, 0) == 1;
        public static int GetStars(int number) => CampaignRules.IsLevel(number) ? Mathf.Clamp(CampaignPreferences.GetInt(StarsPrefix + number, 0), 0, 3) : 0;
        public static float GetBestTime(int number) => CampaignRules.IsLevel(number) ? ValidTime(CampaignPreferences.GetFloat(BestTimePrefix + number, 0f)) : 0f;
        public static int GetBestMoves(int number) => CampaignRules.IsLevel(number) ? Mathf.Max(0, CampaignPreferences.GetInt(BestMovesPrefix + number, 0)) : 0;

        private static float ValidTime(float value) => value > 0f && !float.IsInfinity(value) ? value : 0f;
        private static bool HadPreviousLayout(int number) => number >= 1 && number <= 25;
        public static int GetLegacyStars(int number) => HadPreviousLayout(number) ? Mathf.Clamp(CampaignPreferences.GetInt(LegacyStars + number, 0), 0, 3) : 0;
        public static int GetLegacyBestMoves(int number) => HadPreviousLayout(number) ? Mathf.Max(0, CampaignPreferences.GetInt(LegacyMoves + number, 0)) : 0;
        public static float GetLegacyBestTime(int number) => HadPreviousLayout(number) ? ValidTime(CampaignPreferences.GetFloat(LegacyTime + number, 0f)) : 0f;
        public static bool HasLegacyRecord(int number) => HadPreviousLayout(number) &&
            (GetLegacyStars(number) > 0 || GetLegacyBestMoves(number) > 0 || GetLegacyBestTime(number) > 0f);

        public static void MarkLevelStarted(int number)
        {
            if (!CampaignRules.IsLevel(number)) return;
            CampaignPreferences.SetInt(LastPlayedLevelKey, number);
            if (number > UnlockedLevel) CampaignPreferences.SetInt(UnlockedLevelKey, number);
            CampaignPreferences.Save();
        }

        public static void MarkLevelComplete(int levelNumber, int stars) => MarkLevelComplete(levelNumber, stars, 0f, 0);

        public static void MarkLevelComplete(int levelNumber, int stars, float completionTime, int moves)
        {
            if (!CampaignRules.IsLevel(levelNumber)) return;
            CampaignPreferences.SetInt(CompletedPrefix + levelNumber, 1);
            CampaignPreferences.SetInt(StarsPrefix + levelNumber, Mathf.Max(GetStars(levelNumber), Mathf.Clamp(stars, 1, 3)));
            float bestTime = GetBestTime(levelNumber);
            if (completionTime > 0f && !float.IsInfinity(completionTime) && (bestTime <= 0f || completionTime < bestTime))
                CampaignPreferences.SetFloat(BestTimePrefix + levelNumber, completionTime);
            int bestMoves = GetBestMoves(levelNumber);
            if (moves > 0 && (bestMoves <= 0 || moves < bestMoves))
                CampaignPreferences.SetInt(BestMovesPrefix + levelNumber, moves);
            int next = CampaignRules.NextLevel(levelNumber);
            CampaignPreferences.SetInt(UnlockedLevelKey, Mathf.Max(UnlockedLevel, next));
            CampaignPreferences.SetInt(LastPlayedLevelKey, next);
            CampaignPreferences.Save();
        }

        public static void ResetProgress()
        {
            CampaignPreferences.DeleteKey(UnlockedLevelKey);
            CampaignPreferences.DeleteKey(LastPlayedLevelKey);
            // Also clear reserved slots used by previous versions. Never erase audio,
            // accessibility, external SDK preferences or the player's other games.
            for (int level = 1; level <= Mathf.Max(100, CampaignLevelCount); level++)
            {
                CampaignPreferences.DeleteKey(PersonalRouteTape.Prefix + level);
                CampaignPreferences.DeleteKey(CompletedPrefix + level);
                CampaignPreferences.DeleteKey(StarsPrefix + level);
                CampaignPreferences.DeleteKey(BestTimePrefix + level);
                CampaignPreferences.DeleteKey(BestMovesPrefix + level);
                // Only an explicit, confirmed campaign reset erases historical records.
                CampaignPreferences.DeleteKey(LegacyStars + level);
                CampaignPreferences.DeleteKey(LegacyTime + level);
                CampaignPreferences.DeleteKey(LegacyMoves + level);
                CampaignPreferences.DeleteKey("CubeShift.Tutorial.Seen." + level);
                CampaignPreferences.DeleteKey("CubeShift.Atlas.v1.TutorialSeen." + level);
            }
            CampaignPreferences.Save();
        }

        public static int CountCompleted(int maxLevel)
        {
            int count = 0, last = Mathf.Clamp(maxLevel, 0, CampaignLevelCount);
            for (int level = 1; level <= last; level++)
                if (IsCompleted(level)) count++;
            return count;
        }
    }
}

using CubeShift.LevelDesign;
using CubeShift.UI;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CubeShift.Core
{
    /// <summary>One owner for level state, scoring, the results screen and scene changes.</summary>
    public sealed class LevelManager : MonoBehaviour
    {
        public static LevelManager Instance { get; private set; }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // No subscriber in ordinary play. Never count the mutable score or copy player inputs.
        internal static event System.Action<LevelManager> AcceptedMoveForDiagnostics;
#endif
        [Header("Scene flow")]
        [SerializeField] private string mainMenuSceneName = "MainMenu";
        // Old editor tooling and scene files still use these bindings.
        [SerializeField, Min(0)] private int levelNumberOverride;
        [SerializeField] private TMP_Text levelText;
        [SerializeField] private GameObject levelCompletePanel;
        [SerializeField] private LevelData activeLevel;
        [SerializeField] private bool logDebugMessages;
        private LevelObjective completedObjectives;
        private int moveCount;
        // Time.timeAsDouble is frozen by gameplay pause (timeScale=0). Separate app
        // gates also exclude desktop focus loss / mobile suspension with active clocks.
        private bool timerStarted, timerRunning, appFocused = true, appSuspended;
        private double activeSeconds, segmentStart;
        private bool loading, complete;
        private CampaignResultView result;

        public bool IsTransitioning => loading || complete;
        public bool IsLevelComplete => complete;
        public LevelData ActiveLevel => activeLevel;
        public LevelObjective CompletedObjectives => completedObjectives;
        public int MoveCount => moveCount;
        public bool HasStartedTimer => timerStarted;
        public float ElapsedSeconds => (float)(activeSeconds +
            (timerRunning ? System.Math.Max(0d, Time.timeAsDouble - segmentStart) : 0d));
        public int RankTargetMoves => activeLevel != null ? activeLevel.ParMoves : 0;
        public int LevelNumber => CampaignRules.SceneNumber(gameObject.scene.name);

        private void Awake()
        {
            Instance = this;
            // Old scenes reference a decorative WinPanel. Never let it obscure the new result.
            if (levelCompletePanel != null) levelCompletePanel.SetActive(false);
        }

        private void Start()
        {
            Time.timeScale = 1f;
            GameplayFeedback.BeginLevel();
            // Start order between builder and manager is unspecified; neither overwrites
            // state initialized by the other updater after input has started.
            if (levelText != null) levelText.text = LevelNumber > 0 ? CampaignLocale.T($"Level {LevelNumber:00}",$"Bölüm {LevelNumber:00}") : CampaignLocale.T("Practice","Alıştırma");
            ProgressManager.MarkLevelStarted(LevelNumber);
#if UNITY_ANDROID && !UNITY_EDITOR
            AdManager.PrepareChapterBreak(LevelNumber,ProgressManager.IsCompleted(LevelNumber) || ProgressManager.IsSessionOnly);
#endif
        }

        private void OnDestroy() { if (Instance == this) Instance = null; }
        private void OnEnable() { SyncTimer(); }
        private void OnDisable() { SetTimerRunning(false); }
        private void OnApplicationFocus(bool focused) { appFocused = focused; SyncTimer(); }
        private void OnApplicationPause(bool paused) { appSuspended = paused; SyncTimer(); }
        private void SyncTimer() => SetTimerRunning(timerStarted && appFocused && !appSuspended &&
            isActiveAndEnabled && !complete && !loading);
        private void SetTimerRunning(bool running)
        {
            if (running == timerRunning) return;
            double now = Time.timeAsDouble;
            if (timerRunning) activeSeconds += System.Math.Max(0d, now - segmentStart);
            if (running) segmentStart = now;
            timerRunning = running;
        }

        public void ConfigureLevel(LevelData data)
        {
            GameplayFeedback.BeginLevel();
            activeLevel = data;
            loading = complete = false;
            ResetAttemptForSpawn();
            if (result != null) result.Hide();
            if (levelCompletePanel != null) levelCompletePanel.SetActive(false);
        }

        // Explicit board/spawn resets open a new attempt. A normal Undo or failed
        // movement calls RestoreTurnState instead and must never touch this clock.
        internal void ResetAttemptForSpawn()
        {
            if (loading || complete) return;
            completedObjectives = LevelObjective.None;
            moveCount = 0;
            activeSeconds = segmentStart = 0d;
            timerStarted = timerRunning = false;
        }

        public void RegisterObjective(LevelObjective objective)
        {
            if (!complete && !loading) completedObjectives |= objective;
        }

        public void RegisterMove()
        {
            // This is called only after a legal voluntary command has opened its turn.
            // An eventual fall rolls back its move count, never time already spent.
            if (complete || loading || !appFocused || appSuspended || Time.timeScale <= 0f) return;
            if (!timerStarted) { timerStarted = true; SyncTimer(); }
            ++moveCount;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            try { AcceptedMoveForDiagnostics?.Invoke(this); }
            catch (System.Exception) { Debug.LogWarning("[Cube Shift] Optional local performance observer failed; move continues.",this); }
#endif
        }

        public void RestoreTurnState(int moves, LevelObjective objectives)
        {
            if (complete || loading) return;
            moveCount = Mathf.Max(0, moves);
            completedObjectives = objectives;
        }

        public bool CanCompleteActiveLevel()
        {
            return activeLevel == null ||
                (completedObjectives & activeLevel.RequiredObjectives) == activeLevel.RequiredObjectives;
        }

        public void CompleteLevel()
        {
            if (complete || loading || !CanCompleteActiveLevel()) return;
            complete = true; // idempotent even if tile + position guard fire on the same frame
            SetTimerRunning(false);
            float seconds = ElapsedSeconds;
            int stage = LevelNumber, rank = CampaignRules.Grade(moveCount, RankTargetMoves);
            bool newBestMoves = stage > 0 && (ProgressManager.GetBestMoves(stage) == 0 ||
                moveCount < ProgressManager.GetBestMoves(stage));
#if UNITY_ANDROID && !UNITY_EDITOR
            // Read before the result writer marks the stage completed, including legacy clears.
            bool alreadyCompleted = ProgressManager.IsCompleted(stage);
#endif
            ProgressManager.MarkLevelComplete(stage, rank, seconds, moveCount);
            if (logDebugMessages) Debug.Log($"[Cube Shift] Stage {stage}: {moveCount} moves, rank {rank}.", this);

            GameplayFeedback.Win();
            result ??= CampaignResultView.Create(this);
            result.Show(activeLevel, stage, moveCount, seconds, rank, newBestMoves);
#if UNITY_ANDROID && !UNITY_EDITOR
            // A local storage problem deserves a clear result screen, not an ad. Passing
            // ineligible drops a prepared matching opportunity; no delayed impression.
            AdManager.NotifyChapterClear(stage,alreadyCompleted || ProgressManager.IsSessionOnly);
#endif
        }

        public void RestartLevel() => TryLoad(gameObject.scene.name);

        public void LoadNextLevel()
        {
            int number = LevelNumber;
            if (!complete || loading) return;
            if (!CampaignRules.IsLevel(number) || number == CampaignRules.LevelCount) { LoadMainMenu(); return; }
            TryLoad($"Level_{number + 1:00}");
        }

        public void LoadMainMenu()
        {
            if (loading || !Application.CanStreamedLevelBeLoaded(mainMenuSceneName)) return;
            MainMenuController.RequestAtlasOnArrival();
            TryLoad(mainMenuSceneName);
        }

        private void TryLoad(string name)
        {
            if (loading || string.IsNullOrEmpty(name)) return;
            if (!Application.CanStreamedLevelBeLoaded(name))
            {
                Debug.LogError($"[Cube Shift] Scene '{name}' is not in the build.", this);
                return;
            }
            loading = true;
            SetTimerRunning(false);
            Time.timeScale = 1f;
            SceneManager.LoadScene(name);
        }

        public void ExitGame()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}

using System.Collections;
using System.Collections.Generic;
using CubeShift.Core;
using CubeShift.LevelDesign;
using CubeShift.Tiles;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CubeShift.Player
{
    /// <summary>
    /// One accepted player input owns the full turn. Landings may enqueue forced steps, never
    /// another coroutine or history entry. Renderers and physics sensors do not decide the
    /// puzzle: the same grid, heights and tile flags are used on desktop and mobile.
    /// </summary>
    [RequireComponent(typeof(CubeFaceTracker))]
    public sealed class PlayerCubeController : MonoBehaviour
    {
        private const float QuarterTurn = 90f;
        [Header("Movement")]
        [SerializeField, Min(0.01f)] private float tileSize = 1f;
        [SerializeField, Min(0.01f)] private float cubeSize = 1f;
        [SerializeField, Min(0.01f)] private float moveDuration = 0.22f;
        [SerializeField] private Vector3 gridOrigin = Vector3.zero;
        [SerializeField, Range(1, 256)] private int undoLimit = 96;
        [SerializeField, Tooltip("Keep one fresh direction pressed in the last 80 ms of an ordinary roll. Held repeats never queue.")]
        private bool allowLateMoveBuffer = true;

        [Header("Fall and rewind")]
        [SerializeField, Min(0f)] private float restartDelayAfterFall = 0.55f;
        [SerializeField, Min(0.1f)] private float fallDistance = 3f;

        [Header("References")]
        [SerializeField] private CubeFaceTracker faceTracker;
        [SerializeField] private LevelManager levelManager;

        private readonly Dictionary<Vector2Int, TileBase> columns = new();
        private readonly PersonalRouteTape personalRoute = new();
        private CubeTurnHistory history;
        private bool turnInFlight, isMoving, isFalling, inLandingCallback, forcedQueued, boardSuspended;
        private bool turntableQueued;
        private Vector2Int lastMoveDirection;
        private TileBase currentTile;
        private Motion queued;
        private const float FreshWindow = .080f;
        private bool canBufferPlainRoll, appFocused = true, appSuspended, hierarchyInterrupted;
        private Vector3 expectedPlainLanding;
        private Vector2Int bufferedDirection;
        private UnityEngine.Object bufferOwner;
        private float remainingRollSeconds;
        private double bufferExpires;

        private struct Motion
        {
            public Vector2Int Direction;
            public int Steps;
            public bool EvaluateIntermediate;
        }

        public bool IsMoving => isMoving;
        public bool IsFalling => isFalling;
        public bool IsResolvingTurn => turnInFlight;
        public bool CanReceiveInput => !boardSuspended && appFocused && !appSuspended && isActiveAndEnabled &&
            Time.timeScale > 0f && !turnInFlight && !isFalling && !RunIsLocked;
        public bool CanUndo => history != null && history.Count != 0 && CanReceiveInput;
        public int UndoDepth => history != null ? history.Count : 0;
        public int RewindSerial { get; private set; }
        public CubeFace BottomFace => faceTracker != null ? faceTracker.CurrentBottomFace : CubeFace.White;
        public CubeFaceTracker FaceTracker => faceTracker;
        public LevelManager Manager => levelManager;
        public float CubeSize => cubeSize;
        public TileBase CurrentTile => currentTile;
        public Vector2Int CurrentCell => CellOf(currentTile != null ? currentTile.transform.position : transform.position);
        /// <summary>
        /// Meaningful only for an idle, bound board. Checks the immediate first step, not
        /// whether a forced chain beyond it is safe. No searches, side effects or allocations.
        /// </summary>
        public bool HasWalkableNeighbor => CanReceiveInput && history != null &&
            (HasFirstFloor(Vector2Int.up) || HasFirstFloor(Vector2Int.right) ||
             HasFirstFloor(Vector2Int.down) || HasFirstFloor(Vector2Int.left));
        public Vector2Int LastMoveDirection => lastMoveDirection;
        private bool RunIsLocked => levelManager != null && (levelManager.IsTransitioning || levelManager.IsLevelComplete);
        private bool MotionClockActive => appFocused && !appSuspended && Time.timeScale > 0f && isActiveAndEnabled;

        private void Awake()
        {
            if (faceTracker == null) faceTracker = GetComponent<CubeFaceTracker>();
            ResolveManager();
        }
        private void OnApplicationFocus(bool focused) { appFocused = focused; ClearBufferedInput(); }
        private void OnApplicationPause(bool paused) { appSuspended = paused; ClearBufferedInput(); }
        private void OnDisable()
        {
            ClearBufferedInput();
            // Unity stops a GameObject's coroutines when its parent or the GO is
            // deactivated, unlike disabling only this Behaviour. Do not touch other
            // objects during scene teardown; recover only if this actor comes back.
            if (Application.isPlaying && !gameObject.activeInHierarchy && turnInFlight && !RunIsLocked)
                hierarchyInterrupted = true;
        }
        private void OnEnable()
        {
            if (!hierarchyInterrupted) return;
            hierarchyInterrupted = false;
            if (!turnInFlight || boardSuspended || RunIsLocked) return;
            StopAllCoroutines();
            if (history != null && history.TryRestore(true, out CubeTurnHistory.Pose pose))
                ApplyRewind(pose, false);
            else
                StartCoroutine(FallAndRecover()); // a legacy unsupported spawn had no accepted input
        }

        private void ResolveManager()
        {
            if (levelManager != null) return;
            levelManager = LevelManager.Instance != null ? LevelManager.Instance : FindAnyObjectByType<LevelManager>();
        }

        /// <summary>Called by LevelBuilder after symbols and links are ready, before resetting the spawn.</summary>
        public void BindBoard(IReadOnlyList<TileBase> tiles, float spacing, Vector3 origin)
        {
            ClearBufferedInput();
            hierarchyInterrupted = false;
            boardSuspended = false;
            tileSize = Mathf.Max(0.01f, spacing);
            gridOrigin = origin;
            columns.Clear();
            List<ReversibleTile> mutable = new List<ReversibleTile>();
            foreach (TileBase tile in tiles)
            {
                if (tile == null || tile.gameObject.scene != gameObject.scene) continue;
                Vector2Int cell = CellOf(tile.transform.position);
                if (!columns.TryGetValue(cell, out TileBase other) || tile.transform.position.y > other.transform.position.y)
                    columns[cell] = tile;
                if (tile is ReversibleTile reversible) mutable.Add(reversible);
            }
            history = new CubeTurnHistory(mutable.ToArray(), Mathf.Clamp(undoLimit, 1, 256));
            Vector2Int here = CellOf(transform.position);
            personalRoute.Reset(here.x, here.y); // also covers legacy, manually placed boards
        }

        public void SuspendBoard()
        {
            ClearBufferedInput();
            hierarchyInterrupted = false;
            if (Application.isPlaying) StopAllCoroutines();
            boardSuspended = true;
            history = null;
            columns.Clear();
            personalRoute.Reset(0, 0);
            currentTile = null;
            turnInFlight = isMoving = isFalling = inLandingCallback = forcedQueued = turntableQueued = false;
        }

        private void EnsureBoard()
        {
            if (history != null) return;
            // Old hand-made mechanics test scenes have no LevelBuilder. Index their own tiles
            // once on demand, not the entire scene every turn or rendering frame.
            BindBoard(FindObjectsByType<TileBase>(FindObjectsInactive.Exclude), tileSize, gridOrigin);
            currentTile = FloorAt(transform.position);
        }

        public bool TryMove(Vector2Int direction) => TryManualMove(direction, true);
        public bool TrySafeMove(Vector2Int direction) => TryManualMove(direction, false);

        /// <summary>Fresh edge only. A held key, stick repeat, swipe or solver call must use
        /// TryMove instead. Acknowledges only the slot, not a started/counted turn.</summary>
        public bool TryQueueFreshMove(Vector2Int input, UnityEngine.Object owner = null)
        {
            if (!allowLateMoveBuffer || !canBufferPlainRoll || bufferedDirection != Vector2Int.zero ||
                !turnInFlight || !isMoving || isFalling || !appFocused || appSuspended || boardSuspended ||
                !isActiveAndEnabled || Time.timeScale <= 0f || RunIsLocked ||
                remainingRollSeconds > FreshWindow * Time.timeScale ||
                !GridDirectionUtility.TryNormalize(input, out Vector2Int dir) || dir != input)
                return false;
            // Judge from the true next centre, never the interpolated cube. A deliberate
            // direct move can still fall; an early tap may not send the player into a gap.
            if (!TryPlanStep(expectedPlainLanding, dir, out _, out TileBase floor) || floor == null) return false;
            bufferedDirection = dir;
            bufferOwner = owner;
            bufferExpires = Time.unscaledTimeAsDouble + FreshWindow;
            return true;
        }

        /// <summary>Pause/Notes may open and close before an input adapter samples a frame.
        /// A UI interruption invalidates both a buffered edge and any held-repeat latch.</summary>
        public int InputInterruptionSerial { get; private set; }
        public void CancelBufferedInput()
        {
            unchecked { InputInterruptionSerial++; }
            ClearBufferedInput();
        }

        private void ClearBufferedInput()
        {
            canBufferPlainRoll = false;
            bufferedDirection = Vector2Int.zero;
            bufferOwner = null;
            remainingRollSeconds = float.PositiveInfinity;
            bufferExpires = 0d;
        }

        internal void CancelBufferedInputFrom(UnityEngine.Object owner)
        {
            // Unplugging a pad must not cancel a simultaneous tap from the keyboard.
            if (bufferedDirection != Vector2Int.zero && bufferOwner == owner) ClearBufferedInput();
        }

        private bool TryManualMove(Vector2Int input, bool allowFalls)
        {
            if (!CanReceiveInput || !GridDirectionUtility.TryNormalize(input, out Vector2Int dir)) return false;
            ResolveManager();
            // A hand-authored manager may appear after this cube's Awake. Its result
            // or scene-transition latch applies before a turn snapshot can be opened.
            if (RunIsLocked) return false;
            EnsureBoard();
            if (!TryPlanStep(transform.position, dir, out Vector3 planned, out TileBase floor) || (!allowFalls && floor == null))
            {
                GameplayFeedback.PlayReject();
                return false;
            }

            ClearBufferedInput();
            canBufferPlainRoll = allowLateMoveBuffer && floor is NormalTile;
            expectedPlainLanding = planned;
            history.Begin(new CubeTurnHistory.Pose
            {
                Position = transform.position, Rotation = transform.rotation,
                Faces = faceTracker.CaptureOrientation(), LastDirection = lastMoveDirection,
                StandingTile = currentTile, Moves = levelManager != null ? levelManager.MoveCount : 0,
                Objectives = levelManager != null ? levelManager.CompletedObjectives : LevelObjective.None
            });
            turnInFlight = isMoving = true;
            levelManager?.RegisterMove();
            StartCoroutine(ResolveTurn(new Motion { Direction = dir, Steps = 1, EvaluateIntermediate = true }));
            return true;
        }

        /// <summary>
        /// Only a landing can request an automatic continuation. A two-cell jump preflights
        /// both cells, so it cannot half-launch through a blocked door or over a height cliff.
        /// Empty middle cells are legal; empty final cells will fall and roll the turn back.
        /// </summary>
        public bool TryForcedMove(Vector2Int gridDirection, int stepCount = 1, bool evaluateIntermediateTiles = true)
        {
            if (!inLandingCallback || !turnInFlight || isFalling || RunIsLocked || forcedQueued || turntableQueued ||
                !GridDirectionUtility.TryNormalize(gridDirection, out Vector2Int dir)) return false;
            int count = Mathf.Max(1, stepCount);
            Vector3 cursor = transform.position;
            for (int i = 0; i < count; i++)
            {
                if (!TryPlanStep(cursor, dir, out Vector3 target, out _)) return false;
                cursor = target;
            }
            queued = new Motion { Direction = dir, Steps = count, EvaluateIntermediate = evaluateIntermediateTiles };
            ClearBufferedInput();
            forcedQueued = true;
            return true;
        }

        /// <summary>The turntable rotates the cube in place; this is part of the landing input.</summary>
        public bool TryTurntable()
        {
            if (!inLandingCallback || !turnInFlight || isFalling || RunIsLocked || forcedQueued || turntableQueued) return false;
            ClearBufferedInput();
            turntableQueued = true;
            return true;
        }

        public bool UndoLastMove()
        {
            ClearBufferedInput();
            if (!CanUndo || !history.TryRestore(false, out CubeTurnHistory.Pose pose)) return false;
            ApplyRewind(pose);
            return true;
        }

        private void ApplyRewind(CubeTurnHistory.Pose pose, bool playSound = true)
        {
            ClearBufferedInput();
            // No enter/leave callbacks: they would consume the states we just restored.
            transform.SetPositionAndRotation(pose.Position, pose.Rotation);
            faceTracker.RestoreOrientation(pose.Faces);
            currentTile = pose.StandingTile;
            lastMoveDirection = pose.LastDirection;
            personalRoute.Truncate(pose.Moves);
            turnInFlight = isMoving = isFalling = inLandingCallback = forcedQueued = turntableQueued = false;
            levelManager?.RestoreTurnState(pose.Moves, pose.Objectives);
            unchecked { RewindSerial++; }
            if (playSound) GameplayFeedback.PlayUndo();
        }

        public bool WouldFall(Vector2Int input)
        {
            // Looking at a retired board must not rebind its old tiles and unlock input.
            if (!CanReceiveInput || !GridDirectionUtility.TryNormalize(input, out Vector2Int dir)) return false;
            EnsureBoard();
            return TryPlanStep(transform.position, dir, out _, out TileBase tile) && tile == null;
        }

        public void ResetForLevel(Vector3 spawnPosition)
        {
            ClearBufferedInput();
            hierarchyInterrupted = false;
            if (Application.isPlaying) StopAllCoroutines();
            turnInFlight = isMoving = isFalling = inLandingCallback = forcedQueued = turntableQueued = false;
            lastMoveDirection = Vector2Int.zero;
            history?.Clear();
            transform.SetPositionAndRotation(spawnPosition, Quaternion.identity);
            if (faceTracker == null) faceTracker = GetComponent<CubeFaceTracker>();
            faceTracker?.ResetDefaultOrientation();
            currentTile = FloorAt(spawnPosition);
            Vector2Int spawn = CellOf(spawnPosition);
            personalRoute.Reset(spawn.x, spawn.y);
            if (Application.isPlaying && !RunIsLocked) levelManager?.ResetAttemptForSpawn();
        }

        public bool IsStandingOn(TileBase tile) =>
            tile != null && !isMoving && !isFalling && currentTile == tile && tile.ProvidesFloor;

        internal bool IsLandingOn(TileBase tile) =>
            turnInFlight && inLandingCallback && IsStandingOn(tile);

        // Compatibility for hand-authored scenes. Rechecking a cell never fires a button,
        // toggle or goal twice. Only a newly evaluated landing emits those events.
        public void RecheckStandingTile() { CheckCurrentTile(); }
        public void CheckCurrentTile()
        {
            if (!CanReceiveInput) return;
            EnsureBoard();
            TileBase floor = FloorAt(transform.position);
            if (floor != null) { currentTile = floor; return; }
            turnInFlight = true;
            StartCoroutine(FallAndRecover());
        }

        private IEnumerator ResolveTurn(Motion motion)
        {
            Vector3 logicalPosition = transform.position;
            Vector2Int command = motion.Direction, startCell = CellOf(logicalPosition);
            int physicalRolls = 0;
            bool straight = true;
            while (true)
            {
                forcedQueued = false;
                for (int i = 0; i < motion.Steps; i++)
                {
                    // Programmatic scene changes can invalidate a preflight. Never allow a
                    // stale landing to write progress into another scene or a completed run.
                    if (RunIsLocked) { turnInFlight = isMoving = false; yield break; }
                    if (!TryPlanStep(logicalPosition, motion.Direction, out Vector3 target, out TileBase floor))
                    {
                        yield return FallAndRecover();
                        yield break;
                    }
                    bool land = motion.EvaluateIntermediate || i + 1 == motion.Steps;
                    bool jump = !motion.EvaluateIntermediate && motion.Steps > 1;
                    isMoving = true;
                    yield return RollStep(logicalPosition, target, motion.Direction, jump ? i : -1, motion.Steps);
                    // The nested animation's last frame and this parent continuation
                    // need not share a dispatcher tick. Recheck before any domain effect.
                    while (!MotionClockActive && !RunIsLocked) { ClearBufferedInput(); yield return null; }
                    if (RunIsLocked) { turnInFlight = isMoving = false; yield break; }
                    physicalRolls++;
                    if (motion.Direction != command) straight = false;
                    logicalPosition = target;
                    lastMoveDirection = motion.Direction;
                    faceTracker.Roll(motion.Direction);

                    if (currentTile != null) currentTile.OnPlayerLeft(this);
                    currentTile = null;
                    if (!land) continue;
                    isMoving = false;
                    // A script/event may have removed the target's floor during the roll.
                    if (floor == null || !floor.ProvidesFloor)
                    {
                        yield return FallAndRecover();
                        yield break;
                    }
                    currentTile = floor;
                    GameplayFeedback.Roll(target);
                    inLandingCallback = true;
                    floor.OnPlayerLanded(this);
                    inLandingCallback = false;
                    if (turntableQueued)
                    {
                        turntableQueued = false;
                        isMoving = true;
                        yield return TurnOnPad();
                        while (!MotionClockActive && !RunIsLocked) yield return null;
                        if (RunIsLocked) { turnInFlight = isMoving = false; yield break; }
                        isMoving = false;
                    }
                    if (forcedQueued || RunIsLocked) break;
                }
                if (!forcedQueued || RunIsLocked) break;
                motion = queued;
            }
            history.Commit();
            // A scene transition can interrupt a coroutine; only a stable real goal
            // landing may publish. A failed/pending forced chain never reaches this boundary.
            bool wonHere = levelManager != null && levelManager.IsLevelComplete &&
                currentTile is GoalTile && IsStandingOn(currentTile);
            if (!RunIsLocked || wonHere)
            {
                Vector2Int end = CurrentCell;
                straight &= (long)startCell.x + (long)command.x * physicalRolls == end.x &&
                    (long)startCell.y + (long)command.y * physicalRolls == end.y;
                personalRoute.Append(straight ? command.x : 0, straight ? command.y : 0,
                    startCell.x, startCell.y, end.x, end.y, (int)BottomFace);
                if (wonHere)
                    PersonalRouteNotebook.TryKeep(levelManager.ActiveLevel, levelManager.LevelNumber, levelManager.MoveCount, personalRoute);
            }
            isMoving = turnInFlight = false;
            var next = bufferedDirection;
            bool fresh = canBufferPlainRoll && Time.unscaledTimeAsDouble <= bufferExpires;
            ClearBufferedInput();
            if (fresh && next != Vector2Int.zero && CanReceiveInput &&
                TryPlanStep(transform.position, next, out _, out TileBase nextFloor) && nextFloor != null)
                TryManualMove(next, false); // a new voluntary turn, never part of the old snapshot
        }

        private IEnumerator RollStep(Vector3 start, Vector3 target, Vector2Int direction, int jumpStep, int stepCount)
        {
            Vector3 world = GridDirectionUtility.ToWorldDirection(direction);
            Vector3 axis = Vector3.Cross(Vector3.up, world);
            Vector3 pivot = start + world * (tileSize * 0.5f) - Vector3.up * (cubeSize * 0.5f);
            Vector3 radius = start - pivot;
            Quaternion startRotation = transform.rotation;
            Quaternion finish = Quaternion.AngleAxis(QuarterTurn, axis);
            Vector3 correction = target - (pivot + finish * radius);
            float duration = Mathf.Max(0.01f, moveDuration);
            float elapsed = 0f;
            while (elapsed < duration)
            {
                if (!MotionClockActive) { ClearBufferedInput(); yield return null; continue; }
                elapsed += Time.deltaTime;
                if (canBufferPlainRoll) remainingRollSeconds = Mathf.Max(0f, duration - elapsed);
                float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / duration));
                Quaternion roll = Quaternion.AngleAxis(QuarterTurn * t, axis);
                Vector3 center = pivot + roll * radius + correction * t + JumpLift(jumpStep, stepCount, t);
                transform.SetPositionAndRotation(center, roll * startRotation);
                yield return null;
            }
            // The previous yield can coincide exactly with t=1. Never evaluate or
            // save that landing behind a paused modal or during an OS focus gap.
            while (!MotionClockActive) { ClearBufferedInput(); yield return null; }
            transform.SetPositionAndRotation(target + JumpLift(jumpStep, stepCount, 1f), SnapRotation(finish * startRotation));
        }

        private Vector3 JumpLift(int step, int count, float t)
        {
            if (step < 0 || step + t >= count) return Vector3.zero;
            return Vector3.up * (Mathf.Sin(Mathf.PI * (step + t) / count) * tileSize * 0.65f);
        }

        private IEnumerator TurnOnPad()
        {
            Quaternion start = transform.rotation;
            Quaternion end = Quaternion.AngleAxis(QuarterTurn, Vector3.up) * start;
            if (!PresentationSettings.ReducedEffects)
            {
                float duration = Mathf.Clamp(moveDuration * .68f, .08f, .18f);
                for (float elapsed = 0f; elapsed < duration;)
                {
                    if (!MotionClockActive) { yield return null; continue; }
                    elapsed += Time.deltaTime;
                    float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / duration));
                    transform.rotation = Quaternion.AngleAxis(QuarterTurn * t, Vector3.up) * start;
                    yield return null;
                }
            }
            while (!MotionClockActive) yield return null;
            transform.rotation = SnapRotation(end);
            faceTracker.TurnClockwise();
        }

        private IEnumerator FallAndRecover()
        {
            ClearBufferedInput();
            isMoving = false;
            isFalling = true;
            GameplayFeedback.PlayFall();
            Vector3 start = transform.position;
            Quaternion rotation = transform.rotation;
            Quaternion fallRotation = rotation * Quaternion.Euler(25f, 0f, 25f);
            float elapsed = 0f;
            while (elapsed < restartDelayAfterFall)
            {
                if (!MotionClockActive) { yield return null; continue; }
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / Mathf.Max(0.001f, restartDelayAfterFall));
                transform.SetPositionAndRotation(start + Vector3.down * (fallDistance * t * t), Quaternion.Slerp(rotation, fallRotation, t));
                yield return null;
            }
            while (!MotionClockActive) yield return null;
            if (RunIsLocked) yield break;
            if (history != null && history.TryRestore(true, out CubeTurnHistory.Pose pose))
            {
                ApplyRewind(pose);
                yield break;
            }
            // Only a legacy scene with no valid input boundary needs a full restart.
            if (levelManager != null) { levelManager.RestartLevel(); yield break; }
            Scene scene = gameObject.scene;
            if (scene.buildIndex >= 0) SceneManager.LoadScene(scene.buildIndex);
            else if (!string.IsNullOrEmpty(scene.name)) SceneManager.LoadScene(scene.name);
            else Debug.LogWarning("Cannot recover: no valid board or scene.", this);
        }

        private Vector2Int CellOf(Vector3 world) => new Vector2Int(
            Mathf.RoundToInt((world.x - gridOrigin.x) / tileSize), Mathf.RoundToInt((world.z - gridOrigin.z) / tileSize));

        private TileBase FloorAt(Vector3 world)
        {
            return columns.TryGetValue(CellOf(world), out TileBase tile) && tile != null && tile.ProvidesFloor ? tile : null;
        }

        private bool TryPlanStep(Vector3 start, Vector2Int dir, out Vector3 target, out TileBase floor)
        {
            Vector2Int cell = CellOf(start) + dir;
            target = new Vector3(gridOrigin.x + cell.x * tileSize, start.y, gridOrigin.z + cell.y * tileSize);
            floor = FloorAt(target);
            if (floor == null) return true;
            float y = floor.transform.position.y + 0.1f + cubeSize * 0.5f;
            if (Mathf.Abs(y - start.y) > 1.01f * tileSize || !floor.CanEnter(this)) return false;
            target.y = y;
            return true;
        }

        private bool HasFirstFloor(Vector2Int direction) =>
            TryPlanStep(transform.position, direction, out _, out TileBase floor) && floor != null;

        private static Quaternion SnapRotation(Quaternion rotation)
        {
            // Snap two orthogonal axes rather than rounded Euler angles at a gimbal singularity.
            return Quaternion.LookRotation(Cardinal(rotation * Vector3.forward), Cardinal(rotation * Vector3.up));
        }

        private static Vector3 Cardinal(Vector3 v)
        {
            float x = Mathf.Abs(v.x), y = Mathf.Abs(v.y), z = Mathf.Abs(v.z);
            if (x >= y && x >= z) return v.x >= 0f ? Vector3.right : Vector3.left;
            if (y >= z) return v.y >= 0f ? Vector3.up : Vector3.down;
            return v.z >= 0f ? Vector3.forward : Vector3.back;
        }
    }
}

// Real Play Mode integration gate. Does not fake a landing or call CompleteLevel.
// Usage and isolated-save requirements: Tools/CampaignQA/README.md.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using CubeShift.Core;
using CubeShift.LevelDesign;
using CubeShift.Player;
using CubeShift.Tiles;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace CubeShift.EditorTools
{
    [InitializeOnLoad]
    public static partial class CampaignQAReplay
    {
        private const string Key = "CubeShift.IntegrationQA.";
        private enum Phase { NewSession, WaitMenu, WaitStage, Decide, WaitMove, Resend, WaitResend, WaitFall, WaitProbe, FinalMenu, PersonalSend, PersonalSettled, TrapSend, TrapSettled, TrapUndo, TrapAgain,
            BufferSend, BufferSettle, BufferUndo, OpenRecoveryPause, RecoveryPause, RecoveryConfirm,
            RecoveryCancel, RecoverySecondPause, RecoverySecondConfirm }
        private static Phase phase;
        private static int level, last, cursor, replayCursor, arrivalFrame, undos, falls, rotorUndos, levelsPassed, stepFrame, probeIndex, probeDepth, probeCount;
        private static double deadline;
        private static string engineError;
        private static bool firstFallChecked, menuChecked, reporting;
        private static LevelData data;
        private static LevelManager manager;
        private static PlayerCubeController player;
        private static TileBase[] tiles;
        private static ReversibleTile[] mutable;
        private static List<Expected> expected;
        private static Dictionary<string, List<Expected>> oracle;
        private static Dictionary<string, Dictionary<int, List<Probe>>> probes;
        private static Dictionary<int, List<Probe>> stageProbes;
        private static Probe pendingProbe;
        private static string diagnosticCase;
        private sealed class Probe
        {
            public char input;
            public string action, label;
            public Expected after;
        }
        private static readonly List<Snapshot> snapshots = new();
        private static readonly HashSet<int> inspectedNotebooks = new();

        private sealed class Expected
        {
            public int turn, x, z, completed;
            public char input;
            public string faces, dynamic;
        }

        // Independent of the controller's ring: compare all six faces, mutable tiles
        // (including optional plate/button state), position, visual quaternion and HUD counters.
        private sealed class Snapshot
        {
            private readonly Vector3 position = player.transform.position;
            private readonly Quaternion rotation = player.transform.rotation;
            private readonly string faces = Faces();
            private readonly LevelObjective objectives = manager.CompletedObjectives;
            private readonly int moves = manager.MoveCount;
            private readonly Vector2Int direction = player.LastMoveDirection;
            private readonly TileBase standing = player.CurrentTile;
            private readonly int[] cells = mutable.Select(t => t.CaptureTurnState()).ToArray();
            public void AssertRestored(string what)
            {
                Check(Vector3.Distance(position, player.transform.position) < 0.002f, what + ": position");
                Check(Quaternion.Angle(rotation, player.transform.rotation) < 0.15f, what + ": transform rotation");
                Check(faces == Faces(), what + ": logical orientation");
                Check(direction == player.LastMoveDirection && standing == player.CurrentTile, what + ": last direction/standing cell");
                Check(moves == manager.MoveCount && objectives == manager.CompletedObjectives, what + ": moves or objectives");
                for (int i = 0; i < cells.Length; i++)
                    Check(cells[i] == mutable[i].CaptureTurnState(), what + ": " + mutable[i].name);
            }
        }

        static CampaignQAReplay()
        {
            EditorApplication.update += Tick;
            Application.logMessageReceived += OnLog;
        }

        // The session flag survives the edit->play domain reload. With -quit Unity
        // would terminate before the asynchronous replay, so refuse it explicitly.
        public static void Run()
        {
            try
            {
                if (!Application.isBatchMode)
                {
                    Debug.LogWarning("[CampaignQA] Batch mode only; the running interactive editor and saves were not changed.");
                    return;
                }
                string[] args = Environment.GetCommandLineArgs();
                Check(!args.Contains("-quit"), "omit -quit: CampaignQAReplay owns termination");
                Check(!EditorApplication.isPlayingOrWillChangePlaymode, "start in Edit Mode");
                int from = ArgInt(args, "-cubeQAFrom", 1), to = ArgInt(args, "-cubeQATo", CampaignRules.LevelCount);
                Check(from >= 1 && to >= from && to <= CampaignRules.LevelCount, "invalid level range");
                string path = Arg(args, "-cubeQAOracle", Path.Combine("Tools", "CampaignQA", "turns.tsv"));
                if (!Path.IsPathRooted(path))
                    path = Path.Combine(Path.GetFullPath(Path.Combine(Application.dataPath, "..")), path);
                Check(File.Exists(path), "missing independent solver oracle: " + path);
                string probePath = Arg(args, "-cubeQAProbes", Path.Combine("Tools", "CampaignQA", "probes.tsv"));
                if (!Path.IsPathRooted(probePath))
                    probePath = Path.Combine(Path.GetFullPath(Path.Combine(Application.dataPath, "..")), probePath);
                string recoveryPath = Arg(args, "-cubeQARecovery", Path.Combine("Tools","CampaignQA","recovery.tsv"));
                if (!Path.IsPathRooted(recoveryPath))
                    recoveryPath = Path.Combine(Path.GetFullPath(Path.Combine(Application.dataPath,"..")),recoveryPath);
                Check(File.Exists(recoveryPath), "missing exhaustive recovery witnesses: "+recoveryPath);
                SessionState.SetString(Key+"recovery",recoveryPath);
                Check(File.Exists(probePath), "missing independent branch-probe oracle: " + probePath);
                SessionState.SetString(Key + "probes", probePath);
                var menu = AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/Scenes/MainMenu.unity");
                Check(menu != null, "MainMenu.unity missing");
                SessionState.SetBool(Key + "skipAtlas", args.Contains("-cubeQASkipAtlas"));
                SessionState.SetInt(Key + "from", from);
                SessionState.SetInt(Key + "to", to);
                SessionState.SetString(Key + "oracle", path);
                SessionState.SetBool(Key + "run", true);
                SessionState.SetBool(Key + "entered", false);
                SessionState.SetFloat(Key + "bootDeadline", (float)(EditorApplication.timeSinceStartup + 240));
                EditorSceneManager.playModeStartScene = menu;
                EditorApplication.isPlaying = true;
            }
            catch (Exception ex) { Finish(false, ex.ToString()); }
        }

        private static string Arg(string[] args, string key, string fallback)
        {
            int i = Array.IndexOf(args, key);
            if (i < 0) return fallback;
            Check(i+1 < args.Length, key + " needs a value");
            return args[i+1];
        }
        private static int ArgInt(string[] args, string key, int fallback) =>
            int.Parse(Arg(args, key, fallback.ToString(CultureInfo.InvariantCulture)), CultureInfo.InvariantCulture);

        private static void OnLog(string msg, string stack, LogType type)
        {
            if (!reporting && SessionState.GetBool(Key+"run", false) && engineError == null &&
                (type == LogType.Exception || type == LogType.Assert || type == LogType.Error))
                engineError = msg + "\n" + stack;
        }

        private static void Tick()
        {
            if (!SessionState.GetBool(Key + "run", false)) return;
            try
            {
                Check(engineError == null, "Unity error: " + engineError);
                if (!EditorApplication.isPlaying)
                {
                    Check(!SessionState.GetBool(Key+"entered", false), "Play Mode stopped early");
                    Check(EditorApplication.timeSinceStartup < SessionState.GetFloat(Key+"bootDeadline", 0), "entering Play Mode timed out");
                    return;
                }
                if ((int)phase >= (int)Phase.TrapSend)
                {
                    if (!RunRecoveryTick()) Check(EditorApplication.timeSinceStartup < deadline, "timeout in "+phase);
                    return;
                }
                switch (phase)
                {
                    case Phase.NewSession:
                        SessionState.SetBool(Key+"entered", true);
                        ProgressManager.BeginTemporarySession();   // in-memory; never clear or seed real PlayerPrefs
                        level = SessionState.GetInt(Key+"from", 1);
                        last = SessionState.GetInt(Key+"to", CampaignRules.LevelCount);
                        oracle = ReadOracle(SessionState.GetString(Key+"oracle", ""));
                        trapPaths = ReadOracle(SessionState.GetString(Key+"recovery",""));
                        probes = ReadProbes(SessionState.GetString(Key+"probes", ""));
                        Debug.Log($"[CampaignQA] Starting real Play Mode levels {level:00}..{last:00}");
                        arrivalFrame = Time.frameCount;
                        Enter(Phase.WaitMenu);
                        return;
                    case Phase.WaitMenu:
                        if (SceneManager.GetActiveScene().name != "MainMenu" || Time.frameCount < arrivalFrame+2) break;
                        if (!menuChecked)
                        {
                            if (!SessionState.GetBool(Key+"skipAtlas", false)) CampaignMenuQA.VerifyFreshAtlas();
                            menuChecked = true;
                        }
                        if (level == 1)
                        {
                            if (!ClickButton("Continue")) break; // actual home screen path
                        }
                        else
                        {
                            // A deliberate level-range run is a test fixture, not an unlocked save.
                            // All subsequent levels (and the full 1..50 run) go through normal progression.
                            SceneManager.LoadScene(SceneName());
                        }
                        PrepareStage();
                        return;
                    case Phase.WaitStage:
                        if (SceneManager.GetActiveScene().name != SceneName()) break;
                        if (arrivalFrame < 0) { arrivalFrame = Time.frameCount; break; }
                        if (Time.frameCount < arrivalFrame+2) break;
                        manager = LevelManager.Instance;
                        player = Object.FindAnyObjectByType<PlayerCubeController>();
                        if (manager == null || player == null || manager.ActiveLevel == null ||
                            manager.ActiveLevel.LevelName != SceneName() || !player.CanReceiveInput) break;
                        InspectStage();
                        if (!BeginPersonalPass() && !BeginRecoveryIfNeeded()) Enter(Phase.Decide);
                        return;
                    case Phase.PersonalSend:
                        if (!player.CanReceiveInput) break;
                        RunPersonalSend(); return;
                    case Phase.PersonalSettled:
                        if (!Settled()) break;
                        FinishPersonalStep(); return;
                    case Phase.Decide:
                        if (!player.CanReceiveInput) break;
                        if (!firstFallChecked)
                        {
                            firstFallChecked = true;
                            if (TestVoid()) return;
                        }
                        if (stageProbes.TryGetValue(cursor, out var alternatives) && probeIndex < alternatives.Count)
                        {
                            StartProbe(alternatives[probeIndex++]);
                            return;
                        }
                        diagnosticCase = null;
                        Check(cursor + 1 < expected.Count, "all supplied inputs used without completing");
                        Check(!manager.IsLevelComplete, "early goal");
                        Send(expected[cursor+1], Phase.WaitMove);
                        return;
                    case Phase.WaitFall:
                        if (Time.frameCount <= stepFrame || !player.CanReceiveInput) break;
                        snapshots[0].AssertRestored("void rollback");
                        Check(player.UndoDepth == 0, "void roll polluted initial undo history");
                        AssertExpected(0);
                        falls++;
                        Enter(Phase.Decide);
                        return;
                    case Phase.WaitProbe:
                        if (Time.frameCount <= stepFrame || player.IsResolvingTurn || player.IsMoving || player.IsFalling) break;
                        Check(!manager.IsLevelComplete, "an alternative input unexpectedly completed/advanced the level");
                        AssertBoard(pendingProbe.after);
                        if (pendingProbe.action=="MOVE")
                            Check(player.LastMoveDirection==Vector(pendingProbe.input),"side input lost its arrival direction");
                        if (pendingProbe.action == "MOVE")
                        {
                            Check(player.UndoLastMove(), "could not undo an accepted alternative input");
                        }
                        else
                        {
                            Check(player.UndoDepth == probeDepth, "rolled-back alternative polluted undo stack");
                        }
                        snapshots[cursor].AssertRestored("side input");
                        AssertExpected(cursor);
                        probeCount++;
                        Enter(Phase.Decide);
                        return;
                    case Phase.WaitMove:
                        if (Time.frameCount <= stepFrame || player.IsResolvingTurn || player.IsMoving || player.IsFalling) break;
                        cursor++;
                        probeIndex = 0;
                        AssertExpected(cursor);
                        if (cursor == expected.Count-1)
                        {
                            Check(manager.IsLevelComplete, "last physical landing did not complete level");
                            VerifyProgressAndContinue();
                            return;
                        }
                        Check(!manager.IsLevelComplete, "completed before final supplied input");
                        snapshots.Add(new Snapshot());
                        if (player.CurrentTile is TurntableTile) rotorUndos++;
                        int rewind = cursor == 4 ? Math.Min(3, player.UndoDepth) : 1;
                        Check(rewind >= 1, "successful manual turn created no undo");
                        for (int n = 1; n <= rewind; n++)
                        {
                            Check(player.UndoLastMove(), "Undo rejected");
                            snapshots[cursor-n].AssertRestored("undo " + n);
                            AssertExpected(cursor-n);
                            undos++;
                        }
                        replayCursor = cursor-rewind;
                        Enter(Phase.Resend);
                        return;
                    case Phase.Resend:
                        if (!player.CanReceiveInput) break;
                        Send(expected[replayCursor+1], Phase.WaitResend);
                        return;
                    case Phase.WaitResend:
                        if (Time.frameCount <= stepFrame || player.IsResolvingTurn || player.IsMoving || player.IsFalling) break;
                        replayCursor++;
                        snapshots[replayCursor].AssertRestored("replay after undo");
                        AssertExpected(replayCursor);
                        Enter(replayCursor == cursor ? Phase.Decide : Phase.Resend);
                        return;
                    case Phase.FinalMenu:
                        if (SceneManager.GetActiveScene().name != "MainMenu" || Time.frameCount < arrivalFrame+2) break;
                        if (SessionState.GetInt(Key+"from",1) == 1) Check(rotorUndos > 0, "no turntable rewind tested in the full campaign");
                        Check(ProgressManager.UnlockedLevel == CampaignRules.LevelCount, "phantom level unlocked after finale");
                        var finalButtons = Object.FindObjectsByType<Button>(FindObjectsInactive.Exclude)
                            .Where(b => b.gameObject.scene == SceneManager.GetActiveScene() && b.gameObject.activeInHierarchy)
                            .Select(b => b.name).ToArray();
                        CampaignMenuQA.VerifySceneInput();
                        Check(finalButtons.Contains("Stage 41") && finalButtons.Contains("Stage 50"),
                            "final Continue did not return to the last atlas chapter");
                        Finish(true, "final stage returned to MainMenu");
                        return;
                }
                Check(EditorApplication.timeSinceStartup < deadline, "timeout waiting for " + phase);
            }
            catch (Exception ex) { Finish(false, ex.ToString()); }
        }

        private static void PrepareStage() { arrivalFrame = -1; Enter(Phase.WaitStage); }
        private static string SceneName() => "Level_" + level.ToString("00", CultureInfo.InvariantCulture);
        private static void Enter(Phase next)
        {
            phase = next;
            deadline = EditorApplication.timeSinceStartup + (next == Phase.WaitStage || next == Phase.WaitMenu ? 90 : 40);
        }

        private static bool ClickButton(string name, bool resultOnly = false)
        {
            var matches = Object.FindObjectsByType<Button>(FindObjectsInactive.Exclude)
                .Where(b => b.gameObject.scene == SceneManager.GetActiveScene() && b.name == name && b.IsInteractable() &&
                            (!resultOnly || b.GetComponentInParent<CampaignResultView>() != null)).ToArray();
            if (matches.Length == 0) return false;
            Check(matches.Length == 1, "ambiguous active button " + name);
            matches[0].onClick.Invoke();
            return true;
        }

        private static void InspectStage()
        {
            data = manager.ActiveLevel;
            Check(oracle.TryGetValue(data.LevelName, out expected), "missing turn oracle");
            Check(probes.TryGetValue(data.LevelName, out stageProbes), "missing alternative-input oracle");
            Check(data.ParMoves > 0 && expected.Count == data.ParMoves + 1, "oracle length/par mismatch");
            string route = ParseRoute(data.VerifiedSolution);
            Check(route == string.Concat(expected.Skip(1).Select(e => e.input)), "asset route is different from certified oracle");
            var byCell = new Dictionary<Vector2Int, TileBase>();
            foreach (var tile in Object.FindObjectsByType<TileBase>(FindObjectsInactive.Exclude))
            {
                if (tile.gameObject.scene == SceneManager.GetActiveScene())
                    Check(byCell.TryAdd(tile.GridPosition, tile), "duplicate runtime tile at " + tile.GridPosition);
            }
            Check(byCell.Count == data.Tiles.Count, $"runtime/asset tile count mismatch ({byCell.Count}/{data.Tiles.Count})");
            tiles = data.Tiles.Select(t => byCell[t.Coordinate]).ToArray();
            mutable = tiles.OfType<ReversibleTile>().ToArray();
            // Production prefab geometry: no missing scene wiring, actor stamp or extra tile meshes.
            Mesh ceramic=null;
            foreach(var t in tiles)
            {
                Transform surface=t is ToggleBridgeTile bridge ? bridge.SymbolParent : t.transform;
                var m=surface.GetComponent<MeshFilter>()?.sharedMesh;
                Check(m!=null && m.name=="Atlas / chamfered ceramic floor" && m.GetIndexCount(0)==132,
                      "the imported floor is missing the 44-triangle finish");
                if (ceramic==null) ceramic=m; else Check(m==ceramic,"the room duplicates a per-tile finish mesh");
                Check(t.GetComponent<BoxCollider>()!=null,"visual finish replaced the stepping collider");
            }
            var print=UnityEngine.Object.FindAnyObjectByType<CampaignContactShade>();
            var printMat=Resources.Load<Material>("CubeShift/FloorContact");
            Check(printMat!=null,"contact material missing");
            if(printMat.shader.isSupported)
            {
                Check(print!=null && print.VisibleFragments>0 && print.VisibleFragments<=9 &&
                      print.GetComponentsInChildren<Collider>(true).Length==0 && print.GetComponent<MeshRenderer>()?.sharedMaterial==printMat,
                      "invalid live contact receiver pool or physics intrusion");
            }
            CircuitFeedbackChecks.InspectLive();
            CursorStart();
            CampaignMenuQA.VerifySceneInput();
            if ((level == 1 || level == 28) && !SessionState.GetBool(Key + "skipAtlas", false)
                && inspectedNotebooks.Add(level))
            {
                var before = new Snapshot();
                CampaignMenuQA.VerifyStageNotebook(level);
                before.AssertRestored("read-only bilingual notebook");
                AssertExpected(0);
            }
        }

        private static void CursorStart()
        {
            cursor = replayCursor = probeIndex = 0;
            diagnosticCase = null;
            firstFallChecked = false;
            snapshots.Clear();
            snapshots.Add(new Snapshot());
            Check(!manager.IsLevelComplete && player.UndoDepth == 0, "dirty scene start");
            AssertExpected(0);
            // Accelerate real scaled time only after normal Start() and readiness.
            // No teleport, artificial objective or external mutation of tile state.
            Check(Time.timeScale > 0f, "unexpected paused stage at start");
            Time.timeScale = 4f;
        }

        private static bool TestVoid()
        {
            Vector2Int start = data.StartPosition;
            var occupied = new HashSet<Vector2Int>(data.Tiles.Select(t => t.Coordinate));
            foreach (char d in "URDL")
            {
                var v = Vector(d);
                if (occupied.Contains(start + v)) continue;
                Check(player.TryMove(v), "intentional unsupported input did not start normal fall");
                Check(manager.MoveCount == 1, "accepted off-board input was never registered before recovery");
                stepFrame = Time.frameCount;
                Enter(Phase.WaitFall);
                return true;
            }
            return false;
        }

        private static void StartProbe(Probe p)
        {
            pendingProbe = p;
            diagnosticCase = p.label + " / " + p.input;
            probeDepth = player.UndoDepth;
            bool accepted = player.TryMove(Vector(p.input));
            if (p.action == "BLOCK")
            {
                Check(!accepted, "controller accepted an input that must be blocked");
                snapshots[cursor].AssertRestored("blocked side input");
                Check(player.UndoDepth == probeDepth, "blocked side input polluted undo");
                AssertBoard(p.after);
                probeCount++;
                Enter(Phase.Decide);
                return;
            }
            Check(accepted && manager.MoveCount == cursor+1, "legal alternative or normal fall was rejected/miscounted");
            stepFrame = Time.frameCount;
            Enter(Phase.WaitProbe);
        }

        private static void Send(Expected e, Phase wait)
        {
            Check(player.TryMove(Vector(e.input)), $"command {e.turn} {e.input} rejected");
            stepFrame = Time.frameCount;
            Enter(wait);
        }

        private static Vector2Int Vector(char d)
        {
            return d switch { 'U' => Vector2Int.up, 'R' => Vector2Int.right, 'D' => Vector2Int.down,
                'L' => Vector2Int.left, _ => throw new FormatException("unknown input " + d) };
        }

        private static string ParseRoute(string raw)
        {
            raw = (raw ?? "").Trim().ToUpperInvariant();
            if (raw.Length > 0 && raw.All(c => "URDL".Contains(c))) return raw;
            var result = new StringBuilder();
            foreach (string word in raw.Split(new[] { ',', ' ', '\n', '\t', '\r' }, StringSplitOptions.RemoveEmptyEntries))
            {
                result.Append(word switch { "UP" or "U" => 'U', "RIGHT" or "R" => 'R', "DOWN" or "D" => 'D',
                    "LEFT" or "L" => 'L', _ => throw new FormatException("invalid route word: " + word) });
            }
            return result.ToString();
        }

        private static string Faces()
        {
            var f = player.FaceTracker.CaptureOrientation();
            return $"{(int)f.Top}{(int)f.Bottom}{(int)f.Front}{(int)f.Back}{(int)f.Left}{(int)f.Right}";
        }

        private static void AssertExpected(int turn)
        {
            AssertBoard(expected[turn]);
            Check(player.LastMoveDirection == (turn==0 ? Vector2Int.zero : Vector(expected[turn].input)),
                $"turn {turn}: incorrect last arrival direction");
        }

        private static void AssertBoard(Expected e, int expectedMoves = -1)
        {
            int turn = expectedMoves < 0 ? e.turn : expectedMoves;
            if (!manager.IsLevelComplete) AssertUnfinishedSave();
            Check(manager.MoveCount == turn, $"turn {turn}: runtime counted {manager.MoveCount} moves");
            Check((int)manager.CompletedObjectives == e.completed, $"turn {turn}: objective mask {(int)manager.CompletedObjectives}, expected {e.completed}");
            // The logical faces and the visual transform must agree in world space,
            // including after a Turntable's yaw and on a rewind. Local normals in
            // CubeFace enum order: White, Blue, Red, Yellow, Green, Purple.
            var locals = new[] { Vector3.down, Vector3.up, Vector3.left, Vector3.right, Vector3.forward, Vector3.back };
            var world = new[] { Vector3.up, Vector3.down, Vector3.forward, Vector3.back, Vector3.left, Vector3.right };
            Check(e.faces.Length == 6, "invalid oracle pose");
            for (int i=0; i<6; i++)
            {
                int faceIndex = e.faces[i]-'0';
                Check(faceIndex >= 0 && faceIndex < 6 &&
                    Vector3.Dot(player.transform.rotation * locals[faceIndex], world[i]) > 0.999f,
                    $"turn {turn}: visual cube disagrees with expected physical face {i}");
            }
            Check(Faces() == e.faces, $"turn {turn}: faces {Faces()} expected {e.faces}");
            var xy = new Vector2Int(e.x,e.z);
            Check(player.CurrentTile != null && player.CurrentTile.GridPosition == xy, $"turn {turn}: expected standing tile {xy}, got {player.CurrentTile?.GridPosition}");
            Vector3 p = player.transform.position;
            Check(Mathf.Abs(p.x-e.x*data.TileSize)<0.01f && Mathf.Abs(p.z-e.z*data.TileSize)<0.01f &&
                Mathf.Abs(p.y-(player.CurrentTile.HeightLevel*data.TileSize+0.5f))<0.015f,
                $"turn {turn}: physical position {p} disagrees with {xy} height {player.CurrentTile.HeightLevel}");
            string actual = DynamicStamp();
            Check(actual == e.dynamic, $"turn {turn}: dynamic cells '{actual}' expected '{e.dynamic}' (asset order)");
        }

        private static string DynamicStamp()
        {
            var value = new StringBuilder();
            for (int i=0; i<tiles.Length; i++)
            {
                // Include each door and bridge separately, even if they share an ID.
                switch (tiles[i])
                {
                    case ButtonTile t: value.Append(t.HasActivated ? '1' : '0'); break;
                    case DoorTile t: value.Append(t.IsOpen ? '1' : '0'); break;
                    case ToggleBridgeTile t: value.Append(t.IsActive ? '1' : '0'); break;
                    case PressurePlateTile t: value.Append(t.HasBeenUsed ? '1' : '0'); break;
                    case OneTimeTile t: value.Append((t.HasBeenSteppedOn ? 1:0) | (t.IsBroken ? 2:0)); break;
                    case BreakableTile t: value.Append(!t.ProvidesFloor ? (t.RemainingAbsentTurns == 1 ? 'x' : '!') : t.IsCracked ? 'a' : '0'); break;
                }
            }
            return value.Length == 0 ? "-" : value.ToString();
        }

        private static void VerifyProgressAndContinue()
        {
            Check((manager.CompletedObjectives & data.RequiredObjectives) == data.RequiredObjectives, "incomplete objective mask");
            Check(ProgressManager.IsCompleted(level) && ProgressManager.GetStars(level) == 3, "certified route did not save S");
            Check(ProgressManager.GetBestMoves(level) == data.ParMoves, "stored best moves differ");
            int next = Math.Min(level+1, CampaignRules.LevelCount);
            Check(ProgressManager.LastPlayedLevel == next && ProgressManager.UnlockedLevel == next, "progress advanced incorrectly");
            var result = Object.FindAnyObjectByType<CampaignResultView>();
            Check(result != null && result.isActiveAndEnabled, "result scorecard not visible");
            var grade = result.GetComponentsInChildren<TMP_Text>().SingleOrDefault(t => t.name == "Grade");
            Check(grade != null && grade.text == "S", "scorecard does not display S");
            Check(!player.CanUndo && !player.CanReceiveInput && !player.TryMove(Vector2Int.up) && !player.UndoLastMove(),
                "player could mutate the completed stage");
            CheckCanonicalPersonalAndCopies();
            levelsPassed++;
            Debug.Log($"[CampaignQA] PASS {SceneName()}: {cursor} moves; mask {(int)manager.CompletedObjectives}, S saved; cumulative {undos} undo(s), {falls} fall recovery checks");
            if (level==1 && personalPass==PersonalPass.Optimal)
            {
                personalPass=PersonalPass.NeedSlower;
                Check(ClickButton("Retry",true),"S scorecard Retry missing"); PrepareStage(); return;
            }
            AdvanceFromActualScorecard();
        }

        private static void AdvanceFromActualScorecard()
        {
            if (level == CampaignRules.LevelCount)
            {
                arrivalFrame = Time.frameCount;
                Check(ClickButton("Continue", true), "final results Continue button missing or disabled");
                Enter(Phase.FinalMenu);
            }
            else if (level == last) Finish(true, "requested range completed");
            else
            {
                Check(ClickButton("Continue", true), "result Continue button missing or disabled");
                level++;
                PrepareStage();
            }
        }

        private static Dictionary<string, List<Expected>> ReadOracle(string path)
        {
            var table = new Dictionary<string, List<Expected>>();
            using var r = new StreamReader(path);
            string header = r.ReadLine();
            Check(header == "level\tturn\tinput\tx\tz\tfaces_TBFBkLR\tcompleted\tdynamic", "incorrect oracle header");
            string line;
            while ((line = r.ReadLine()) != null)
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                var c = line.Split('\t');
                Check(c.Length==8, "bad oracle row: " + line);
                if (!table.TryGetValue(c[0], out var list)) table.Add(c[0], list = new List<Expected>());
                int turn = int.Parse(c[1], CultureInfo.InvariantCulture);
                Check(turn == list.Count && c[2].Length==1 && (turn==0 ? c[2]=="-" : "URDL".Contains(c[2])),
                    "bad input/turn order in " + line);
                list.Add(new Expected { turn=turn, input=c[2][0], x=int.Parse(c[3],CultureInfo.InvariantCulture),
                    z=int.Parse(c[4],CultureInfo.InvariantCulture), faces=c[5], completed=int.Parse(c[6],CultureInfo.InvariantCulture), dynamic=c[7] });
            }
            return table;
        }

        private static Dictionary<string, Dictionary<int, List<Probe>>> ReadProbes(string path)
        {
            var table = new Dictionary<string, Dictionary<int, List<Probe>>>();
            using var r = new StreamReader(path);
            Check(r.ReadLine()=="level\tanchor\tinput\taction\tcase\tx\tz\tfaces_TBFBkLR\tcompleted\tdynamic",
                "incorrect alternative-input header");
            string line;
            while ((line=r.ReadLine())!=null)
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                var c=line.Split('\t');
                Check(c.Length==10 && c[2].Length==1 && "URDL".Contains(c[2]), "bad alternative-input row: " + line);
                int anchor = int.Parse(c[1], CultureInfo.InvariantCulture);
                Check(c[3]=="BLOCK" || c[3]=="MOVE" || c[3]=="RECOVER", "unknown alternative action");
                if (!table.TryGetValue(c[0], out var stage)) table.Add(c[0],stage=new Dictionary<int,List<Probe>>());
                if (!stage.TryGetValue(anchor, out var list)) stage.Add(anchor,list=new List<Probe>());
                var after = new Expected { turn = anchor+(c[3]=="MOVE" ? 1:0), input=c[2][0],
                    x=int.Parse(c[5],CultureInfo.InvariantCulture),z=int.Parse(c[6],CultureInfo.InvariantCulture),
                    faces=c[7], completed=int.Parse(c[8],CultureInfo.InvariantCulture),dynamic=c[9] };
                list.Add(new Probe { input=c[2][0], action=c[3], label=c[4], after=after });
            }
            return table;
        }

        private static void Check(bool ok, string msg)
        {
            if (!ok) throw new InvalidOperationException(msg);
        }

        private static void Finish(bool ok, string reason)
        {
            reporting = true;
            if(ok)
            {
                string coverage=PersonalCoverageError();
                if(coverage!=null){ok=false;reason=coverage;}
            }
            SessionState.SetBool(Key+"run", false);
            string result = $"[CampaignQA] {(ok ? "PASS" : "FAIL")} level {level:00} turn {cursor}, phase {phase}. " +
                            $"{levelsPassed} stage(s), {probeCount} alternative input(s), {undos} undo(s) incl {rotorUndos} turntable landings, {falls} starting fall recoveries; {trapStages} trap restarts; {exhaustedRuns} bounded-history stress. Case={diagnosticCase ?? "-"}: {reason}";
            result+=$" Certified personal routes: {personalStages} stages, {personalMoves} recorded inputs and {personalRolls} physical cells.";
            if (ok) Debug.Log(result); else Debug.LogError(result);
            // Batch editor runs in an isolated checkout and always use transient save storage.
            // Explicit exit status is necessary for CI; no interactive UI or Editor pause.
            EditorApplication.Exit(ok ? 0 : 1);
        }
    }
}

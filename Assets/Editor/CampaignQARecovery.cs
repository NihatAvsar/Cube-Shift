using System;
using System.Collections.Generic;
using System.Linq;
using CubeShift.Core;
using CubeShift.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace CubeShift.EditorTools
{
    // The source graphs prove each losing branch has no forward-only winning
    // continuation. Here we prove the actual player is still able to leave it.
    public static partial class CampaignQAReplay
    {
        private static Dictionary<string,List<Expected>> trapPaths;
        private static readonly HashSet<string> testedTrapStages = new();
        private static List<Expected> trap, overrunPath;
        private static int trapCursor, trapStages, exhaustedRuns, capacity, bufferIndex, bufferUndo;
        private static Snapshot trapBoundary, trapState;
        private static SaveRecord saveAtTrap;
        private static bool checkedInterruptedUndo;

        private sealed class SaveRecord
        {
            private readonly int[] stars = new int[CampaignRules.LevelCount], moves = new int[CampaignRules.LevelCount];
            private readonly float[] times = new float[CampaignRules.LevelCount];
            private readonly bool[] completed = new bool[CampaignRules.LevelCount];
            private readonly int unlocked = ProgressManager.UnlockedLevel, lastPlayed = ProgressManager.LastPlayedLevel;
            internal SaveRecord()
            {
                for (int i=0; i<stars.Length; i++)
                {
                    stars[i]=ProgressManager.GetStars(i+1); moves[i]=ProgressManager.GetBestMoves(i+1);
                    times[i]=ProgressManager.GetBestTime(i+1); completed[i]=ProgressManager.IsCompleted(i+1);
                }
            }
            internal void AssertUnchanged()
            {
                Check(ProgressManager.UnlockedLevel==unlocked && ProgressManager.LastPlayedLevel==lastPlayed,
                    "restore/restart advanced the campaign");
                for (int i=0;i<stars.Length;i++)
                    Check(stars[i]==ProgressManager.GetStars(i+1) && moves[i]==ProgressManager.GetBestMoves(i+1) &&
                          times[i]==ProgressManager.GetBestTime(i+1) && completed[i]==ProgressManager.IsCompleted(i+1),
                        $"restore/restart corrupted saved stage {i+1}");
            }
        }

        private static void AssertUnfinishedSave()
        {
            // Fresh private test campaign: old or incomplete input cannot grant
            // a current-layout mark, promote the next stage or consume best time.
            CheckPendingPersonal();
            if (level==1 && (personalPass==PersonalPass.NeedOptimal||personalPass==PersonalPass.Optimal ||
                personalPass==PersonalPass.NeedSlower||personalPass==PersonalPass.Slower))
            {
                // These are actual scorecard retries, not first visits. The previous
                // earned record must remain intact until another genuine win is settled.
                bool hasS=personalPass==PersonalPass.NeedSlower||personalPass==PersonalPass.Slower;
                int best=hasS?data.ParMoves:extraPath.Count-1;
                Check(ProgressManager.IsCompleted(1) && ProgressManager.GetStars(1)==CampaignRules.Grade(best,data.ParMoves) &&
                    ProgressManager.GetBestMoves(1)==best && ProgressManager.GetBestTime(1)>0 &&
                    ProgressManager.UnlockedLevel==2 && ProgressManager.LastPlayedLevel==1,
                    "unfinished replay corrupted a genuinely earned prior record");
                return;
            }
            Check(!ProgressManager.IsCompleted(level) && ProgressManager.GetStars(level)==0 &&
                ProgressManager.GetBestMoves(level)==0 && ProgressManager.GetBestTime(level)==0 &&
                ProgressManager.UnlockedLevel==level && ProgressManager.LastPlayedLevel==level,
                "an incomplete run mutated campaign progression");
        }

        private static bool BeginRecoveryIfNeeded()
        {
            if (saveAtTrap!=null)  // first stable frames of the real restarted scene
            {
                saveAtTrap.AssertUnchanged();
                Check(player.UndoDepth==0 && manager.MoveCount==0 && (int)manager.CompletedObjectives==0,
                    "restart did not reset the attempt/undo state");
                saveAtTrap=null;
                trapStages++;
            }
            if (!trapPaths.TryGetValue(SceneName(),out trap) || !testedTrapStages.Add(SceneName())) return false;
            Check(trap.Count>=2,"losing witness requires an accepted input");
            Check(!manager.IsLevelComplete, "stage started completed");
            saveAtTrap=new SaveRecord();
            trapCursor=0;
            AssertBoard(trap[0]);
            diagnosticCase="first losing branch";
            Enter(Phase.TrapSend);
            return true;
        }

        // Gameplay HUD and pause canvas are persistent across loaded scenes;
        // scoping to their actual manager/root avoids an identically named
        // hidden prefab or a previous disabled UI. Visible labels may localize.
        private static bool ClickLive<T>(string name, System.Action beforeClick = null) where T:Component
        {
            var root=Object.FindAnyObjectByType<T>();
            if (root==null) return false;
            var buttons=root.GetComponentsInChildren<Button>(false)
                .Where(b=>b.gameObject.activeInHierarchy && b.name==name && b.IsInteractable()).ToArray();
            if (buttons.Length==0) return false;
            Check(buttons.Length==1, "ambiguous live HUD control "+name);
            beforeClick?.Invoke();
            buttons[0].onClick.Invoke();
            return true;
        }

        private static bool Settled() => Time.frameCount>stepFrame && !player.IsResolvingTurn && !player.IsMoving && !player.IsFalling;

        private static bool RunRecoveryTick()
        {
            switch(phase)
            {
                case Phase.TrapSend:
                    if (!player.CanReceiveInput) return false;
                    if (trapCursor==trap.Count-2) trapBoundary=new Snapshot();
                    Send(trap[trapCursor+1],Phase.TrapSettled);
                    return true;
                case Phase.TrapSettled:
                    if (!Settled()) return false;
                    trapCursor++;
                    Check(!manager.IsLevelComplete,"a proven forward-losing witness unexpectedly won");
                    AssertBoard(trap[trapCursor]);
                    Check(player.LastMoveDirection==Vector(trap[trapCursor].input),"losing witness arrived from wrong side");
                    if (trapCursor==trap.Count-1) { trapState=new Snapshot(); Enter(Phase.TrapUndo); }
                    else Enter(Phase.TrapSend);
                    return true;
                case Phase.TrapUndo:
                    Check(player.CanUndo, "Undo locked at a losing boundary");
                    if (!ClickLive<MobileGameplayControls>("Undo", () =>
                    {
                        if (checkedInterruptedUndo) return;
                        var before = new Snapshot();
                        CampaignMenuQA.VerifyInterruptedUndo();
                        before.AssertRestored("focus-interrupted/stale Undo pointer");
                        saveAtTrap.AssertUnchanged();
                        checkedInterruptedUndo=true;
                    })) return false;
                    trapBoundary.AssertRestored("real HUD Undo from losing branch");
                    AssertBoard(trap[trapCursor-1]);
                    saveAtTrap.AssertUnchanged();
                    Send(trap[trapCursor],Phase.TrapAgain);
                    return true;
                case Phase.TrapAgain:
                    if (!Settled()) return false;
                    trapState.AssertRestored("re-enter losing branch");
                    AssertBoard(trap[trapCursor]);
                    if (trapPaths.TryGetValue(SceneName()+"/loop",out var loop))
                    {
                        // A verified stable two-way loop from this losing region.
                        // All movement is ordinary TryMove; no special state is set.
                        var approach=trapPaths[SceneName()+"/approach"];
                        AssertBoard(approach[0],trapCursor);
                        var field=new SerializedObject(player).FindProperty("undoLimit");
                        Check(field!=null,"could not determine actual configured undo capacity");
                        capacity=Mathf.Clamp(field.intValue,1,256);
                        Check(loop.Count>=2,"buffer witness does not contain a loop");
                        overrunPath=new List<Expected>(approach);
                        while (overrunPath.Count-1<=capacity)
                            for(int i=1;i<loop.Count;i++) overrunPath.Add(loop[i]);
                        bufferIndex=0;
                        Enter(Phase.BufferSend);
                    }
                    else Enter(Phase.OpenRecoveryPause);
                    return true;
                case Phase.BufferSend:
                    if (!player.CanReceiveInput) return false;
                    Send(overrunPath[bufferIndex+1],Phase.BufferSettle);
                    return true;
                case Phase.BufferSettle:
                    if (!Settled()) return false;
                    bufferIndex++;
                    Check(!manager.IsLevelComplete,"dead-region loop escaped or completed unexpectedly");
                    AssertBoard(overrunPath[bufferIndex],trapCursor+bufferIndex);
                    Check(player.LastMoveDirection==Vector(overrunPath[bufferIndex].input),"bounded-history arrival direction mismatch");
                    if (bufferIndex==overrunPath.Count-1)
                    {
                        Check(player.UndoDepth==capacity,"history capacity mismatch after accepted dead-region loop");
                        bufferUndo=0; stepFrame=Time.frameCount; Enter(Phase.BufferUndo);
                    }
                    else Enter(Phase.BufferSend);
                    return true;
                case Phase.BufferUndo:
                    if (Time.frameCount<=stepFrame) return false;
                    stepFrame=Time.frameCount;
                    Check(player.UndoLastMove(),"real undo exhausted before its configured capacity");
                    bufferUndo++;bufferIndex--;
                    AssertBoard(overrunPath[bufferIndex],trapCursor+bufferIndex);
                    Check(player.LastMoveDirection==Vector(overrunPath[bufferIndex].input),"bounded-history arrival direction mismatch");
                    if (bufferUndo==capacity)
                    {
                        Check(bufferIndex>0 && player.UndoDepth==0 && !player.CanUndo && !player.UndoLastMove(),
                            "phantom undo or incorrectly retained start after exhausting the ring");
                        trapState=new Snapshot();
                        exhaustedRuns++;
                        diagnosticCase="restart from exhausted undo in a losing region";
                        Enter(Phase.OpenRecoveryPause);
                    }
                    else Enter(Phase.BufferUndo);  // refresh the watchdog after a confirmed rewind
                    return true;
                case Phase.OpenRecoveryPause:
                    if (!ClickLive<GameplayPauseMenu>("Pause")) return false;
                    Enter(Phase.RecoveryPause);
                    return true;
                case Phase.RecoveryPause:
                    Check(GameplayPauseMenu.IsPaused && !player.CanReceiveInput && !player.TryMove(Vector2Int.right) &&
                        !player.UndoLastMove(), "paused modal allowed movement/undo");
                    if (!ClickLive<GameplayPauseMenu>("Restart")) return false;
                    Enter(Phase.RecoveryConfirm);
                    return true;
                case Phase.RecoveryConfirm:
                    if (!ClickLive<GameplayPauseMenu>("Keep playing")) return false;
                    Enter(Phase.RecoveryCancel);
                    return true;
                case Phase.RecoveryCancel:
                    Check(!GameplayPauseMenu.IsPaused,"cancelled restart left the game paused");
                    trapState.AssertRestored("cancelled restart");
                    saveAtTrap.AssertUnchanged();
                    if (!ClickLive<GameplayPauseMenu>("Pause")) return false;
                    Enter(Phase.RecoverySecondPause);
                    return true;
                case Phase.RecoverySecondPause:
                    if (!ClickLive<GameplayPauseMenu>("Restart")) return false;
                    Enter(Phase.RecoverySecondConfirm);
                    return true;
                case Phase.RecoverySecondConfirm:
                    if (!ClickLive<GameplayPauseMenu>("Confirm restart")) return false;
                    PrepareStage(); // same scene name, but must physically reset before next golden attempt
                    return true;
                default: throw new InvalidOperationException("unhandled recovery phase "+phase);
            }
        }
    }
}

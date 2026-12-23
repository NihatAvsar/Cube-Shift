// Real manager, actor, goal, active clock, authored board, progress and personal route.
// Only the Unity PlayerPrefs platform, result port and scene-load boundary are substituted.
using System;
using System.IO;
using System.Linq;
using CubeShift.Core;
using CubeShift.LevelDesign;
using CubeShift.Tiles;
using UnityEngine;
using UnityEngine.SceneManagement;

internal static partial class Program
{
    private static void SceneStorageRecovery(string[] args)
    {
        string root=FindRoot(args);var source=new BuilderAssets(root);
        var stage1=ReadAsset(Path.Combine(root,"Assets/Levels/Level_01.asset"));
        var stage2=ReadAsset(Path.Combine(root,"Assets/Levels/Level_02.asset"));
        var route=stage1.Solution.Split(',',StringSplitOptions.RemoveEmptyEntries)
            .Select(s=>s.Trim()).Where(s=>s.Length>0).Select(s=>char.ToUpperInvariant(s[0])).ToArray();
        string routeKey=PersonalRouteTape.Prefix+1;
        const string unrelated="Native.OtherComponent.DontTouch",completed="CubeShift.Progress.Completed.1";
        Board Enter(Assets level)
        {
            var b=new Board((LevelObjective)level.Required,frame:.025f,preserveSave:true);
            TestHost.SceneName=level.Name;BindAuthoredData(b.Data,level);
            var builder=RigBuilder(b,source);
            builder.BindCampaignLevel(b.Data);TestHost.Lifecycle(builder,"Start");Collect(b,builder);
            TestHost.Lifecycle(b.Manager,"Start");
            Check(b.Player.CanReceiveInput&&b.Player.CurrentTile!=null&&!b.Manager.HasStartedTimer&&b.Manager.MoveCount==0,
                "fresh scene did not bind/run ordinarily");
            return b;
        }
        void ExactRecord(Board scene,float beaten,string why)
        {
            Check(ProgressManager.IsCompleted(1)&&ProgressManager.IsUnlocked(2)&&ProgressManager.GetStars(1)==3,
                why+" completion, unlock or S disappeared");
            Eq(ProgressManager.GetBestMoves(1),route.Length,why+" best moves");
            Check(Math.Abs(ProgressManager.GetBestTime(1)-beaten)<.0001f,why+" best time");
            Check(PersonalRouteNotebook.TryRead(scene.Data,out var earned)&&earned.Count==route.Length,why+" missing earned route");
            Eq(new string(Enumerable.Range(1,earned.Count).Select(i=>earned.GetDirection(i)).ToArray()),new string(route),why+" direction tape");
            Eq(earned.GetX(earned.Count),2,why+" final tape x");Eq(earned.GetZ(earned.Count),2,why+" final tape z");
            Eq(earned.GetBottom(earned.Count),0,why+" final tape bottom");Eq(earned.GetDistance(earned.Count),1,why+" last actual roll span");
        }
        var faults=new[]{(Name:"first integer write",Operation:"SetInt",After:0,Next:true,ResultAlreadyDurable:false),
            (Name:"best-time write after partial commit",Operation:"SetFloat",After:0,Next:false,ResultAlreadyDurable:false),
            (Name:"first result flush",Operation:"Save",After:0,Next:true,ResultAlreadyDurable:false),
            (Name:"personal route write",Operation:"SetString",After:0,Next:false,ResultAlreadyDurable:true),
            (Name:"second flush for personal route",Operation:"Save",After:1,Next:true,ResultAlreadyDurable:true)};
        foreach(var fault in faults)
        {
            PlayerPrefs.TestClear();
            try
            {
                PlayerPrefs.SetString(unrelated,"existing value");PlayerPrefs.Save();
                var first=Enter(stage1);
                Check(!ProgressManager.IsSessionOnly&&!ProgressManager.IsCompleted(1)&&ProgressManager.LastPlayedLevel==1,
                    "fixture did not start in a healthy fresh session");
                foreach(char c in route.SkipLast(1))first.Move(Decode(c));
                Check(!ProgressManager.IsCompleted(1)&&!PlayerPrefs.TestIsDurable(completed),"result existed before landing");
                PlayerPrefs.TestFailOn=fault.Operation;PlayerPrefs.TestFaultAfter=fault.After;
                first.Move(Decode(route[^1]));
                Check(first.Player.CurrentTile is GoalTile&&first.Manager.IsLevelComplete&&!first.Player.IsResolvingTurn&&
                    first.Player.UndoDepth==route.Length&&!first.Player.CanUndo,
                    fault.Name+": storage failure stranded the winning transaction");
                float won=first.Manager.ElapsedSeconds;
                Check(won>0f&&ProgressManager.IsSessionOnly&&PlayerPrefs.TestFailures==1,
                    fault.Name+": native exception was lost or implicitly retried");
                Eq(TestHost.ResultCount,1,fault.Name+" expected one result presentation");
                Eq(TestHost.ResultStage,1,"result stage");Eq(TestHost.ResultMoves,route.Length,"result move count");
                Eq(TestHost.ResultRank,3,"result stars");Check(TestHost.ResultIsBest&&TestHost.ResultSeconds==won,"result time/best flag changed");
                Eq(PlayerPrefs.TestIsDurable(completed),fault.ResultAlreadyDurable,"committed result before exact fault");
                Check(!PlayerPrefs.TestIsDurable(routeKey),"route was made durable despite its failed write/flush");
                ExactRecord(first,won,fault.Name);

                var calls=(PlayerPrefs.TestMutationCalls,PlayerPrefs.TestSaveCalls,PlayerPrefs.TestFailures);
                first.Manager.CompleteLevel();Check(!first.Player.TryMove(L)&&!first.Player.UndoLastMove(),"failed disk write reopened goal");
                for(int t=0;t<70;t++)TestHost.Tick();
                Eq(first.Manager.ElapsedSeconds,won,"failed storage restarted the game clock");
                Eq((PlayerPrefs.TestMutationCalls,PlayerPrefs.TestSaveCalls,PlayerPrefs.TestFailures),calls,"completed UI retried persistence");

                if(fault.Next)first.Manager.LoadNextLevel();else first.Manager.RestartLevel();
                Eq(SceneManager.Loads,1,"result navigation blocked by storage warning");
                Eq(SceneManager.LastLoaded,fault.Next?"Level_02":"Level_01","wrong result navigation target");
                Check(Time.timeScale==1f,"storage warning left the next scene paused");
                var next=Enter(fault.Next?stage2:stage1); // actual new manager and generated board
                Check(next.Manager.LevelNumber==(fault.Next?2:1)&&ProgressManager.IsUnlocked(2),"earned navigation lost in RAM");
                next.Move(R);next.Undo();
                Check(ProgressManager.IsCompleted(1)&&ProgressManager.GetBestMoves(1)==4&&ProgressManager.IsSessionOnly,
                    "ordinary play after the fault lost earlier earned progress");
                GridSwipeMapping.FollowGrid=true; // another ordinary preference save request
                Check(GridSwipeMapping.FollowGrid,"preferences stopped working in session");
                next.Manager.RestartLevel();Eq(SceneManager.Loads,1,"restart unavailable in fallback mode");
                var returnToFirst=Enter(stage1);
                ExactRecord(returnToFirst,won,"after navigation and restart");
                Eq((PlayerPrefs.TestMutationCalls,PlayerPrefs.TestSaveCalls,PlayerPrefs.TestFailures),calls,
                    "ordinary scene starts, movement, Undo, settings or restart triggered an implicit retry");

                int previousFailures=PlayerPrefs.TestFailures;
                Check(!ProgressManager.TrySaveSession()&&ProgressManager.IsSessionOnly,
                    "explicit retry claimed success while the fault remained");
                Eq(PlayerPrefs.TestFailures,previousFailures+1,"one user-triggered retry must be one attempt");
                ExactRecord(returnToFirst,won,"after unsuccessful explicit retry");
                PlayerPrefs.TestFailOn=null;
                var recoveredCalls=(PlayerPrefs.TestMutationCalls,PlayerPrefs.TestSaveCalls,PlayerPrefs.TestFailures);
                next=Enter(stage1); // recovered backend alone must not trigger another write
                Eq((PlayerPrefs.TestMutationCalls,PlayerPrefs.TestSaveCalls,PlayerPrefs.TestFailures),recoveredCalls,
                    "recovered backend was retried without explicit permission");
                Check(ProgressManager.TrySaveSession()&&!ProgressManager.IsSessionOnly&&!ProgressManager.PreservedOlderSave,
                    "explicit retry did not flush the recovered platform store");
                Eq(PlayerPrefs.TestSaveCalls,recoveredCalls.Item2+1,"recovery did not run exactly one physical Save");
                Check(PlayerPrefs.TestIsDurable(completed)&&PlayerPrefs.TestIsDurable(routeKey),"healthy retry omitted pending campaign keys");
                calls=(PlayerPrefs.TestMutationCalls,PlayerPrefs.TestSaveCalls,PlayerPrefs.TestFailures);
                Check(ProgressManager.TrySaveSession(),"healthy explicit retry unexpectedly failed");
                Eq((PlayerPrefs.TestMutationCalls,PlayerPrefs.TestSaveCalls,PlayerPrefs.TestFailures),calls,"healthy retry did unnecessary disk work");

                // Simulated process death discards platform volatile values and managed
                // fallback state. Only the explicitly acknowledged snapshot survives it.
                PlayerPrefs.TestPowerCycle();
                var cold=Enter(stage1);
                Check(!ProgressManager.IsSessionOnly&&GridSwipeMapping.FollowGrid,"explicitly recovered setting was not durable");
                ExactRecord(cold,won,"cold process after explicit retry");Eq(PlayerPrefs.GetString(unrelated,""),"existing value","unrelated preference overwritten");
                // Desktop target has no native ad adapter; source-linked policy proves
                // neither actual stage is an ad boundary.
                Check(!ChapterBreakAdPolicy.Eligible(1,false)&&!ChapterBreakAdPolicy.Eligible(2,false),
                    "first two stages became optional advert opportunities");
            }
            finally{PlayerPrefs.TestClear();}
        }
    }
}

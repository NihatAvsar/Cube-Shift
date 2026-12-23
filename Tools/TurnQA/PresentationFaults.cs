// Fault injection at optional presentation ports, never at puzzle rules, history, score,
// timing or board state. Healthy and faulted complete command sequences use the same
// actual controller and tile behaviours. Unity native rendering/audio are not executed.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CubeShift.Core;
using CubeShift.LevelDesign;
using CubeShift.Player;
using CubeShift.Tiles;
using UnityEngine;

internal static class PresentationFaultPort
{
    internal static readonly Dictionary<string,int> Visits=new();
    internal static readonly List<string> Warnings=new();
    internal enum Kind {MissingReference,MissingComponent,UnityUnavailable,DestroyedNull,DestroyedChildNull,HealthyNull,Unexpected}
    internal static bool Tracking;internal static string Armed;internal static Kind Mode;internal static bool Persistent;
    internal static int Faults;
    internal static void Start()
    {
        Tracking=true;Armed=null;Persistent=false;Faults=0;Visits.Clear();Warnings.Clear();
        CubeShift.Audio.CubeShiftAudio.Instance.destroyed=false;CubeShift.Audio.CubeShiftAudio.Instance.GameplayCueReady=true;
        JuiceEffectsManager.Instance.destroyed=false;JuiceEffectsManager.Instance.GameplayHasDestroyedEmitter=false;
    }
    internal static void Stop()
    {
        Tracking=false;Armed=null;Persistent=false;Visits.Clear();Warnings.Clear();
        CubeShift.Audio.CubeShiftAudio.Instance.destroyed=false;CubeShift.Audio.CubeShiftAudio.Instance.GameplayCueReady=true;
        JuiceEffectsManager.Instance.destroyed=false;JuiceEffectsManager.Instance.GameplayHasDestroyedEmitter=false;
    }
    internal static void Arm(string cue,Kind kind=Kind.MissingReference,bool persistent=false)
    {Armed=cue;Mode=kind;Persistent=persistent;}
    internal static int Count(string cue)=>Visits.TryGetValue(cue,out int n)?n:0;
    internal static void Cue(string cue,UnityEngine.Object sender)
    {
        if(!Tracking)return;
        Visits[cue]=Count(cue)+1;
        if(Armed!=cue)return;
        Faults++;if(!Persistent)Armed=null;
        const string message="controlled optional presentation exception";
        switch(Mode)
        {
            case Kind.MissingReference:throw new MissingReferenceException(message);
            case Kind.MissingComponent:throw new MissingComponentException(message);
            case Kind.UnityUnavailable:throw new UnityException(message);
            case Kind.DestroyedNull:sender.destroyed=true;throw new NullReferenceException(message);
            case Kind.DestroyedChildNull:
                if(sender is CubeShift.Audio.CubeShiftAudio hub)hub.GameplayCueReady=false;
                else if(sender is JuiceEffectsManager particles)particles.GameplayHasDestroyedEmitter=true;
                else if(sender is CircuitFeedbackView presenter)presenter.GameplayNativeObjectLost=true;
                throw new NullReferenceException(message);
            case Kind.HealthyNull:throw new NullReferenceException(message);
            default:throw new InvalidOperationException(message);
        }
    }
    internal static void Warning(object message){if(Tracking)Warnings.Add(message?.ToString()??"");}
}

internal static partial class Program
{
    private static void PresentationIsolation(string[] args)
    {
        string root=FindRoot(args);var data=ReadAsset(Path.Combine(root,"Assets/Levels/Level_01.asset"));var prefabs=Prefabs(root);
        string State(Board b)
        {
            string route="";
            if(PersonalRouteNotebook.TryRead(b.Data,out var earned))
                route=new string(Enumerable.Range(1,earned.Count).Select(n=>earned.GetDirection(n)).ToArray())+
                    ":"+string.Join(",",Enumerable.Range(1,earned.Count).Select(n=>earned.GetBottom(n)));
            return b.Snapshot()+"|"+b.Player.CanReceiveInput+"|"+b.Player.IsResolvingTurn+"|"+b.Player.IsFalling+
                "|"+b.Player.UndoDepth+"|"+b.Player.RewindSerial+"|"+b.Manager.IsLevelComplete+"|"+b.Manager.HasStartedTimer+
                "|"+b.Manager.ElapsedSeconds+"|"+TestHost.ResultCount+"|"+TestHost.ResultStage+"|"+TestHost.ResultMoves+
                "|"+TestHost.ResultRank+"|"+TestHost.ResultIsBest+"|"+TestHost.ResultSeconds+"|"+ProgressManager.IsCompleted(1)+
                "|"+ProgressManager.GetBestMoves(1)+"|"+ProgressManager.GetBestTime(1)+"|"+ProgressManager.GetStars(1)+
                "|"+ProgressManager.UnlockedLevel+"|"+ProgressManager.IsSessionOnly+"|"+route;
        }
        void Move(Board b,Vector2Int dir)
        {
            Check(b.Player.TryMove(dir),"ordinary presentation-fault command rejected");b.Drain();
            Check(!b.Player.IsResolvingTurn&&!b.Player.IsFalling,"presentation exception stranded an accepted transaction");
        }
        (Board Board,Vector2Int Direction) Prepare(string scenario)
        {
            if(scenario is "roll" or "dust" or "win" or "confetti" or "fall" or "undo")
            {
                var board=Build(data,prefabs,false);
                if(scenario is "win" or "confetti")foreach(char d in "RRU")Move(board,Decode(d));
                if(scenario=="undo")Move(board,R);
                return (board,scenario is "win" or "confetti"?U:scenario=="fall"?L:R);
            }
            var b=new Board(frame:.02f);b.Add<NormalTile>(0,0);b.Add<NormalTile>(3,0);
            switch(scenario)
            {
                case "button-visual":case "button-sound":case "circuit-yes":case "circuit-no":case "reject":
                {
                    var button=b.Add<ButtonTile>(1,0);var door=b.Add<DoorTile>(2,0);button.SetControlledDoors(new[]{door});
                    if(scenario is "circuit-no" or "reject")button.ConfigureRequiredFace(RequiredCubeFace.White);
                    button.SetCircuitFeedback(new GameObject("presenter").AddComponent<CircuitFeedbackView>());break;
                }
                case "plate":
                {
                    var plate=b.Add<PressurePlateTile>(1,0);var bridge=b.Add<ToggleBridgeTile>(2,0);
                    bridge.Configure("A",false);plate.SetControlledBridges(new[]{bridge});break;
                }
                case "turntable":b.Add<TurntableTile>(1,0);break;
                case "jump":b.Add<JumpTile>(1,0);break;
                case "ice":b.Add<IceTile>(1,0);b.Add<NormalTile>(2,0);break;
                case "one-time":b.Add<OneTimeTile>(1,0);b.Add<NormalTile>(2,0);break;
                case "blocked":b.Add<DoorTile>(1,0);break;
                default:b.Add<BreakableTile>(1,0);break;
            }
            b.Ready();if(scenario=="one-time")Move(b,R);return (b,R);
        }
        string Exercise(string scenario,string cue,bool inject,PresentationFaultPort.Kind kind)
        {
            PresentationFaultPort.Start();
            try
            {
                var (b,dir)=Prepare(scenario);
                if(inject)PresentationFaultPort.Arm(cue,kind);
                string before=b.Snapshot();
                if(scenario=="undo")Check(b.Player.UndoLastMove(),"optional Undo cue changed its return value");
                else if(scenario=="blocked")Check(!b.Player.TryMove(dir)&&!b.Manager.HasStartedTimer,"optional rejection made a blocked move");
                else Move(b,dir);
                bool victory=scenario is "win" or "confetti";
                Check(b.Manager.IsLevelComplete==victory,"unexpected win (or lost legitimate win)");
                if(victory)
                {
                    Check(TestHost.ResultCount==1&&ProgressManager.IsCompleted(1)&&ProgressManager.GetBestMoves(1)==4&&
                        ProgressManager.GetStars(1)==3&&b.Player.UndoDepth==4&&
                        PersonalRouteNotebook.TryRead(b.Data,out var tape)&&tape.Count==4,"optional victory cue lost actual score/result/history/route");
                    Check(!b.Player.TryMove(L)&&!b.Player.UndoLastMove(),"result reopened gameplay");
                }
                else if(scenario=="fall")
                {
                    Eq(b.Snapshot(),before,"optional falling cue lost complete rollback");
                    Eq(b.Player.RewindSerial,1,"fall failed to signal recovery");
                }
                else if(scenario=="blocked")Eq(b.Snapshot(),before,"blocked cue mutated state");
                else if(scenario=="undo")Check(b.Player.CurrentCell==Vector2Int.zero&&b.Player.UndoDepth==0&&b.Manager.MoveCount==0,"Undo failed");
                string after=State(b);
                if(inject)
                {
                    Eq(PresentationFaultPort.Faults,1,scenario+" expected one injected fault at "+cue);
                    Eq(PresentationFaultPort.Warnings.Count,1,scenario+" expected one bounded warning");
                }
                if(!victory&&scenario!="fall"&&scenario!="blocked"&&scenario!="undo")
                {
                    Check(b.Player.UndoLastMove(),"optional feedback fault lost prior input history");
                    Eq(b.Snapshot(),before,"strict Undo restoration after optional fault: "+scenario);
                    Move(b,dir);after+="\n"+State(b);
                }
                if(inject)Eq(PresentationFaultPort.Warnings.Count,1,scenario+" muted lane warned again on next turn");
                return after;
            }
            finally{PresentationFaultPort.Stop();}
        }
        var samples=new (string scenario,string cue)[]{
            ("roll","Roll"),("dust","Dust"),("win","Win"),("confetti","Confetti"),("fall","Fall"),("undo","Undo"),
            ("button-visual","ButtonVisual"),("plate","Switch"),("turntable","Turntable"),("jump","Jump"),("ice","Ice"),
            ("red-break","BreakVisual"),("circuit-yes","CircuitActivated"),("circuit-no","CircuitRejected"),("reject","Reject"),
            ("red-sound","Fracture"),("button-sound","Switch"),("one-time","BreakVisual"),("blocked","Reject")};
        foreach(var sample in samples)
        {
            string baseline=Exercise(sample.scenario,sample.cue,false,PresentationFaultPort.Kind.MissingReference);
            Eq(Exercise(sample.scenario,sample.cue,true,PresentationFaultPort.Kind.MissingReference),baseline,
                "destroyed optional port changed domain sequence: "+sample.scenario);
        }
        // Validate sibling native exception types and fake-null filter on real accepted turns.
        foreach(var kind in new[]{PresentationFaultPort.Kind.MissingComponent,PresentationFaultPort.Kind.UnityUnavailable,
            PresentationFaultPort.Kind.DestroyedNull})
        {
            string baseline=Exercise("roll","Roll",false,kind);
            Eq(Exercise("roll","Roll",true,kind),baseline,"native error type "+kind);
        }
        foreach(var sample in new[]{("roll","Roll"),("dust","Dust"),("circuit-yes","CircuitActivated")})
        {
            var kind=PresentationFaultPort.Kind.DestroyedChildNull;
            Eq(Exercise(sample.Item1,sample.Item2,true,kind),Exercise(sample.Item1,sample.Item2,false,kind),
                "native child disappeared after a valid hub lookup: "+sample.Item2);
        }

        PresentationFaultPort.Start();
        try
        {
            var b=new Board(frame:.02f);b.Add<NormalTile>(0,0);b.Add<NormalTile>(1,0);
            var button=b.Add<ButtonTile>(2,0);var door=b.Add<DoorTile>(3,0);button.SetControlledDoors(new[]{door});
            var view=new GameObject("lane presenter").AddComponent<CircuitFeedbackView>();
            button.SetCircuitFeedback(view);b.Ready();
            PresentationFaultPort.Arm("Roll",persistent:true);Move(b,R);
            Eq(PresentationFaultPort.Count("Roll"),1,"first sound attempt");Eq(PresentationFaultPort.Count("Dust"),1,"sound failure muted independent particles");
            PresentationFaultPort.Arm("Dust",persistent:true);Move(b,R);
            Check(button.HasActivated&&door.IsOpen&&b.Manager.CompletedObjectives==LevelObjective.YellowButton,"muted audio/particles broke circuit");
            Eq(PresentationFaultPort.Count("Roll"),1,"failed audio lane retried during same scene");Eq(PresentationFaultPort.Count("Dust"),2,"particle lane did not get its independent attempt");
            Eq(PresentationFaultPort.Count("CircuitActivated"),1,"audio/particle errors muted independent circuit");
            b.Undo();PresentationFaultPort.Arm("CircuitActivated",persistent:true);Move(b,R);
            Eq(PresentationFaultPort.Count("CircuitActivated"),2,"circuit did not get its own initial attempt");
            Check(!view.enabled&&!view.gameObject.activeSelf&&button.gameObject.activeSelf&&door.gameObject.activeSelf,
                "circuit failure cleanup either left stale presentation active or deactivated gameplay");
            b.Undo();Move(b,R);Check(button.HasActivated&&door.IsOpen,"all three faulted lanes prevented logical replay");
            Eq(PresentationFaultPort.Count("CircuitActivated"),2,"disabled circuit lane retried this scene");
            Eq(PresentationFaultPort.Count("Dust"),2,"disabled particles retried this scene");
            Eq(PresentationFaultPort.Count("Roll"),1,"disabled audio retried this scene");
            Eq(PresentationFaultPort.Faults,3,"exactly one call per failing lane");
            Eq(PresentationFaultPort.Warnings.Count,3,"one warning per failed lane");
            Eq(PresentationFaultPort.Warnings.Distinct().Count(),3,"warnings do not identify independent lanes");
            // Load/rebind through the actual manager, not reflection into facade latches.
            b.Manager.RestartLevel();PresentationFaultPort.Armed=null;
            var next=new Board(frame:.02f);next.Add<NormalTile>(0,0);var sw=next.Add<ButtonTile>(1,0);
            sw.SetCircuitFeedback(new GameObject("new presenter").AddComponent<CircuitFeedbackView>());next.Ready();
            Move(next,R);Check(sw.HasActivated,"restarted board failed after prior optional errors");
            Eq(PresentationFaultPort.Count("Roll"),2,"new scene did not retry audio");
            Eq(PresentationFaultPort.Count("Dust"),3,"new scene did not retry particles");
            Eq(PresentationFaultPort.Count("CircuitActivated"),3,"new scene did not retry circuit");
            Eq(PresentationFaultPort.Warnings.Count,3,"healthy next scene generated old warnings");
        }
        finally{PresentationFaultPort.Stop();}

        // Errors originating in rules are not silently swallowed by a broad move catch.
        var rule=new Board();rule.Add<NormalTile>(0,0);rule.Add<BrokenRuleFixtureTile>(1,0);rule.Ready();
        Check(rule.Player.TryMove(R),"rule-failure launch");bool ruleException=false;
        try{rule.Drain();}catch(InvalidOperationException e){ruleException=e.Message=="deliberate rule error";TestHost.StopOwner(rule.Player);}
        Check(ruleException,"operation error in an actual board hook was mislabeled as optional feedback");
        foreach(var kind in new[]{PresentationFaultPort.Kind.Unexpected,PresentationFaultPort.Kind.HealthyNull})
        {
            var b=Build(data,prefabs,false);PresentationFaultPort.Start();
            try
            {
                PresentationFaultPort.Arm("Roll",kind);Check(b.Player.TryMove(R),"non-presentation failure setup");
                bool escaped=false;try{b.Drain();}catch(Exception e) when(kind==PresentationFaultPort.Kind.Unexpected?
                    e is InvalidOperationException:e is NullReferenceException){escaped=true;TestHost.StopOwner(b.Player);}
                Check(escaped,"unrelated exception in a live service was swallowed: "+kind);
            }
            finally{PresentationFaultPort.Stop();}
        }
        // Warm the real facade, with no fault recording or per-call diagnostic allocations.
        GameplayFeedback.BeginLevel();var tile=rule.Tiles[0];var presenter=new GameObject("alloc test").AddComponent<CircuitFeedbackView>();
        // Some alternate managed GC builds expose a nonfunctional counter. Calibrate
        // before treating zero as evidence; all causal fault assertions above still run.
        bool counterWorks;
        try
        {
            long initial=GC.GetAllocatedBytesForCurrentThread();var probe=new byte[4096];
            GC.KeepAlive(probe);counterWorks=GC.GetAllocatedBytesForCurrentThread()-initial>=4096;
        }
        catch(Exception e) when(e is NotSupportedException||e is NotImplementedException){counterWorks=false;}
        if(!counterWorks)
        {
            Check(Type.GetType("Mono.Runtime")!=null,"current-thread GC allocation counter could not see a real allocation");
            Console.WriteLine("INFO: optional managed-facade allocation measurement skipped; this Mono GC counter did not calibrate. All gameplay-fault checks ran.");
            return;
        }
        void Feedback()
        {
            GameplayFeedback.Roll(Vector3.zero);GameplayFeedback.PlayUndo();GameplayFeedback.PlayFall();
            GameplayFeedback.Fracture(Vector3.zero);GameplayFeedback.Switch(Vector3.zero,Color.white);
            GameplayFeedback.PlayTurntable();GameplayFeedback.CircuitActivated(presenter,tile);
        }
        // Warm delegate-free code past tiered JIT thresholds. Measure successive
        // steady windows; runtime one-time instrumentation isn't a per-contact cost.
        for(int i=0;i<20000;i++)Feedback();
        _=GC.GetAllocatedBytesForCurrentThread();
        long bytes=0;
        for(int pass=0;pass<3;pass++)
        {
            long allocated=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<10000;i++)Feedback();
            bytes+=GC.GetAllocatedBytesForCurrentThread()-allocated;
        }
        Eq(bytes,0L,"healthy optional presentation facade allocations (no native calls)");
    }

    private sealed class BrokenRuleFixtureTile : TileBase
    {
        protected override void HandlePlayerLanded(PlayerCubeController _) => throw new InvalidOperationException("deliberate rule error");
    }
}

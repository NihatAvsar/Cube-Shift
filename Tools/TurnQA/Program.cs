using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using CubeShift.Core;
using CubeShift.LevelDesign;
using CubeShift.Player;
using CubeShift.Tiles;
using UnityEngine;
using UnityEngine.SceneManagement;

internal static partial class Program
{
    private static readonly Vector2Int R=Vector2Int.right,L=Vector2Int.left,U=Vector2Int.up,D=Vector2Int.down;
    private static readonly Vector2Int[] Dirs={R,U,L,D};
    private static int cases, assertions;
    private static void Check(bool ok,string text){assertions++;if(!ok)throw new InvalidOperationException(text);}
    private static void Eq<T>(T a,T b,string label) => Check(EqualityComparer<T>.Default.Equals(a,b),$"{label}: actual={a}, expected={b}");
    private static bool Near(Vector3 a,Vector3 b)=> Vector3.Distance(a,b)<.0001f;
    private static void Set(object obj,string field,object value)
    {
        for(Type t=obj.GetType();t!=null;t=t.BaseType)
        {
            var f=t.GetField(field,BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.DeclaredOnly);
            if(f!=null){f.SetValue(obj,value);return;}
        }
        throw new InvalidOperationException("Fixture field not found: "+field);
    }
    private static void Case(string name,Action body)
    {
        try{body();cases++;}
        catch(Exception e){throw new Exception("Scenario failed: "+name,e);}
    }
    private static string Faces(CubeFaceOrientation s)=>$"{(int)s.Top}{(int)s.Bottom}{(int)s.Front}{(int)s.Back}{(int)s.Left}{(int)s.Right}";
    private static string VisualAxes(Quaternion q)
    {
        string A(Vector3 v)=>$"{MathF.Round(v.x):0},{MathF.Round(v.y):0},{MathF.Round(v.z):0}";
        // Mask negative-zero formatting: its vector is physically identical.
        return (A(q*Vector3.forward)+"/"+A(q*Vector3.up)).Replace("-0","0");
    }
    private static void PhysicalMatches(CubeFaceTracker tracker,Quaternion rotation)
    {
        var pairs=new (Vector3 normal,CubeFace face)[]{(Vector3.up,CubeFace.Blue),(Vector3.down,CubeFace.White),
            (Vector3.forward,CubeFace.Green),(Vector3.back,CubeFace.Purple),(Vector3.left,CubeFace.Red),(Vector3.right,CubeFace.Yellow)};
        foreach(var (target,actual) in new (Vector3,CubeFace)[]{(Vector3.up,tracker.CurrentTopFace),(Vector3.down,tracker.CurrentBottomFace),
            (Vector3.forward,tracker.CurrentFrontFace),(Vector3.back,tracker.CurrentBackFace),(Vector3.left,tracker.CurrentLeftFace),(Vector3.right,tracker.CurrentRightFace)})
            Check(pairs.Any(p=>p.face==actual&&Near(rotation*p.normal,target)), "logical face and visual normal diverged: "+actual+" at "+target);
    }

    private sealed class Board
    {
        public readonly List<TileBase> Tiles=new(); public readonly LevelManager Manager;
        public readonly PlayerCubeController Player; public readonly CubeFaceTracker Faces; public readonly LevelData Data;
        public Board(LevelObjective required=LevelObjective.None,int capacity=96,float frame=.035f,bool preserveSave=false)
        {
            TestHost.Reset(frame,!preserveSave);PresentationSettings.ReducedEffects=false;
            Manager=new GameObject("Manager").AddComponent<LevelManager>();TestHost.Lifecycle(Manager,"Awake");
            Data=new LevelData();Set(Data,"requiredObjectives",required);Set(Data,"parMoves",12);Manager.ConfigureLevel(Data);
            var cube=new GameObject("Player");Faces=cube.AddComponent<CubeFaceTracker>();Player=cube.AddComponent<PlayerCubeController>();
            Set(Player,"levelManager",Manager);Set(Player,"undoLimit",capacity);TestHost.Lifecycle(Player,"Awake");
        }
        public T Add<T>(int x,int y,int height=0,Action<T> setup=null) where T:TileBase,new()
        {
            var go=new GameObject(typeof(T).Name,typeof(MeshRenderer),typeof(Collider),typeof(MeshFilter));
            go.transform.localScale=new Vector3(.96f,.2f,.96f);go.transform.position=new Vector3(x,height-.1f,y);
            go.GetComponent<Renderer>().sharedMaterial=new Material();
            go.GetComponent<MeshFilter>().sharedMesh=new Mesh();
            var t=go.AddComponent<T>();t.ConfigureGrid(new Vector2Int(x,y),height);
            if(t is DoorTile door)
            {
                var v=new GameObject("Gate");v.transform.SetParent(go.transform,false);v.transform.localScale=new Vector3(.83f,25f,.15f);
                Set(door,"doorVisual",v.transform);
            }
            setup?.Invoke(t);TestHost.Lifecycle(t,"Awake");Tiles.Add(t);return t;
        }
        public void Ready(int x=0,int y=0,int h=0)
        {
            Player.BindBoard(Tiles,1,Vector3.zero);Player.ResetForLevel(new Vector3(x,h+.5f,y));
            foreach(var t in Tiles)TestHost.Lifecycle(t,"Start");
        }
        public void Move(Vector2Int d)
        {
            Check(Player.TryMove(d),"legal move refused "+d+" from "+Player.CurrentCell);
            Check(!Player.CanReceiveInput&&!Player.TryMove(d)&&!Player.UndoLastMove(),"in-flight controls accepted another input");
            Drain();
        }
        public void Drain()
        {
            int max=0;while(Player.IsResolvingTurn){if(++max>3200)throw new TimeoutException("turn did not settle");TestHost.Tick();}
        }
        public void Undo(){Check(Player.UndoLastMove(),"undo was unexpectedly unavailable");}
        public string Snapshot()
        {
            string cells=string.Join(",",Tiles.OfType<ReversibleTile>().Select(t=>$"{t.CaptureTurnState()}:{(t.GetComponent<Collider>().enabled?1:0)}:{(t.GetComponent<Renderer>().enabled?1:0)}"));
            return $"{Player.CurrentCell}@{Player.transform.position.y:0.000}|{FacesOfPlayer()}|{VisualAxes(Player.transform.rotation)}|{Player.LastMoveDirection}|{Manager.MoveCount}|{(int)Manager.CompletedObjectives}|{cells}";
        }
        public string FacesOfPlayer()=>Program.Faces(Faces.CaptureOrientation());
    }

    private static void AllOrientations()
    {
        var board=new Board();var f=board.Faces;
        var seen=new HashSet<string>();var queue=new Queue<(CubeFaceOrientation,Quaternion)>();queue.Enqueue((f.CaptureOrientation(),Quaternion.identity));
        while(queue.Count>0)
        {
            var (s,q)=queue.Dequeue();if(!seen.Add(Faces(s)))continue;
            f.RestoreOrientation(s);PhysicalMatches(f,q);
            foreach(var d in Dirs)
            {
                f.RestoreOrientation(s);CubeFace expected=f.PreviewBottomFace(d);f.Roll(d);
                Eq(f.CurrentBottomFace,expected,"previewed face");
                var next=f.CaptureOrientation();var visual=Quaternion.AngleAxis(90f,Vector3.Cross(Vector3.up,GridDirectionUtility.ToWorldDirection(d)))*q;
                PhysicalMatches(f,visual);queue.Enqueue((next,visual));
                f.Roll(new Vector2Int(-d.x,-d.y));Eq(Faces(f.CaptureOrientation()),Faces(s),"roll and inverse");
            }
            f.RestoreOrientation(s);f.TurnClockwise();PhysicalMatches(f,Quaternion.AngleAxis(90f,Vector3.up)*q);
            for(int i=0;i<3;i++)f.TurnClockwise();
            Eq(Faces(f.CaptureOrientation()),Faces(s),"four yaws");
        }
        Eq(seen.Count,24,"cube orientations");
    }
    private static void GoalAndButton()
    {
        var b=new Board(LevelObjective.YellowButton);b.Add<NormalTile>(0,0);var g=b.Add<GoalTile>(1,0);
        var btn=b.Add<ButtonTile>(0,1);btn.ConfigureRequiredFace(RequiredCubeFace.Green);var door=b.Add<DoorTile>(1,1);btn.SetControlledDoors(new[]{door});b.Ready();
        string first=b.Snapshot();
        b.Move(R);Check(!b.Manager.IsLevelComplete,"early exit bypassed objective");b.Undo();Eq(b.Snapshot(),first,"locked goal undo");
        g.OnPlayerLanded(b.Player);Check(!b.Manager.IsLevelComplete,"goal accepted off-tile caller");
        b.Move(U);Check(btn.HasActivated&&door.IsOpen,"valid green face did not open linked gate");
        b.Undo();for(int i=0;i<35;i++)TestHost.Tick();Eq(b.Snapshot(),first,"button and door after canceled animation");
        var gate=door.transform.Children[0];Check(gate.localScale.y>.1f&&gate.lossyScale.y<1f,"closed gate remains tall or invisible after undo");
        b.Move(U);b.Move(R);b.Move(D);
        Check(b.Manager.IsLevelComplete&&!b.Player.CanUndo&&!b.Player.TryMove(U),"winning input not latched");
        Eq(b.Manager.MoveCount,3,"winning move counted before score");Eq(TestHost.ResultCount,1,"one result write");
        b.Manager.CompleteLevel();Eq(TestHost.ResultCount,1,"duplicate win");
        // A legacy or custom spawn directly on an exit still requires an actual arrival.
        // Calling its public callback or inspecting standing support is not a zero-turn win.
        var idle=new Board();var exit=idle.Add<GoalTile>(0,0);idle.Add<NormalTile>(1,0);idle.Ready();
        exit.OnPlayerLanded(idle.Player);idle.Player.CheckCurrentTile();Check(!idle.Manager.IsLevelComplete,"an idle duplicate/contact callback fabricated victory");
        idle.Move(R);idle.Move(L);Check(idle.Manager.IsLevelComplete,"genuine approach to the same exit failed");
    }
    private static void PlateAndBridge(bool single)
    {
        var b=new Board(LevelObjective.PressurePlate|LevelObjective.ToggleBridge);b.Add<NormalTile>(0,0);b.Add<NormalTile>(1,0);
        var plate=b.Add<PressurePlateTile>(0,1);plate.Configure("A",RequiredCubeFace.Any,PlateActivationMode.Toggle,single);
        var bridge=b.Add<ToggleBridgeTile>(1,1);bridge.Configure("A",false);plate.SetControlledBridges(new[]{bridge});b.Ready();
        string first=b.Snapshot();Vector3 original=bridge.transform.lossyScale;
        Check(bridge.GetComponent<Collider>().enabled,"off bridge lost its sensor");b.Move(R);
        Check(!b.Player.TryMove(U)&&!b.Player.WouldFall(U),"inactive bridge must block, not fall");
        Eq(b.Manager.MoveCount,1,"blocked move charged");b.Undo();
        b.Move(U);Check(plate.HasBeenUsed&&bridge.IsActive,"plate failed activation");b.Player.RecheckStandingTile();
        Check(bridge.IsActive,"standing check toggled plate twice");
        Eq(b.Manager.CompletedObjectives,LevelObjective.PressurePlate,"bridge objective earned before traversal");
        string onPlate=b.Snapshot();b.Move(R);
        Eq(b.Manager.CompletedObjectives,LevelObjective.PressurePlate|LevelObjective.ToggleBridge,"crossing active bridge");
        b.Undo();Eq(b.Snapshot(),onPlate,"bridge crossing undo");b.Undo();Eq(b.Snapshot(),first,"plate activation undo");
        b.Move(U);b.Move(D);string preRevisit=b.Snapshot();b.Move(U);Eq(bridge.IsActive,single,"single use / repeat toggle");
        b.Undo();Eq(b.Snapshot(),preRevisit,"reusable vs single-use state rewind");
        Check(Near(original,bridge.transform.lossyScale),"bridge changed root/collider scale");
        for(int i=0;i<12;i++){bridge.DeactivateBridge();bridge.Configure("A",false);bridge.ActivateBridge();}
        Check(Near(bridge.SymbolParent.localScale,Vector3.one)&&Near(bridge.transform.lossyScale,original),"deck progressively shrank");
    }
    private static void RedCooldown()
    {
        var b=new Board();b.Add<NormalTile>(0,0);var red=b.Add<BreakableTile>(1,0);b.Add<NormalTile>(2,0);b.Add<NormalTile>(2,1);b.Ready();
        string start=b.Snapshot();b.Move(R);Check(red.IsCracked&&red.ProvidesFloor&&b.Player.IsStandingOn(red),"red did not crack safely");
        string cracked=b.Snapshot();for(int i=0;i<500;i++)TestHost.Tick();Eq(b.Snapshot(),cracked,"red depends on wall clock");
        b.Move(R);Check(!red.ProvidesFloor&&!red.GetComponent<Collider>().enabled&&!red.GetComponent<Renderer>().enabled,"collapsed red did not remove presentation/sensor");
        Eq(red.RemainingAbsentTurns,1,"red next-turn cooldown");string absent=b.Snapshot();
        Check(b.Player.WouldFall(L)&&!b.Player.TrySafeMove(L),"safe input crossed missing red");
        int depth=b.Player.UndoDepth;b.Move(L);Eq(b.Snapshot(),absent,"fall into temporary hole was not transactional");Eq(b.Player.UndoDepth,depth,"failed fall polluted history");
        b.Move(U);Check(red.ProvidesFloor&&!red.IsBroken&&red.GetComponent<Renderer>().enabled,"red failed to return on T+2");
        b.Undo();Eq(b.Snapshot(),absent,"red cooldown undo");b.Undo();Eq(b.Snapshot(),cracked,"red departure undo");
        b.Undo();Eq(b.Snapshot(),start,"red trigger undo");
    }
    private static void OneUse()
    {
        var b=new Board(LevelObjective.OneTime);b.Add<NormalTile>(0,0);var one=b.Add<OneTimeTile>(1,0);b.Add<NormalTile>(2,0);b.Add<GoalTile>(1,1);b.Ready();
        string start=b.Snapshot();b.Move(R);Check(one.HasBeenSteppedOn&&!one.IsBroken,"one-time entry");
        string onOne=b.Snapshot();b.Move(R);
        Check(one.IsBroken&&!one.GetComponent<Collider>().enabled,"one-time departure didn't remove collider");
        Eq(b.Manager.CompletedObjectives,LevelObjective.OneTime,"one-time objective precedes next landing");
        b.Undo();Eq(b.Snapshot(),onOne,"one-time tile resurrected without changed armed state");b.Undo();Eq(b.Snapshot(),start,"one-time entry rollback");
        b.Move(R);b.Move(U);Check(b.Manager.IsLevelComplete&&one.IsBroken,"exiting one-time straight to required goal failed");
    }
    private static void Chains(float frame,bool reduced)
    {
        var b=new Board(frame:frame);PresentationSettings.ReducedEffects=reduced;b.Add<NormalTile>(0,0);b.Add<IceTile>(1,0);b.Add<JumpTile>(2,0);
        // (3,0) is real void. Midair skipping it must not fire a fall.
        b.Add<TurntableTile>(4,0);b.Ready();string first=b.Snapshot();b.Move(R);
        Eq(b.Player.CurrentCell,new Vector2Int(4,0),"ice→jump→turntable position");Eq(b.Manager.MoveCount,1,"automatic chain charged extra moves");
        Eq(b.Player.UndoDepth,1,"automatic chain added extra undo");
        Eq(b.Manager.CompletedObjectives,LevelObjective.IceSlide|LevelObjective.GreenJump|LevelObjective.Turntable,"automatic chain objective mask");
        Eq(b.Faces.CurrentBottomFace,CubeFace.White,"turntable changed bottom");Eq(b.Faces.CurrentFrontFace,CubeFace.Red,"clockwise world-y yaw");
        PhysicalMatches(b.Faces,b.Player.transform.rotation);
        Check(!b.Player.TryForcedMove(R)&&!b.Player.TryTurntable(),"out-of-turn forced action");
        string once=b.Snapshot();b.Undo();Eq(b.Snapshot(),first,"chain undo");b.Move(R);Eq(b.Snapshot(),once,"chain replay");
    }
    private static void ForcedBlockAndSkip()
    {
        foreach(int blockedAt in new[]{2,3})
        {
            var b=new Board();b.Add<NormalTile>(0,0);b.Add<JumpTile>(1,0);
            if(blockedAt!=2)b.Add<NormalTile>(2,0);
            b.Add<DoorTile>(blockedAt,0);if(blockedAt!=3)b.Add<NormalTile>(3,0);b.Ready();b.Move(R);
            Eq(b.Player.CurrentCell,new Vector2Int(1,0),"half jump through blocker");
            Eq(b.Manager.CompletedObjectives,LevelObjective.None,"blocked jump gave objective");
        }
        {var b=new Board();b.Add<NormalTile>(0,0);b.Add<IceTile>(1,0);b.Add<DoorTile>(2,0);b.Ready();b.Move(R);
         Eq(b.Player.CurrentCell,new Vector2Int(1,0),"ice should stop at door");Eq(b.Manager.CompletedObjectives,LevelObjective.None,"blocked ice no credit");}
        {var b=new Board();b.Add<NormalTile>(0,0);b.Add<JumpTile>(1,0);b.Add<TurntableTile>(2,0);b.Add<NormalTile>(3,0);b.Ready();b.Move(R);
         Eq(b.Manager.CompletedObjectives,LevelObjective.GreenJump,"passed-over yaw pad fired");Eq(b.Faces.CurrentBottomFace,CubeFace.Red,"three actual rolls after jump");}
        {var b=new Board();b.Add<NormalTile>(0,0);b.Add<JumpTile>(1,0);b.Add<GoalTile>(2,0);b.Add<NormalTile>(3,0);b.Ready();b.Move(R);
         Check(!b.Manager.IsLevelComplete,"jumping over goal incorrectly won");}
        {var b=new Board();b.Add<NormalTile>(0,0);b.Add<JumpTile>(1,0);b.Add<NormalTile>(3,0,2);b.Ready();b.Move(R);
         Eq(b.Player.CurrentCell,new Vector2Int(1,0),"jump climbed illegal cliff");}
        {var b=new Board();b.Add<NormalTile>(0,0);b.Add<JumpTile>(1,0);b.Add<NormalTile>(2,0,1);b.Add<NormalTile>(3,0,2);b.Ready();b.Move(R);
         Check(Near(b.Player.transform.position,new Vector3(3,2.5f,0)),"legal stepped jump refused/wrong height");}
    }
    private static void FailedChain()
    {
        var b=new Board();b.Add<NormalTile>(0,0);var one=b.Add<OneTimeTile>(1,0);b.Add<IceTile>(2,0);b.Add<JumpTile>(3,0);b.Ready();
        b.Move(R);string before=b.Snapshot();int serial=b.Player.RewindSerial;b.Move(R);
        Eq(b.Snapshot(),before,"failed auto chain left broken tile/objective/move/orientation");Eq(b.Player.UndoDepth,1,"failed chain retained history");
        Eq(b.Player.RewindSerial,serial+1,"fall did not signal input release");Eq(SceneManager.Loads,0,"ordinary fall reloaded scene");
        Check(!one.IsBroken&&one.HasBeenSteppedOn,"failed chain permanently damaged standing tile");
    }
    private static void RingAtCapacity()
    {
        var b=new Board(capacity:3);b.Add<NormalTile>(0,0);b.Add<NormalTile>(1,0);b.Ready();
        var states=new List<string>{b.Snapshot()};
        for(int i=0;i<9;i++){b.Move((i&1)==0?R:L);states.Add(b.Snapshot());}
        Eq(b.Player.UndoDepth,3,"ring limit");
        b.Move(U);Eq(b.Snapshot(),states[9],"fall at capacity");Eq(b.Player.UndoDepth,3,"pending fall evicted oldest committed undo");
        for(int i=8;i>=6;i--){b.Undo();Eq(b.Snapshot(),states[i],"ring wrap restore");}
        Check(!b.Player.CanUndo&&!b.Player.UndoLastMove(),"wrapped ring over-popped");
        b.Move(R);Eq(b.Player.UndoDepth,1,"new branch after ring drained");
    }
    private static void PauseAndRebuild()
    {
        var b=new Board();b.Add<NormalTile>(0,0);b.Add<NormalTile>(1,0);b.Ready();
        Time.timeScale=0;Check(!b.Player.TryMove(R)&&!b.Player.CanReceiveInput,"paused input accepted");
        Time.timeScale=1;Check(b.Player.TryMove(R),"resume failed");Time.timeScale=0;
        Vector3 before=b.Player.transform.position;for(int i=0;i<30;i++)TestHost.Tick();Check(Near(before,b.Player.transform.position),"roll advanced while paused");
        Time.timeScale=1;b.Drain();Check(b.Player.CanUndo,"completed after resume");b.Player.SuspendBoard();Check(!b.Player.CanReceiveInput&&!b.Player.CanUndo,"suspended board still interactive");
        Check(!b.Player.WouldFall(D)&&!b.Player.CanReceiveInput,"preview reactivated retired tiles before rebinding");
        b.Ready();Eq(b.Player.UndoDepth,0,"rebuilt board kept snapshots");Check(b.Player.CanReceiveInput,"rebuilt board unusable");
        b.Manager.CompleteLevel();Set(b.Player,"levelManager",null); // legacy manager bound lazily
        Check(!b.Player.TryMove(R)&&!b.Player.IsResolvingTurn,"late manager allowed a turn after its result");
    }
    private static void FaceRejectAndColor()
    {
        var b=new Board();b.Add<NormalTile>(0,0);var btn=b.Add<ButtonTile>(1,0);btn.ConfigureRequiredFace(RequiredCubeFace.Green);
        var renderer=btn.GetComponent<Renderer>();int id=Shader.PropertyToID("_BaseColor");var block=new MaterialPropertyBlock();var baseline=new Color(.11f,.21f,.81f);block.SetColor(id,baseline);renderer.SetPropertyBlock(block);
        var plate=b.Add<PressurePlateTile>(0,1);plate.Configure("B",RequiredCubeFace.Purple,PlateActivationMode.Toggle,true);
        var bridge=b.Add<ToggleBridgeTile>(1,1);bridge.Configure("B",false);plate.SetControlledBridges(new[]{bridge});b.Ready();
        b.Move(U);Check(!plate.HasBeenUsed&&!bridge.IsActive,"mismatched face toggled bridge");b.Undo();
        b.Move(R);Check(!btn.HasActivated,"mismatched face activated button");b.Undo();for(int i=0;i<22;i++)TestHost.Tick();
        renderer.GetPropertyBlock(block);Eq(block.GetColor(id).b,baseline.b,"rejection timer wiped original face tint after undo");
        btn.ConfigureRequiredFace(RequiredCubeFace.Yellow);b.Move(R);Check(btn.HasActivated,"correct face after rejection");
        for(int i=0;i<22;i++)TestHost.Tick();renderer.GetPropertyBlock(block);Check(block.GetColor(id).g>.9f,"stale rejection wiped activation color");
        b.Undo();renderer.GetPropertyBlock(block);Eq(block.GetColor(id).r,baseline.r,"undo did not restore custom face tint");
    }
    private static void RandomReplay()
    {
        var b=new Board(capacity:17,frame:.08f);PresentationSettings.ReducedEffects=true;
        for(int y=-2;y<=2;y++)for(int x=-2;x<=2;x++){if((x+y)%3==0&&(x!=0||y!=0))b.Add<TurntableTile>(x,y);else b.Add<NormalTile>(x,y);}
        b.Ready();var states=new List<string>();var rng=new Random(381902);
        for(int n=0;n<1400;n++)
        {
            if(states.Count>0 && rng.Next(4)==0)
            {int idx=states.Count-1;b.Undo();Eq(b.Snapshot(),states[idx],"generated undo");states.RemoveAt(idx);}
            else
            {
                var dir=Dirs[rng.Next(4)];bool willFall=b.Player.WouldFall(dir);string before=b.Snapshot();b.Move(dir);
                if(willFall)Eq(b.Snapshot(),before,"generated fall rollback");
                else {states.Add(before);if(states.Count>17)states.RemoveAt(0);}
            }
            Eq(b.Player.UndoDepth,states.Count,"generated history depth");PhysicalMatches(b.Faces,b.Player.transform.rotation);
        }
    }

    public static int Main(string[] args)
    {
        if(args.Contains("--sign-sheet")) return SignSheet(args);
        if(args.Contains("--builder")) return BuilderSmoke(args);
        if(args.Contains("--in-flight")) return InFlightCampaign(args);
        if(args.Contains("--graph")) return GraphMain(args);
        Case("localized stage labels and backwards-compatible fallbacks",()=>{
            var d=new LevelData();Set(d,"levelName","Level_32");Set(d,"displayName","Spindle");Set(d,"playerHint","Watch the edge.");
            CampaignLocale.TestTurkish=true;
            Eq(d.DisplayName,"Spindle","missing Turkish title");Eq(d.PlayerHint,"Watch the edge.","missing Turkish hint");
            Set(d,"displayNameTr","Mil");Set(d,"playerHintTr","Kenara dikkat et.");
            Eq(d.DisplayName,"Mil","Turkish title");Eq(d.PlayerHint,"Kenara dikkat et.","Turkish hint");
            CampaignLocale.TestTurkish=false;Eq(d.DisplayName,"Spindle","English title");Eq(d.PlayerHint,"Watch the edge.","English hint");
        });
        Case("all 24 orientations and 96 directional inverse pairs",AllOrientations);
        Case("real goal gate, switch, animated door, score idempotence",GoalAndButton);
        foreach(bool single in new[]{true,false})Case("plate/bridge activation: single="+single,()=>PlateAndBridge(single));
        Case("red safe/absent/recovery and reversible timer",RedCooldown);Case("one-use departure→goal",OneUse);
        foreach(float frame in new[]{1f/120f,1f/30f,.19f})foreach(bool reduced in new[]{true,false})
            Case("ice/jump/void/yaw chain at frame "+frame+" reduced="+reduced,()=>Chains(frame,reduced));
        Case("blocked launch, skipped intermediate effects, height constraints",ForcedBlockAndSkip);
        Case("force-chain failure rolls back all participants",FailedChain);Case("full history and failed pending move",RingAtCapacity);
        Case("pausing midway/rebuilding",PauseAndRebuild);Case("face rejection and deferred visual feedback",FaceRejectAndColor);
        Case("keyboard / touch / modal / focus regression",InputAdapter);
        Case("real touch adapter with changing projected axes and interrupted releases",ProjectedTouchEvents);
        Case("first accepted input clock, paused and interrupted sessions",ActiveAttemptTimer);
        Case("80 ms single fresh-edge window and cancellation",FreshBuffer);
        Case("physical source adapters: early vs late key, D-pad and stick taps",FreshDeviceEdges);
        Case("last-frame roll, goal, yaw and fall suspend/focus boundaries",InterruptedSettlement);
        Case("buffered device ownership, hot swap, zero-frame menus and held release",FreshEdgeInterruptions);
        Case("no lost transaction when Unity deactivates and re-enables the player root",ActorDeactivation);
        Case("development-only diagnostics observe accepted voluntary commands without altering play",VoluntaryDiagnosticDispatch);
        Case("actual authored goal/navigation/route survives local storage failures and explicit retry",()=>SceneStorageRecovery(args));
        Case("optional presentation failures isolate all lanes and preserve transactions/results",()=>PresentationIsolation(args));
        Case("paused and unfocused parent resume after a deferred animation handoff",DelayedAnimationHandoff);
        Case("face-rejection named/pipped bilingual cues",()=>{
            foreach(bool turkish in new[]{false,true})
            {
                CampaignLocale.TestTurkish=turkish;
                string[] names=turkish?new[]{"Beyaz 1","Mavi 2","Kırmızı 3","Sarı 4","Yeşil 5","Mor 6"}:
                    new[]{"White 1","Blue 2","Red 3","Yellow 4","Green 5","Purple 6"};
                for(int required=0;required<names.Length;required++)for(int actual=0;actual<names.Length;actual++)
                {
                    string message=CircuitCueText.Rejection((RequiredCubeFace)(required+1),(CubeFace)actual);
                    string[] parts=message.Split('|');
                    Check(parts.Length==2&&parts[0].Contains(names[required])&&parts[1].Contains(names[actual]),
                        "bilingual switch mismatch: "+message);
                }
            }
            CampaignLocale.TestTurkish=false;
        });
        Case("gamepad rig, device samples and controller lifecycle",()=>GamepadAdapter(args));
        Case("earned route: ties, branch invalidation, over-cap and recovery",()=>RouteDurability(args));
        Case("actual floor/face mesh geometry, contrast and mark state",MeshAndInk);
        Case("side-effect-free immediate-neighbor check and recovery",SafeNeighbor);
        Case("1,400 seeded input/undo/recovery operations",RandomReplay);
        Console.WriteLine($"PASS: {cases} scenario groups, {assertions:N0} assertions; actual C# controller/tiles/goal/history, managed test host.");
        if (!args.Contains("--fixtures-only")) { ReplayCampaign(args); BuilderSmoke(args); InFlightCampaign(args); }
        return 0;
    }
}

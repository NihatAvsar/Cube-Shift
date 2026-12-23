using System;
using System.Reflection;
using CubeShift.Core;
using CubeShift.LevelDesign;
using CubeShift.Player;
using CubeShift.Tiles;
using UnityEngine;
using UnityEngine.InputSystem;

internal static partial class Program
{
    private static void AppEvent(Component component,string name,bool value)=>
        component.GetType().GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(component,new object[]{value});
    private static void ActiveAttemptTimer()
    {
        var b=new Board(frame:.01f);Set(b.Data,"parMoves",2);b.Add<NormalTile>(0,0);b.Add<DoorTile>(1,0);
        b.Add<NormalTile>(0,1);b.Add<GoalTile>(0,2);b.Ready();
        void Frames(int n){for(int i=0;i<n;i++)TestHost.Tick();}
        void Same(float a,float expected,string what)=>Check(Math.Abs(a-expected)<.0007f,what+" actual="+a+" expected="+expected);
        Frames(730);Check(!b.Manager.HasStartedTimer,"reading the stage started its clock");Same(b.Manager.ElapsedSeconds,0,"idle launch time");
        Check(!b.Player.TryMove(R)&&!b.Manager.HasStartedTimer,"closed door started clock");
        Time.timeScale=0;Check(!b.Player.TryMove(U)&&!b.Manager.HasStartedTimer,"paused input started clock");Frames(30);Time.timeScale=1;
        Check(b.Player.TryMove(L)&&b.Manager.HasStartedTimer,"the first real (unsafe) voluntary move did not start timing");Same(b.Manager.ElapsedSeconds,0,"initial reading time counted");
        b.Drain();Check(b.Manager.MoveCount==0&&b.Manager.ElapsedSeconds>.3f,"fall cleared time together with its move count");
        float afterFall=b.Manager.ElapsedSeconds;Frames(40);Same(b.Manager.ElapsedSeconds,afterFall+.4f,"active planning time not counted");
        b.Move(U);float beforeUndo=b.Manager.ElapsedSeconds;b.Undo();Same(b.Manager.ElapsedSeconds,beforeUndo,"Undo back to spawn rewound the clock");
        Time.timeScale=0;Frames(100);Same(b.Manager.ElapsedSeconds,beforeUndo,"pause/menu time counted");Time.timeScale=1;
        void Both(string name,bool flag){AppEvent(b.Player,name,flag);AppEvent(b.Manager,name,flag);}
        Both("OnApplicationFocus",false);Frames(105);Same(b.Manager.ElapsedSeconds,beforeUndo,"unfocused background time counted");
        Check(!b.Player.TryMove(U),"background received a voluntary command");Both("OnApplicationPause",true);Both("OnApplicationFocus",true);
        Frames(105);Same(b.Manager.ElapsedSeconds,beforeUndo,"focus resumed a suspended clock");Both("OnApplicationPause",false);Frames(20);
        Same(b.Manager.ElapsedSeconds,beforeUndo+.2f,"OS resume did not restart active segment");
        b.Move(U);b.Move(U);float result=b.Manager.ElapsedSeconds;Check(b.Manager.IsLevelComplete&&result>beforeUndo,"actual goal did not finish clock");
        Same(ProgressManager.GetBestTime(1),result,"persisted elapsed differs from frozen result");
        Eq(ProgressManager.GetStars(1),3,"active seconds affected move-only mastery");Frames(145);Same(b.Manager.ElapsedSeconds,result,"result continued ticking");
        b.Manager.ConfigureLevel(b.Data);b.Player.ResetForLevel(new Vector3(0,.5f,0));
        Check(!b.Manager.HasStartedTimer&&b.Manager.ElapsedSeconds==0&&b.Manager.MoveCount==0,"fresh board kept previous clock");
        b.Move(U);Check(b.Manager.HasStartedTimer,"fresh attempt did not start");
        b.Player.ResetForLevel(new Vector3(0,.5f,0));
        Check(!b.Manager.HasStartedTimer&&b.Manager.ElapsedSeconds==0&&b.Manager.MoveCount==0&&b.Player.UndoDepth==0,
            "explicit legacy/manual spawn reset retained the previous attempt");
        Same(ProgressManager.GetBestTime(1),result,"restart destroyed personal time");
        var preview=new Board(frame:.01f,preserveSave:true);TestHost.SceneName="MechanicsPreview";preview.Add<NormalTile>(0,0);preview.Add<GoalTile>(1,0);preview.Ready();preview.Move(R);
        Check(preview.Manager.IsLevelComplete,"preview cannot be played");Same(ProgressManager.GetBestTime(1),result,"unnumbered preview polluted real records");
    }
    private static Board BufferBoard()
    {
        var b=new Board(frame:.01f);b.Add<NormalTile>(0,0);b.Add<NormalTile>(1,0);b.Add<NormalTile>(2,0);
        b.Add<NormalTile>(1,1);b.Add<NormalTile>(0,1);b.Ready();return b;
    }
    private static void TickFor(float seconds)
    {
        double stop=Time.unscaledTimeAsDouble+seconds;
        while(Time.unscaledTimeAsDouble<stop)TestHost.Tick();
    }
    private static void Late(Board b)
    {
        Check(b.Player.TryMove(R),"first voluntary roll rejected");TickFor(.165f);
        Check(b.Player.IsResolvingTurn&&b.Player.IsMoving&&b.Manager.MoveCount==1,"fixture missed the late part of first roll");
    }
    private static void FreshBuffer()
    {
        var b=BufferBoard();Check(b.Player.TryMove(R),"first roll");TickFor(.080f);
        Check(!b.Player.TryQueueFreshMove(U),"edge with >80ms remaining was accepted");TickFor(.090f);
        Check(!b.Player.TryMove(U)&&!b.Player.TrySafeMove(U),"direct APIs accepted in-flight");
        Check(b.Player.TryQueueFreshMove(U),"late new edge was lost");Check(!b.Player.TryQueueFreshMove(R),"second edge replaced/extended slot");
        Eq(b.Manager.MoveCount,1,"buffer counted input before settlement");b.Drain();
        Eq(b.Manager.MoveCount,2,"buffered turn under/overcounted");Eq(b.Player.CurrentCell,new Vector2Int(1,1),"wrong buffered direction");
        Eq(b.Player.UndoDepth,2,"buffered input merged into previous snapshot");
        b.Undo();Eq(b.Player.CurrentCell,R,"undo of buffered move did not return to its own boundary");b.Undo();Eq(b.Player.CurrentCell,Vector2Int.zero,"second Undo");
        TickFor(.5f);Eq(b.Manager.MoveCount,0,"buffer replayed after Undo");
        foreach(string interrupt in new[]{"pause","modal-between-frames","focus","OS","undo","rebuild","hitch","disable"})
        {
            b=BufferBoard();Late(b);Check(b.Player.TryQueueFreshMove(U),interrupt+": missing setup edge");
            switch(interrupt)
            {
                case "pause":Time.timeScale=0;TickFor(.035f);Time.timeScale=1;break;
                case "modal-between-frames":b.Player.CancelBufferedInput();Time.timeScale=0;Time.timeScale=1;break;
                case "focus":AppEvent(b.Player,"OnApplicationFocus",false);AppEvent(b.Player,"OnApplicationFocus",true);break;
                case "OS":AppEvent(b.Player,"OnApplicationPause",true);AppEvent(b.Player,"OnApplicationPause",false);break;
                case "undo":Check(!b.Player.UndoLastMove(),"in-flight Undo must not commit");break;
                case "rebuild":b.Player.SuspendBoard();b.Ready();break;
                case "hitch":TestHost.FrameSeconds=.12f;break;
                case "disable":TestHost.Lifecycle(b.Player,"OnDisable");break;
            }
            b.Drain();TickFor(.18f);
            Eq(b.Manager.MoveCount,interrupt=="rebuild"?0:1,interrupt+" leaked the queued command");
            Eq(b.Player.CurrentCell,interrupt=="rebuild"?Vector2Int.zero:R,interrupt+" leaked location");
        }
        b=BufferBoard();Set(b.Player,"allowLateMoveBuffer",false);Late(b);Check(!b.Player.TryQueueFreshMove(U),"inspector-off still buffered");b.Drain();
        var gateBoard=new Board(frame:.01f);gateBoard.Add<NormalTile>(0,0);gateBoard.Add<NormalTile>(1,0);var door=gateBoard.Add<DoorTile>(2,0);
        gateBoard.Ready();Late(gateBoard);Check(!gateBoard.Player.TryQueueFreshMove(R)&&!gateBoard.Player.TryQueueFreshMove(U),"unsafe gap or closed gate claimed the slot");
        door.Open();Check(gateBoard.Player.TryQueueFreshMove(R),"opened target not eligible");door.Close();gateBoard.Drain();
        Eq(gateBoard.Manager.MoveCount,1,"buffer ignored gate change before settlement");door.Open();TickFor(.2f);Eq(gateBoard.Manager.MoveCount,1,"old blocked command replayed after gate reopened");
        gateBoard.Move(U);Eq(gateBoard.Player.CurrentCell,R,"intentional direct fall no longer works");
        foreach(string special in new[]{"ice","jump","yaw","goal","void"})
        {
            b=new Board(frame:.01f);b.Add<NormalTile>(0,0);b.Add<NormalTile>(1,1);b.Add<NormalTile>(2,0);b.Add<NormalTile>(3,0);
            if(special=="ice")b.Add<IceTile>(1,0);else if(special=="jump")b.Add<JumpTile>(1,0);
            else if(special=="yaw")b.Add<TurntableTile>(1,0);else if(special=="goal")b.Add<GoalTile>(1,0);b.Ready();
            Late(b);Check(!b.Player.TryQueueFreshMove(U),special+" accepted early intent");
            TickFor(.221f);Check(!b.Player.TryQueueFreshMove(U),special+" accepted carry across continuation/fall/result");b.Drain();
            Eq(b.Manager.MoveCount,special=="void"?0:1,"unexpected extra special input");
        }
    }
    private static void FreshDeviceEdges()
    {
        foreach(string surface in new[]{"keyboard","stick","dpad"})
        foreach(bool late in new[]{false,true})
        {
            var b=BufferBoard();var keys=Keyboard.current=new Keyboard();var pad=Gamepad.current=new Gamepad();
            var kb=b.Player.gameObject.AddComponent<PlayerInputHandler>();TestHost.Lifecycle(kb,"Awake");TestHost.Lifecycle(kb,"OnEnable");
            var gp=new GameObject("Gamepad").AddComponent<CampaignGamepadInput>();Set(gp,"player",b.Player);TestHost.Lifecycle(gp,"OnEnable");
            void Frame(){TestHost.Lifecycle(kb,"Update");TestHost.Lifecycle(gp,"Update");TestHost.Tick();keys.EndFrame();}
            void Frames(int n){for(int i=0;i<n;i++)Frame();}
            void Down(Vector2Int dir)
            {
                if(surface=="keyboard"){var k=dir==R?keys.dKey:keys.wKey;k.isPressed=k.wasPressedThisFrame=true;}
                else if(surface=="stick")pad.leftStick.Value=new Vector2(dir.x,dir.y);else pad.dpad.Value=new Vector2(dir.x,dir.y);
            }
            void Up(){keys.dKey.isPressed=keys.wKey.isPressed=false;pad.leftStick.Value=pad.dpad.Value=Vector2.zero;}
            Frames(2);Down(R);Frame();Up();Frames(late?16:4);
            Down(U);Frame();Up();Frames(80);
            Eq(b.Manager.MoveCount,late?2:1,surface+" fresh tap timing");Eq(b.Player.CurrentCell,late?new Vector2Int(1,1):R,surface+" final cell");
        }
    }

    private static void InterruptedSettlement()
    {
        foreach (string mode in new[]{"ordinary","goal","turntable","fall"})
        foreach (string gate in new[]{"menu","focus","suspend"})
        {
            var b=new Board(frame:.01f);b.Add<NormalTile>(0,0);
            if(mode=="ordinary")b.Add<NormalTile>(1,0);else if(mode=="goal")b.Add<GoalTile>(1,0);
            else if(mode=="turntable")b.Add<TurntableTile>(1,0);
            b.Ready();Check(b.Player.TryMove(R),"boundary setup");
            int frames=0;
            while (mode=="fall"?!b.Player.IsFalling:mode=="turntable"?b.Player.CurrentTile is not TurntableTile:
                !Near(b.Player.transform.position,new Vector3(1,.5f,0)))
            {if(++frames>100)throw new Exception("missed pre-settlement boundary: "+mode);TestHost.Tick();}
            Check(b.Player.IsResolvingTurn&&!b.Manager.IsLevelComplete&&b.Player.UndoDepth==0,"could not observe final yield at "+mode);
            string faces=b.FacesOfPlayer();Vector3 pos=b.Player.transform.position,front=b.Player.transform.rotation*Vector3.forward;
            float elapsed=b.Manager.ElapsedSeconds;int rewinds=b.Player.RewindSerial;
            void Gate(bool stop)
            {
                if(gate=="menu"){if(stop)b.Player.CancelBufferedInput();Time.timeScale=stop?0:1;}
                else {string hook=gate=="focus"?"OnApplicationFocus":"OnApplicationPause";
                    AppEvent(b.Player,hook,gate=="focus"?!stop:stop);AppEvent(b.Manager,hook,gate=="focus"?!stop:stop);}
            }
            Gate(true);TickFor(.8f);
            Check(b.Player.IsResolvingTurn&&!b.Manager.IsLevelComplete&&b.Player.UndoDepth==0&&b.Player.RewindSerial==rewinds,
                gate+" committed or rewound the "+mode+" landing behind a modal/background");
            Check(faces==b.FacesOfPlayer()&&Near(pos,b.Player.transform.position)&&Near(front,b.Player.transform.rotation*Vector3.forward),
                gate+" advanced the "+mode+" animation");
            Check(Math.Abs(b.Manager.ElapsedSeconds-elapsed)<.0007f,gate+" advanced the interrupted timer");
            Gate(false);b.Drain();Check(b.Manager.IsLevelComplete==(mode=="goal")&&b.Player.UndoDepth==(mode=="fall"?0:1),
                "resuming "+gate+" forgot the original "+mode+" movement");
        }
    }

    private static void FreshEdgeInterruptions()
    {
        foreach (bool byKey in new[]{true,false})
        foreach (string interruption in new[]{"disconnect","disable-device","swap","disable-adapter","unrelated","instant-menu-held"})
        {
            var b=BufferBoard();var keys=Keyboard.current=new Keyboard();var pad=Gamepad.current=new Gamepad();
            var kb=b.Player.gameObject.AddComponent<PlayerInputHandler>();TestHost.Lifecycle(kb,"Awake");TestHost.Lifecycle(kb,"OnEnable");
            var gp=new GameObject("Gamepad").AddComponent<CampaignGamepadInput>();Set(gp,"player",b.Player);TestHost.Lifecycle(gp,"OnEnable");
            void Frame(){if(kb.enabled)TestHost.Lifecycle(kb,"Update");if(gp.enabled)TestHost.Lifecycle(gp,"Update");TestHost.Tick();keys.EndFrame();}
            void Frames(int n){for(int i=0;i<n;i++)Frame();}
            Frames(2);Check(b.Player.TryMove(R),"legal seed");Frames(16);
            if(byKey)keys.wKey.isPressed=keys.wKey.wasPressedThisFrame=true;else pad.dpad.Value=new Vector2(0,1);
            Frame();
            if(interruption!="instant-menu-held"){keys.wKey.isPressed=false;pad.dpad.Value=Vector2.zero;}
            switch(interruption)
            {
                case "disconnect":if(byKey)Keyboard.current=null;else Gamepad.current=null;break;
                case "disable-device":if(byKey)keys.enabled=false;else pad.enabled=false;break;
                case "swap":if(byKey)Keyboard.current=new Keyboard();else Gamepad.current=new Gamepad();break;
                case "disable-adapter":MonoBehaviour source=byKey?(MonoBehaviour)kb:gp;source.enabled=false;TestHost.Lifecycle(source,"OnDisable");break;
                case "unrelated":if(byKey)Gamepad.current=null;else Keyboard.current=null;break;
                case "instant-menu-held":b.Player.CancelBufferedInput();Time.timeScale=0;Time.timeScale=1;break;
            }
            Frames(140);bool shouldMove=interruption=="unrelated";
            Eq(b.Manager.MoveCount,shouldMove?2:1,"buffer owner "+byKey+" / "+interruption);
            Eq(b.Player.CurrentCell,shouldMove?new Vector2Int(1,1):R,"buffer isolation location "+byKey+" / "+interruption);
            if(interruption=="instant-menu-held")
            {
                keys.wKey.isPressed=false;pad.dpad.Value=Vector2.zero;Frames(3);
                if(byKey)keys.wKey.wasPressedThisFrame=keys.wKey.isPressed=true;else pad.dpad.Value=new Vector2(0,1);
                Frame();keys.wKey.isPressed=false;pad.dpad.Value=Vector2.zero;Frames(45);
                Eq(b.Player.CurrentCell,new Vector2Int(1,1),"fresh post-modal intent ignored");Eq(b.Manager.MoveCount,2,"post-modal move count");
            }
        }
    }

    private static void ActorDeactivation()
    {
        foreach (string phase in new[]{"first-roll","forced-step","fall"})
        {
            var b=new Board(frame:.01f);b.Add<NormalTile>(0,0);b.Add<NormalTile>(1,0);
            b.Add<IceTile>(2,0);b.Add<NormalTile>(3,0);b.Ready();b.Move(R);
            string baseline=b.Snapshot();int rewind=b.Player.RewindSerial;
            Check(b.Player.TryMove(phase=="fall"?U:R),"deactivation seed");
            for(int n=0;phase=="forced-step"&&b.Player.CurrentTile is not IceTile||phase=="fall"&&!b.Player.IsFalling;n++)
            {if(n>100)throw new Exception("never reached "+phase);TestHost.Tick();}
            b.Player.gameObject.SetActive(false);TestHost.Lifecycle(b.Player,"OnDisable");TickFor(.45f);
            // Unity drops coroutines when a GameObject (as opposed to just its Behaviour)
            // is deactivated; the host scheduler does too. Enabling it must not strand an
            // invisible pending transaction or the preceding committed Undo boundary.
            b.Player.gameObject.SetActive(true);TestHost.Lifecycle(b.Player,"OnEnable");TickFor(.45f);
            Check(b.Player.CanReceiveInput&&!b.Player.IsResolvingTurn,"deactivated actor stayed locked after "+phase);
            Eq(b.Snapshot(),baseline,"deactivation restoration "+phase);
            Eq(b.Player.RewindSerial,rewind+1,"held controls not invalidated "+phase);b.Undo();
            Eq(b.Manager.MoveCount,0,"previous valid turn disappeared");b.Move(R);Eq(b.Player.CurrentCell,R,"re-enabled actor cannot play");
        }
    }

    private static void VoluntaryDiagnosticDispatch()
    {
        var b=new Board(frame:.01f);b.Add<NormalTile>(0,0);b.Add<DoorTile>(-1,0);b.Add<IceTile>(1,0);
        b.Add<JumpTile>(2,0);b.Add<NormalTile>(4,0);b.Ready();
        int count=0;bool wrong=false;
        void Observe(LevelManager owner)
        {
            count++;if(owner!=b.Manager||owner.MoveCount<1||!owner.HasStartedTimer||!b.Player.IsResolvingTurn)wrong=true;
        }
        LevelManager.AcceptedMoveForDiagnostics+=Observe;
        try
        {
            Check(!b.Player.TryMove(L)&&!b.Player.TrySafeMove(D),"diagnostic blocker setup");
            Time.timeScale=0;Check(!b.Player.TryMove(R),"paused command accepted");Time.timeScale=1;
            Eq(count,0,"read/block/safe refusal was sampled");
            b.Move(D);Eq(count,1,"actual falling input must count once even after rollback");Eq(b.Manager.MoveCount,0,"fall retained score");
            b.Move(R);Eq(b.Player.CurrentCell,new Vector2Int(4,0),"four-roll ice+jump chain setup");
            Eq(count,2,"forced rolls sampled as voluntary commands");b.Undo();Eq(count,2,"undo sampled as a command");
            b=BufferBoard();Late(b);Eq(count,3,"ordinary input not sampled");
            Check(b.Player.TryQueueFreshMove(U),"late accepted edge");Eq(count,3,"uncommitted edge sampled");
            b.Drain();Eq(count,4,"physically started buffered turn not sampled");
            b.Undo();b.Undo();Eq(count,4,"rewinding increased monotonic diagnostic count");
            Late(b);Check(b.Player.TryQueueFreshMove(U),"cancel-buffer seed");b.Player.CancelBufferedInput();b.Drain();
            Eq(count,5,"canceled fresh edge sampled");Check(!wrong,"diagnostic ran before valid acceptance or used wrong manager");
        }
        finally{LevelManager.AcceptedMoveForDiagnostics-=Observe;}
        b.Undo();
        void Throw(LevelManager owner)=>throw new InvalidOperationException("intentional test-only diagnostic callback");
        LevelManager.AcceptedMoveForDiagnostics+=Throw;
        try
        {
            b.Move(R);Check(b.Player.CanUndo&&b.Manager.MoveCount==1&&b.Player.CurrentCell==R,
                "optional development diagnostics stranded a valid move after a sample error");
        }
        finally{LevelManager.AcceptedMoveForDiagnostics-=Throw;}
        Eq(count,5,"unsubscribed capture still observed moves");
    }

    private static void DelayedAnimationHandoff()
    {
        // The safety of a goal or transaction must not rely on child and parent
        // being sampled in the same dispatcher tick (engine update phases can differ).
        foreach(bool yaw in new[]{false,true})foreach(bool foreground in new[]{false,true})
        {
            var b=new Board(frame:.01f);b.Add<NormalTile>(0,0);
            if(yaw)b.Add<TurntableTile>(1,0);else b.Add<GoalTile>(1,0);
            b.Ready();TestHost.DeferNestedHandoff=true;Check(b.Player.TryMove(R),"handoff launch");
            int requiredHandoffs=yaw?2:1,frames=0;
            while(TestHost.DeferredHandoffs<requiredHandoffs){if(frames++>100)throw new Exception("missing deliberate dispatcher seam");TestHost.Tick();}
            Check(b.Player.IsResolvingTurn&&!b.Manager.IsLevelComplete&&b.Player.UndoDepth==0,"missed pre-parent dispatch");
            void Stop(bool stop)
            {
                if(foreground){AppEvent(b.Player,"OnApplicationFocus",!stop);AppEvent(b.Manager,"OnApplicationFocus",!stop);}
                else{if(stop)b.Player.CancelBufferedInput();Time.timeScale=stop?0:1;}
            }
            Stop(true);TickFor(.31f);Check(b.Player.IsResolvingTurn&&!b.Manager.IsLevelComplete&&b.Player.UndoDepth==0,
                "parent evaluated/wrote a completed nested animation behind the menu/background");
            Stop(false);b.Drain();Eq(b.Player.UndoDepth,1,"delayed handoff failed to commit once");Eq(b.Manager.IsLevelComplete,!yaw,"delayed goal/yaw result");
        }
    }
}

// Optional, licensed Editor batch gate. Queue low-level events on a virtual Unity Input System
// device and let the ordinary PlayerLoop, UI, rig and controller process every action.
// This is not a hardware or platform build test. Does not run in an interactive editor.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using CubeShift.Core;
using CubeShift.Cameras;
using UnityEngine.EventSystems;
using CubeShift.Player;
using CubeShift.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using InputKey=UnityEngine.InputSystem.Key;
#endif
using Object = UnityEngine.Object;

namespace CubeShift.EditorTools
{
    [InitializeOnLoad]
    public static class CampaignPadQA
    {
        private const string Key="CubeShift.VirtualPadQA.";
#if ENABLE_INPUT_SYSTEM
        private static readonly Stack<IEnumerator> stack=new Stack<IEnumerator>();
        private static Gamepad pad;
        private static Keyboard peekKeyboard;
        private static PlayerCubeController actor;
        private static LevelManager manager;
        private static double deadline;
        private static int frame=-1;
        private static string phase="boot", engineError;
        static CampaignPadQA()
        {
            EditorApplication.update+=Tick;
            Application.logMessageReceived+=(msg,trace,type)=>{
                if(SessionState.GetBool(Key+"active",false) && engineError==null &&
                   (type==LogType.Error||type==LogType.Assert||type==LogType.Exception))
                    engineError=msg+"\n"+trace;
            };
        }
#endif
        public static void Run()
        {
            if(!Application.isBatchMode){Debug.LogWarning("[CampaignPadQA] Batch mode only. No input device or save was touched.");return;}
#if ENABLE_INPUT_SYSTEM
            try
            {
                Require(!Environment.GetCommandLineArgs().Contains("-quit"),"omit -quit: the async test exits explicitly");
                Require(!EditorApplication.isPlayingOrWillChangePlaymode,"start in Edit Mode");
                Require(Gamepad.all.Count==0,"unplug physical application gamepads; this gate tests only its own virtual device");
                var menu=AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/Scenes/MainMenu.unity");
                Require(menu!=null,"missing real MainMenu scene");
                SessionState.SetString(Key+"oldScene",AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene));
                SessionState.SetBool(Key+"active",true);SessionState.SetBool(Key+"entered",false);
                SessionState.SetFloat(Key+"bootDeadline",(float)EditorApplication.timeSinceStartup+200f);
                EditorSceneManager.playModeStartScene=menu;
                EditorApplication.isPlaying=true;
            }
            catch(Exception ex){Finish(false,ex.ToString());}
#else
            Debug.LogError("[CampaignPadQA] Input System is disabled; no input test ran.");EditorApplication.Exit(1);
#endif
        }

#if ENABLE_INPUT_SYSTEM
        private static void Tick()
        {
            if(!SessionState.GetBool(Key+"active",false))return;
            try
            {
                if(engineError!=null)throw new Exception("engine log: "+engineError);
                if(!EditorApplication.isPlaying)
                {
                    Require(!SessionState.GetBool(Key+"entered",false),"unexpected Play Mode exit");
                    Require(EditorApplication.timeSinceStartup<SessionState.GetFloat(Key+"bootDeadline",0),"Play Mode startup timed out");
                    return;
                }
                if(!SessionState.GetBool(Key+"entered",false))
                {
                    SessionState.SetBool(Key+"entered",true);deadline=EditorApplication.timeSinceStartup+140;
                    stack.Clear();stack.Push(Sequence());
                }
                Require(EditorApplication.timeSinceStartup<deadline,"PlayerLoop timed out");
                if(Time.frameCount==frame)return;
                frame=Time.frameCount;
                // Unlike a direct method call, an event queued at frame N is consumed by the
                // project's configured Input System update, then by the ordinary MonoBehaviours.
                while(stack.Count>0)
                {
                    var it=stack.Peek();
                    if(!it.MoveNext()){stack.Pop();continue;}
                    if(it.Current is IEnumerator child){stack.Push(child);continue;}
                    return;
                }
                Finish(true,"D-pad vs stick, LB Undo, Start pause/resume, held input across falls and scene restart, Tab/RB survey ownership and interruptions where viewport available, hot swap, winning latch.");
            }
            catch(Exception ex){Finish(false,ex.ToString());}
        }
        private static void Require(bool ok,string what){if(!ok)throw new InvalidOperationException(what);}
        private static IEnumerator Frames(int count)
        {
            int at=Time.frameCount;do{yield return null;}while(Time.frameCount-at<count);
        }
        private static IEnumerator Until(Func<bool> condition,string what)
        {
            phase=what;
            double until=EditorApplication.timeSinceStartup+14;
            while(!condition()){Require(EditorApplication.timeSinceStartup<until,"timed out: "+what);yield return null;}
        }
        private static GamepadState Button(GamepadButton button)=>new GamepadState().WithButton(button);
        private static GamepadState Stick(float x,float y)=>new GamepadState{leftStick=new Vector2(x,y)};
        private static void Send(GamepadState state)
        {
            Require(pad!=null&&pad.added,"QA virtual pad not added");
            InputSystem.QueueStateEvent(pad,state);
        }
        private static void Attach()
        {
            Require(Gamepad.all.Count==0,"another gamepad is present");
            pad=InputSystem.AddDevice<Gamepad>();Send(default);
        }
        private static void Detach()
        {
            if(pad!=null&&pad.added)InputSystem.RemoveDevice(pad);
            pad=null;
        }
        private static bool BindStage()
        {
            if(SceneManager.GetActiveScene().name!="Level_01")return false;
            manager=LevelManager.Instance;
            actor=Object.FindAnyObjectByType<PlayerCubeController>();
            if(manager==null||manager.ActiveLevel==null||actor==null||actor.CurrentTile==null||!actor.CanReceiveInput)return false;
            var rig=Object.FindAnyObjectByType<CampaignGamepadInput>();
            Require(rig!=null&&rig.isActiveAndEnabled&&rig.gameObject.scene==actor.gameObject.scene,"active stage is missing the gamepad binding");
            var p=new SerializedObject(rig).FindProperty("player");
            Require(p!=null&&p.objectReferenceValue==actor,"real rig references a different player");
            return true;
        }
        private static void At(Vector2Int cell,int moves)
        {
            Require(actor!=null&&!actor.IsResolvingTurn&&!actor.IsFalling&&actor.CurrentCell==cell&&manager.MoveCount==moves,
                "expected "+cell+" at move "+moves+"; observed "+(actor==null?"no player":actor.CurrentCell+" at "+manager.MoveCount));
        }
        private static IEnumerator Remain(Vector2Int cell,int moves,int rewind,float seconds,string what)
        {
            phase=what;
            double until=Time.realtimeSinceStartupAsDouble+seconds;
            do{
                At(cell,moves);Require(actor.RewindSerial==rewind,"unexpected extra rewind");
                yield return null;
            }while(Time.realtimeSinceStartupAsDouble<until);
        }
        private static IEnumerator Pulse(GamepadState state,Vector2Int target,int moves)
        {
            Send(default);yield return Frames(3);
            Send(state);yield return Until(()=>manager.MoveCount==moves,"waiting for input at "+target);
            Send(default);yield return Until(()=>!actor.IsResolvingTurn&&!actor.IsFalling,"settling at "+target);
            At(target,moves);
        }
        // Optional high-frame-rate gate. Both presses AND releases go through the actual
        // Input System update. It neither advances time by hand nor calls movement APIs.
        private static IEnumerator LatePadPair()
        {
            bool firstSent=false,firstReleased=false,queued=false,secondReleased=false;
            int releasedFrame=-1;float x0=actor.transform.position.x;
            void BeforeInput()
            {
                if(InputState.currentUpdateType!=InputUpdateType.Dynamic||pad==null||!pad.added||actor==null||manager==null)return;
                if(!firstSent){Send(Button(GamepadButton.DpadRight));firstSent=true;return;}
                if(!firstReleased&&manager.MoveCount==1)
                {Send(default);firstReleased=true;releasedFrame=Time.frameCount;return;}
                if(!queued&&firstReleased&&Time.frameCount>releasedFrame&&manager.MoveCount==1&&actor.IsResolvingTurn)
                {
                    // Normal first tile on Level_01. The observed cube, NOT a hidden
                    // remaining-time variable, chooses a late point in this ordinary roll.
                    float x=actor.transform.position.x-x0;
                    if(x>=.82f&&x<.985f){Send(Button(GamepadButton.DpadRight));queued=true;}
                    return;
                }
                if(queued&&!secondReleased){Send(default);secondReleased=true;}
            }
            phase="two independent native pad taps, the second during a late ordinary roll";
            Send(default);yield return Frames(4);double timeout=EditorApplication.timeSinceStartup+8;
            InputSystem.onBeforeUpdate+=BeforeInput;
            try
            {
                while(!secondReleased||manager.MoveCount<2||actor.IsResolvingTurn)
                {
                    Require(EditorApplication.timeSinceStartup<timeout,"late virtual-pad pair did not settle; regular-rate native updates required");
                    if(firstReleased&&!actor.IsResolvingTurn&&manager.MoveCount==1)
                        throw new InvalidOperationException(queued?"tap issued before settle but second input lost":"native cadence missed the final-80ms aim; rerun with >=60 fps");
                    yield return null;
                }
            }
            finally{InputSystem.onBeforeUpdate-=BeforeInput;Send(default);}
            At(new Vector2Int(2,0),2);Require(actor.UndoDepth==2,"buffered native pad turn did not get its own history boundary");
            for(int remaining=1;remaining>=0;remaining--)
            {
                Send(default);yield return Frames(3);Send(Button(GamepadButton.LeftShoulder));
                int target=remaining;yield return Until(()=>manager.MoveCount==target,"rewinding each buffered input independently");
                Send(default);At(new Vector2Int(target,0),target);yield return Frames(2);
            }
        }
        private static void SendKeys(params InputKey[] keys)
        {
            Require(peekKeyboard!=null&&peekKeyboard.added,"virtual peek keyboard missing");
            InputSystem.QueueStateEvent(peekKeyboard,new KeyboardState(keys));
        }
        private static void RemovePeekKeyboard()
        {
            if(peekKeyboard!=null&&peekKeyboard.added)InputSystem.RemoveDevice(peekKeyboard);
            peekKeyboard=null;
        }
        private static IEnumerator PeekControls()
        {
            var camera=Camera.main;
            if(camera==null || camera.pixelWidth<32 || camera.pixelHeight<32)
            {
                if(Environment.GetCommandLineArgs().Contains("-cubeQAStrictInput"))
                    throw new InvalidOperationException("strict virtual input requires a meaningful camera viewport");
                Debug.Log("[CampaignPadQA] Survey input rehearsal skipped: no meaningful camera pixel viewport.");
                yield break;
            }
            var spawn=new Vector2Int(0,0);
            float originalScale=Time.timeScale;
            var cameraPos=camera.transform.position;var cameraRot=camera.transform.rotation;float cameraSize=camera.orthographicSize;
            peekKeyboard=InputSystem.AddDevice<Keyboard>();SendKeys();Send(default);yield return Frames(5);
            bool Peeking()=>GameplayPauseMenu.IsPaused&&CameraFollow.IsSurveying&&CameraFollow.SurveyIsPlan&&Time.timeScale==0;
            bool Playing()=>!GameplayPauseMenu.IsPaused&&!CameraFollow.IsSurveying&&Time.timeScale>0;
            bool Sticky()=>GameplayPauseMenu.IsPaused&&!CameraFollow.IsSurveying&&Time.timeScale==0;
            try
            {
                Send(Button(GamepadButton.RightShoulder).WithButton(GamepadButton.DpadRight));
                yield return Until(Peeking,"RB hold owns a direct top-down survey before simultaneous movement");
                Require(Vector3.Dot(camera.transform.right,Vector3.right)>.999f &&
                    Vector3.Dot(camera.transform.up,Vector3.forward)>.999f,
                    "Held board peek must have +X right and +Z up so buried signs can be read.");
                At(spawn,0);Require(manager.ElapsedSeconds==0&&!manager.HasStartedTimer,"holding survey started a fresh clock");
                Send(Button(GamepadButton.DpadRight));
                yield return Until(Playing,"only the owned RB release exits direct survey");
                Require(Time.timeScale==originalScale && Vector3.Distance(camera.transform.position,cameraPos)<.01f &&
                    Quaternion.Angle(camera.transform.rotation,cameraRot)<.1f && Mathf.Abs(camera.orthographicSize-cameraSize)<.01f,
                    "RB release did not restore the ordinary play camera and clock rate");
                yield return Remain(spawn,0,actor.RewindSerial,.35f,"directions held across a complete RB peek");
                Send(default);yield return Frames(4);

                SendKeys(InputKey.Tab,InputKey.D);yield return Until(Peeking,"physical Tab edge owns a keyboard top-down survey");
                Send(Button(GamepadButton.RightShoulder));yield return Frames(3);
                SendKeys(InputKey.D);yield return Until(Playing,"Tab release still owns exit with foreign RB held");
                yield return Remain(spawn,0,actor.RewindSerial,.35f,"foreign held RB and D cannot reopen or move");
                SendKeys();Send(default);yield return Frames(4);

                Send(Button(GamepadButton.RightShoulder));yield return Until(Peeking,"new RB hold after both sources neutral");
                Send(Button(GamepadButton.RightShoulder).WithButton(GamepadButton.Start));
                yield return Until(Sticky,"Start promotes peek to persistent pause");
                // Promoting the temporary plan peek must not change the sticky Survey's ordinary
                // isometric starting projection or its explicit two-way toggle.
                var overlay=Object.FindAnyObjectByType<GameplayPauseMenu>();
                var surveyButton=overlay.GetComponentsInChildren<UnityEngine.UI.Button>(false).Single(v=>v.name=="Survey");
                surveyButton.onClick.Invoke();
                Require(CameraFollow.IsSurveying&&!CameraFollow.SurveyIsPlan,"Held peek leaked a plan choice into the sticky survey.");
                var projection=overlay.GetComponentsInChildren<UnityEngine.UI.Button>(false).Single(v=>v.name=="Survey projection");
                projection.onClick.Invoke();Require(CameraFollow.SurveyIsPlan,"Sticky explicit plan choice broke after quick peek.");
                projection.onClick.Invoke();Require(!CameraFollow.SurveyIsPlan,"Sticky explicit isometric choice broke after quick peek.");
                var leave=overlay.GetComponentsInChildren<UnityEngine.UI.Button>(false).Single(v=>v.name=="Leave survey");
                leave.onClick.Invoke();Require(Sticky(),"Leaving sticky survey did not return to the promoted pause.");
                Send(default);yield return Frames(4);Require(Sticky(),"old RB release dismissed a different overlay");
                var focused=EventSystem.current.currentSelectedGameObject;
                SendKeys(InputKey.Tab);yield return Frames(3);
                Require(Sticky()&&EventSystem.current.currentSelectedGameObject!=focused,"Tab lost normal focus navigation inside sticky pause");
                SendKeys();yield return Frames(3);
                Send(Button(GamepadButton.Start));yield return Until(Playing,"resume promoted sticky pause");
                Send(default);yield return Frames(4);

                Send(Button(GamepadButton.Start).WithButton(GamepadButton.RightShoulder));
                yield return Until(Sticky,"Start wins simultaneous fresh RB edge");
                Send(default);yield return Frames(4);Require(Sticky(),"releasing competing RB did not preserve pause");
                Send(Button(GamepadButton.Start));yield return Until(Playing,"resume simultaneous-edge modal");
                Send(default);yield return Frames(4);

                // Use real lifecycle handlers on the held overlay; never resume automatically on foreground.
                foreach(bool suspend in new[]{false,true})
                {
                    Send(Button(GamepadButton.RightShoulder));yield return Until(Peeking,"peek before app interruption");
                    Object.FindAnyObjectByType<GameplayPauseMenu>().RehearsePeekInterruptionForQA(suspend);
                    EventSystem.current.GetComponent<InterfaceInputGuard>().RehearseInterruptionForQA(suspend);
                    yield return Until(Sticky,"focus loss or OS suspension promotes a held peek");
                    Send(default);yield return Frames(4);Require(Sticky(),"foreground resumed without a fresh action");
                    Send(Button(GamepadButton.Start));yield return Until(Playing,"explicit foreground resume");
                    Send(default);yield return Frames(4);
                }

                // Slow this one real physical roll so the injected fresh RB sample cannot race past its animation.
                Time.timeScale=Mathf.Min(originalScale,.25f);
                float slowScale=Time.timeScale;
                Send(Button(GamepadButton.DpadRight));
                yield return Until(()=>manager.MoveCount==1&&actor.IsResolvingTurn,"real in-flight first roll before survey");
                Send(Button(GamepadButton.DpadRight).WithButton(GamepadButton.RightShoulder));
                yield return Until(Peeking,"fresh RB freezes an in-flight transaction");
                Require(actor.IsResolvingTurn,"native cadence missed the slowed in-flight turn");
                var midPos=actor.transform.position;var midRot=actor.transform.rotation;float timer=manager.ElapsedSeconds;
                yield return Frames(6);
                Require(actor.IsResolvingTurn&&manager.MoveCount==1&&Vector3.Distance(actor.transform.position,midPos)<.0001f &&
                    Quaternion.Angle(actor.transform.rotation,midRot)<.01f&&Mathf.Abs(manager.ElapsedSeconds-timer)<.001f,
                    "peek advanced an in-flight cube pose, history or attempt time");
                Send(Button(GamepadButton.DpadRight));yield return Until(Playing,"resume only the accepted in-flight roll");
                Require(Time.timeScale==slowScale,"peek lost the previous non-default time scale");
                Time.timeScale=originalScale;
                yield return Until(()=>actor.CanReceiveInput&&!actor.IsResolvingTurn,"in-flight move settles without extra buffered/held turn");
                yield return Remain(new Vector2Int(1,0),1,actor.RewindSerial,.35f,"no second direction on released mid-roll peek");

                // Replace the real scene while owning a held peek. A stale RB cannot open in the new rig.
                Send(default);yield return Frames(4);Send(Button(GamepadButton.RightShoulder));
                yield return Until(Peeking,"survey before scene turnover");
                var before=actor;SceneManager.LoadScene("Level_01");yield return Frames(3);
                yield return Until(()=>BindStage()&&actor!=before&&Playing(),"scene reload releases previous camera and clock");
                yield return Remain(spawn,0,actor.RewindSerial,.35f,"held RB is stale in the new scene");
                Require(!manager.HasStartedTimer&&manager.ElapsedSeconds==0,"stale peek activated fresh attempt timer");
                Send(default);SendKeys();yield return Frames(5);
            }
            finally{if(peekKeyboard!=null)RemovePeekKeyboard();Send(default);}
            Debug.Log("[CampaignPadQA] Native hold-survey, ownership and resume passed.");
        }
        private static IEnumerator Sequence()
        {
            yield return Until(()=>SceneManager.GetActiveScene().name=="MainMenu","booting MainMenu");
            ProgressManager.BeginTemporarySession();
            yield return Frames(2);
            SceneManager.LoadScene("Level_01");yield return Frames(2);yield return Until(BindStage,"binding authored Level_01 rig");
            var start=new Vector2Int(0,0);At(start,0);
            int firstSerial=actor.RewindSerial;var firstFaces=actor.FaceTracker.CaptureOrientation();
            var position=actor.transform.position;var rotation=actor.transform.rotation;
            yield return Remain(start,0,firstSerial,.15f,"no device attached");
            Require(!manager.HasStartedTimer&&manager.ElapsedSeconds==0,"loading/reading started the attempt clock");
            Attach();yield return Frames(5);
            yield return PeekControls();
            // The optional survey rehearsal can reload the rig after its real mid-turn test.
            firstSerial=actor.RewindSerial;firstFaces=actor.FaceTracker.CaptureOrientation();
            position=actor.transform.position;rotation=actor.transform.rotation;
            At(start,0);
            yield return Pulse(Stick(0f,-1f).WithButton(GamepadButton.DpadRight),new Vector2Int(1,0),1);
            Require(actor.BottomFace==CubeFace.Yellow&&actor.CanUndo,"the first D-pad roll did not rotate the expected face");
            float activeAfterStep=manager.ElapsedSeconds;
            Require(manager.HasStartedTimer&&activeAfterStep>0,"accepted first gamepad roll did not start active timing");
            Send(Button(GamepadButton.LeftShoulder).WithButton(GamepadButton.DpadRight));
            yield return Until(()=>actor.RewindSerial==firstSerial+1,"shoulder Undo");
            At(start,0);Require(actor.FaceTracker.CaptureOrientation().Equals(firstFaces)&&Vector3.Distance(actor.transform.position,position)<.002f&&
                Quaternion.Angle(actor.transform.rotation,rotation)<.15f,"LB failed to restore the full cube pose");
            Require(manager.ElapsedSeconds>=activeAfterStep,"LB to spawn rewound active time");
            Send(Button(GamepadButton.DpadRight));yield return Remain(start,0,firstSerial+1,.65f,"direction held across Undo");

            Send(default);yield return Frames(4);
            Send(Stick(.96f,0).WithButton(GamepadButton.Start));
            yield return Until(()=>GameplayPauseMenu.IsPaused&&Time.timeScale==0,"Start opens actual pause overlay");At(start,0);
            float pausedAt=manager.ElapsedSeconds;
            Send(Stick(.96f,0));yield return Frames(5); // release Start, but not the movement stick
            Require(Mathf.Abs(manager.ElapsedSeconds-pausedAt)<.001f,"pause overlay advanced attempt time");
            Send(Stick(.96f,0).WithButton(GamepadButton.Start));
            yield return Until(()=>!GameplayPauseMenu.IsPaused&&Time.timeScale>0,"Start closes actual pause overlay");
            Send(Stick(.96f,0));yield return Remain(start,0,firstSerial+1,.65f,"stick held through pause/resume");

            Send(default);yield return Frames(3);
            Send(Button(GamepadButton.DpadLeft));
            yield return Until(()=>actor.IsFalling,"pad input entered a real fall");
            yield return Until(()=>!actor.IsResolvingTurn&&actor.RewindSerial==firstSerial+2,"fall rolled back to the original turn");
            yield return Remain(start,0,firstSerial+2,.65f,"left held after a fall");
            // Keep the real device held while the scene and its actor are replaced.
            var previous=actor;manager.RestartLevel();yield return Frames(2);
            yield return Until(()=>BindStage()&&actor!=previous,"rebinding the restarted gameplay rig");
            yield return Remain(start,0,actor.RewindSerial,.65f,"left held across scene reload");
            Require(!manager.HasStartedTimer&&manager.ElapsedSeconds==0,"restart or stale held direction started the fresh clock");

            // Unity genuinely stops coroutines on SetActive(false). A returning actor
            // must cancel its pending transaction rather than remaining mid-roll forever.
            Send(default);yield return Frames(4);int beforeDisable=actor.RewindSerial;
            Send(Button(GamepadButton.DpadRight));yield return Until(()=>manager.MoveCount==1&&actor.IsResolvingTurn,"in-flight real pad roll");
            Send(default);actor.gameObject.SetActive(false);yield return Frames(4);actor.gameObject.SetActive(true);
            yield return Until(()=>actor.CanReceiveInput&&!actor.IsResolvingTurn,"previous stable boundary after root re-enable");
            At(start,0);Require(!actor.CanUndo&&actor.RewindSerial==beforeDisable+1&&manager.HasStartedTimer,
                "re-enabled actor did not roll back only the pending turn");yield return Frames(4);
            if(Environment.GetCommandLineArgs().Contains("-cubeQAPadWindow")) {
                yield return LatePadPair();
                Debug.Log("[CampaignPadQA] Native late input pair and independent Undo passed.");
            }
            yield return Pulse(Stick(.98f,.14f),new Vector2Int(1,0),1);
            Detach();yield return Remain(new Vector2Int(1,0),1,actor.RewindSerial,.45f,"gamepad detached in play");
            Attach();yield return Frames(5);
            yield return Pulse(Button(GamepadButton.DpadRight),new Vector2Int(2,0),2);
            yield return Pulse(Stick(.15f,1),new Vector2Int(2,1),3);
            yield return Pulse(Button(GamepadButton.DpadUp),new Vector2Int(2,2),4);
            Require(manager.IsLevelComplete&&!actor.CanUndo&&ProgressManager.IsCompleted(1),"pad inputs did not commit the actual result");
            float frozen=manager.ElapsedSeconds;Require(frozen>0&&Mathf.Abs(frozen-ProgressManager.GetBestTime(1))<.001f,"result did not store active time");
            Require(PersonalRouteNotebook.TryRead(manager.ActiveLevel,out var route)&&route.Count==4&&
                route.GetDirection(1)=='R'&&route.GetDirection(2)=='R'&&route.GetDirection(3)=='U'&&route.GetDirection(4)=='U',
                "the actual virtual gamepad run did not save its earned four-input route");
            Send(Button(GamepadButton.LeftShoulder).WithButton(GamepadButton.RightShoulder).WithButton(GamepadButton.DpadLeft));
            yield return Remain(new Vector2Int(2,2),4,actor.RewindSerial,.5f,"result ignores gameplay LB, RB peek and D-pad");
            Require(!CameraFollow.IsSurveying&&!GameplayPauseMenu.IsPaused,"held RB opened a survey behind the result");
            Require(manager.IsLevelComplete&&ProgressManager.GetBestMoves(1)==4,"wrong saved result in private QA session");
            Require(manager.ElapsedSeconds==frozen,"attempt clock ran behind the result panel");
        }
        private static void Finish(bool ok,string description)
        {
            bool started=SessionState.GetBool(Key+"active",false);
            SessionState.SetBool(Key+"active",false);
            RemovePeekKeyboard();Detach();
            if(started)
            {
                string old=SessionState.GetString(Key+"oldScene","");
                EditorSceneManager.playModeStartScene=string.IsNullOrEmpty(old)?null:AssetDatabase.LoadAssetAtPath<SceneAsset>(old);
            }
            string msg="[CampaignPadQA] "+(ok?"PASS":"FAIL")+" ["+phase+"]: "+description;
            if(ok)Debug.Log(msg);else Debug.LogError(msg);
            EditorApplication.Exit(ok?0:1);
        }
#endif
    }
}

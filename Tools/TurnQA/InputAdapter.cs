// Stub only device samples and UI raycast *hits*. The source-linked PlayerInputHandler makes every decision.
using System;
using System.Collections.Generic;
using System.Reflection;
using CubeShift.Core;
using CubeShift.Player;
using CubeShift.Tiles;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace UnityEngine.InputSystem
{
    public sealed class ButtonState {public bool isPressed,wasPressedThisFrame;}
    public sealed class Sample<T> {public T Value;public T ReadValue()=>Value;}
    public sealed class Gamepad {public static Gamepad current;public bool enabled=true;public readonly Sample<Vector2> dpad=new(),leftStick=new();public readonly ButtonState leftShoulder=new();}
    public sealed class Keyboard
    {
        public static Keyboard current;public bool enabled=true;
        public readonly ButtonState wKey=new(),aKey=new(),sKey=new(),dKey=new(),upArrowKey=new(),leftArrowKey=new(),downArrowKey=new(),rightArrowKey=new(),zKey=new(),backspaceKey=new();
        public void EndFrame(){foreach(var c in new[]{wKey,aKey,sKey,dKey,upArrowKey,leftArrowKey,downArrowKey,rightArrowKey,zKey,backspaceKey})c.wasPressedThisFrame=false;}
    }
    public enum TouchPhase {None,Began,Moved,Ended,Canceled}
    public sealed class TouchState { public readonly ButtonState press=new();public readonly Sample<TouchPhase> phase=new();public readonly Sample<Vector2> position=new();}
    public sealed class Touchscreen {public static Touchscreen current;public readonly TouchState[] touches={new(),new()};public TouchState primaryTouch=>touches[0];}
    public sealed class Mouse {public static Mouse current;public readonly ButtonState leftButton=new();public readonly Sample<Vector2> position=new();}
}
namespace UnityEngine.EventSystems
{
    public class PointerEventData {public Vector2 position;public PointerEventData(EventSystem _){}public void Reset(){}}
    public class BaseRaycaster {}
    public readonly struct RaycastResult {public readonly BaseRaycaster module;public RaycastResult(BaseRaycaster m){module=m;}}
    public class EventSystem
    {
        public static EventSystem current;public Func<Vector2,BaseRaycaster> TestHit;
        public void RaycastAll(PointerEventData data,List<RaycastResult> hits){var target=TestHit?.Invoke(data.position);if(target!=null)hits.Add(new RaycastResult(target));}
    }
}
namespace UnityEngine.UI {public class GraphicRaycaster:UnityEngine.EventSystems.BaseRaycaster {}}

internal partial class Program
{
    private static void ProjectedTouchEvents()
    {
        foreach(string mode in new[]{"default","project","reverse","behind","disabled-camera","instant-menu","second-on-release"})
        {
            var b=new Board(frame:.02f);b.Add<NormalTile>(0,0);b.Add<NormalTile>(1,0);b.Add<NormalTile>(0,1);b.Add<NormalTile>(0,-1);b.Ready();
            var h=b.Player.gameObject.AddComponent<PlayerInputHandler>();TestHost.Lifecycle(h,"Awake");TestHost.Lifecycle(h,"OnEnable");
            var touch=Touchscreen.current=new Touchscreen();var cam=Camera.main=new GameObject("Synthetic projection").AddComponent<Camera>();
            cam.Project=p=>new Vector3(240+(mode=="reverse"?-1:1)*72*p.z,320+72*p.x,mode=="behind"?-1:5);
            cam.enabled=mode!="disabled-camera";Screen.dpi=240;
            if(mode!="default")GridSwipeMapping.FollowGrid=true;
            void Sample(bool down,float x,bool secondary=false)
            {
                touch.primaryTouch.position.Value=new Vector2(x,140);touch.primaryTouch.press.isPressed=down;
                touch.primaryTouch.phase.Value=down?UnityEngine.InputSystem.TouchPhase.Moved:UnityEngine.InputSystem.TouchPhase.Ended;
                touch.touches[1].press.isPressed=secondary;TestHost.Lifecycle(h,"Update");TestHost.Tick();
            }
            Sample(false,100);Sample(true,100);Sample(true,156);
            if(mode=="instant-menu"){b.Player.CancelBufferedInput();Time.timeScale=0;Time.timeScale=1;}
            Sample(false,220,mode=="second-on-release");Sample(false,220);b.Drain();
            bool blocked=mode=="instant-menu"||mode=="second-on-release";Vector2Int cell=blocked?Vector2Int.zero:
                mode=="reverse"?D:mode=="project"?U:R;
            Eq(b.Player.CurrentCell,cell,"actual pointer lifecycle using "+mode);Eq(b.Manager.MoveCount,blocked?0:1,"swipe counted for "+mode);
            if(blocked)Check(!b.Manager.HasStartedTimer,"canceled swipe started timer");
        }
    }
    private static void InputAdapter()
    {
        var b=new Board();b.Add<NormalTile>(0,0);b.Add<NormalTile>(1,0);b.Add<NormalTile>(0,1);b.Ready();
        var h=b.Player.gameObject.AddComponent<PlayerInputHandler>();TestHost.Lifecycle(h,"Awake");TestHost.Lifecycle(h,"OnEnable");
        var k=Keyboard.current=new Keyboard();var s=Touchscreen.current=new Touchscreen();
        EventSystem.current=new EventSystem{TestHit=p=>p.x<100?new UnityEngine.UI.GraphicRaycaster():null};
        void Frame(){TestHost.Lifecycle(h,"Update");TestHost.Tick();k.EndFrame();}
        void Background(string msg,bool value)=>typeof(PlayerInputHandler).GetMethod(msg,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(h,new object[]{value});
        void Touch(bool down,float x,float y=130f,bool cancel=false,bool second=false)
        {
            s.primaryTouch.press.isPressed=down;s.primaryTouch.position.Value=new Vector2(x,y);
            s.primaryTouch.phase.Value=cancel?TouchPhase.Canceled:down?TouchPhase.Moved:TouchPhase.Ended;
            s.touches[1].press.isPressed=second;Frame();
        }
        void Still(string context)=>Check(!b.Player.IsResolvingTurn&&b.Manager.MoveCount==0&&b.Player.CurrentCell==Vector2Int.zero,context);
        Frame();
        Touch(true,25);Touch(true,170);Touch(false,175);Still("began on UI, released over board");
        Touch(true,150);Touch(false,162);Still("short tap became a move");
        Touch(true,150);Touch(true,255);Touch(false,255,cancel:true);Still("canceled finger became a move");
        Touch(true,150);Touch(true,240,second:true);Touch(true,270);Touch(false,270);Still("multi-finger gesture became a roll");
        Touch(true,150);
        Background("OnApplicationFocus",false);Touch(false,290);Still("gesture survived focus loss");
        k.dKey.isPressed=k.dKey.wasPressedThisFrame=true;Frame();Frame();Still("background keyboard generated movement");
        Background("OnApplicationPause",true);Background("OnApplicationFocus",true);
        Touch(true,155);Touch(false,290);Still("focus alone resumed suspended input");Background("OnApplicationPause",false);
        Frame();Still("keyboard held across focus resumed movement");k.dKey.isPressed=false;Frame();
        Background("OnApplicationFocus",false);Touch(true,160);Background("OnApplicationFocus",true);Touch(true,245);Touch(false,285);
        Still("finger held across app switch was treated as a fresh swipe");Frame();
        Touch(true,150);Touchscreen.current=null;Frame();Still("disconnected touch fired on release");Touchscreen.current=s;s.primaryTouch.press.isPressed=false;Frame();
        Time.timeScale=0;Touch(true,150);Time.timeScale=1;Touch(false,285);Still("gesture from open overlay leaked on resume");
        // Actual single-finger release, not a simulated direction call.
        Touch(true,150);Touch(true,250);Touch(false,270);b.Drain();Eq(b.Player.CurrentCell,new Vector2Int(1,0),"swipe maps horizontally once");Eq(b.Manager.MoveCount,1,"one swipe counted twice");
        k.dKey.isPressed=true;k.zKey.wasPressedThisFrame=true;Frame();Still("Z did not undo");
        for(int i=0;i<25;i++)Frame();Still("held key replayed immediately after Z");k.dKey.isPressed=false;Frame();
        k.aKey.isPressed=k.aKey.wasPressedThisFrame=true;Frame();b.Drain();Still("void didn't rewind");
        for(int i=0;i<25;i++)Frame();Still("held key repeated same fall after rewind");k.aKey.isPressed=false;Frame();
        Touch(true,150);Check(b.Player.TryMove(R),"fixture keyboard-like move");Touch(true,220);b.Drain();Touch(false,280);
        Eq(b.Manager.MoveCount,1,"touch started before a roll became a second move");
        k.backspaceKey.wasPressedThisFrame=true;Frame();Still("Backspace recovery");Frame();
        // Physics raycast hits must not suppress a real board swipe. Desktop development mouse is separate.
        Touchscreen.current=null;var mouse=Mouse.current=new Mouse();EventSystem.current.TestHit=pos=>new BaseRaycaster();
        mouse.leftButton.isPressed=true;mouse.position.Value=new Vector2(14,220);Frame();
        mouse.position.Value=new Vector2(160,220);Frame();mouse.leftButton.isPressed=false;Frame();b.Drain();
        Eq(b.Player.CurrentCell,new Vector2Int(1,0),"development mouse drag over physical tile");
        Background("OnApplicationFocus",false);k.zKey.isPressed=k.zKey.wasPressedThisFrame=true;Frame();
        Background("OnApplicationFocus",true);k.zKey.wasPressedThisFrame=true;Frame();
        Eq(b.Manager.MoveCount,1,"held background Undo was consumed on refocus");
        k.zKey.isPressed=false;Frame();k.zKey.isPressed=k.zKey.wasPressedThisFrame=true;Frame();Still("fresh Undo after refocus didn't work");
    }
}

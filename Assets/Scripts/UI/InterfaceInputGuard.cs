using UnityEngine;
using UnityEngine.EventSystems;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace CubeShift.UI
{
    /// <summary>One focus epoch per active scene input system. A press that started before a suspend,
    /// app switch, overlay disable or scene transition cannot confirm an action after returning.</summary>
    [DefaultExecutionOrder(-1200),DisallowMultipleComponent,RequireComponent(typeof(EventSystem))]
    public sealed class InterfaceInputGuard : MonoBehaviour
    {
        private static InterfaceInputGuard live;
        internal static int Epoch {get;private set;}
        internal static bool Ready=>live==null || (live.focused && !live.suspended && !live.waiting);
        private EventSystem events;
        private bool focused=true,suspended,waiting,restoreNavigation;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetSession(){live=null;Epoch=0;}
        private void OnEnable()
        {
            live=this;events=GetComponent<EventSystem>();restoreNavigation=events.sendNavigationEvents;
            focused=Application.isFocused || Application.isBatchMode;suspended=false;
            Invalidate();Update();
        }
        private void OnDisable()
        {
            if(live==this){live=null;unchecked{Epoch++;}}
            if(events!=null)events.sendNavigationEvents=restoreNavigation;
        }
        private void Invalidate()
        {
            unchecked{Epoch++;}waiting=true;
            if(events!=null)events.sendNavigationEvents=false;
        }
        private void OnApplicationFocus(bool value){focused=value;if(!focused)Invalidate();}
        private void OnApplicationPause(bool value){suspended=value;if(suspended)Invalidate();}
        private void Update()
        {
            if(!waiting || !focused || suspended || InputsHeld())return;
            waiting=false;if(events!=null)events.sendNavigationEvents=restoreNavigation;
        }
        private static bool InputsHeld()
        {
#if ENABLE_INPUT_SYSTEM
            var m=Mouse.current;
            if(m!=null && (m.leftButton.isPressed || m.rightButton.isPressed || m.middleButton.isPressed))return true;
            var screen=Touchscreen.current;
            if(screen!=null)foreach(var t in screen.touches)if(t.press.isPressed)return true;
            var k=Keyboard.current;
            if(k!=null && (k.enterKey.isPressed || k.numpadEnterKey.isPressed || k.spaceKey.isPressed || k.tabKey.isPressed ||
                k.escapeKey.isPressed || k.pKey.isPressed || k.hKey.isPressed || k.wKey.isPressed || k.aKey.isPressed ||
                k.sKey.isPressed || k.dKey.isPressed || k.upArrowKey.isPressed || k.downArrowKey.isPressed ||
                k.leftArrowKey.isPressed || k.rightArrowKey.isPressed))return true;
            var pad=Gamepad.current;
            return pad!=null && (pad.buttonSouth.isPressed || pad.buttonEast.isPressed || pad.startButton.isPressed ||
                pad.leftShoulder.isPressed || pad.rightShoulder.isPressed || pad.dpad.ReadValue().sqrMagnitude>.15f ||
                pad.leftStick.ReadValue().sqrMagnitude>.24f || pad.rightStick.ReadValue().sqrMagnitude>.24f);
#else
            return Input.anyKey || Input.touchCount>0;
#endif
        }
#if UNITY_EDITOR
        // Used only in isolated batch replay with the actual scene's GuardedButton/PointerEventData.
        public void RehearseInterruptionForQA(bool suspend)
        {
            if(!Application.isBatchMode)throw new System.InvalidOperationException("Isolated batch session only.");
            if(suspend){OnApplicationPause(true);OnApplicationPause(false);}
            else {OnApplicationFocus(false);OnApplicationFocus(true);}
            Update();
        }
#endif
    }
}

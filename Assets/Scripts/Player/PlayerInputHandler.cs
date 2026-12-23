using System.Collections.Generic;
using CubeShift.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace CubeShift.Player
{
    /// <summary>Translates one keyboard or swipe gesture into a command; never moves behind UI.</summary>
    [RequireComponent(typeof(PlayerCubeController))]
    public sealed class PlayerInputHandler : MonoBehaviour
    {
        [SerializeField] private PlayerCubeController player;
        [SerializeField, Min(10f)] private float swipeThreshold = 55f;
        [SerializeField] private bool allowMouseSwipeInEditor = true;
        [SerializeField] private bool safeSwipeMoves;
        [SerializeField, Min(0.04f)] private float holdRepeatDelay = 0.10f;
        private readonly List<RaycastResult> uiHits = new List<RaycastResult>(8);
        private EventSystem lastEventSystem;
        private PointerEventData uiPointer;
        private Vector2 start, last;
        private bool tracking, eligible, trackedTouch, requireKeyRelease;
        private bool focused = true, suspended, requirePointerRelease, requireUndoRelease;
        private Vector2Int held;
        private float nextRepeat;
        private int seenRewind, seenInterruption;
#if ENABLE_INPUT_SYSTEM
        private Keyboard lastKeyboard;
#endif

        private void Awake()
        {
            if (player == null) player = GetComponent<PlayerCubeController>();
        }

        private void OnEnable() => RequireRelease();
        private void OnDisable() => RequireRelease();
        private void RequireRelease()
        {
            if (player) player.CancelBufferedInputFrom(this);
            tracking = eligible = trackedTouch = false;
            held = Vector2Int.zero;
            requireKeyRelease = requirePointerRelease = requireUndoRelease = true;
        }

        private void OnApplicationFocus(bool active)
        {
            focused = active;
            RequireRelease();
        }
        private void OnApplicationPause(bool paused) { suspended = paused; RequireRelease(); }

        private void Update()
        {
            if (player == null || !focused || suspended) return;
#if ENABLE_INPUT_SYSTEM
            var keyboard = Keyboard.current;
            if (keyboard != null && !keyboard.enabled) keyboard = null;
            if (lastKeyboard != keyboard)
            {
                player.CancelBufferedInputFrom(this);
                lastKeyboard = keyboard;
                requireKeyRelease = requireUndoRelease = true;
                held = Vector2Int.zero;
            }
#endif
            if (Time.timeScale <= 0f || player.IsFalling || seenRewind != player.RewindSerial ||
                seenInterruption != player.InputInterruptionSerial ||
                (player.Manager != null && player.Manager.IsTransitioning))
            {
                seenRewind = player.RewindSerial;
                seenInterruption = player.InputInterruptionSerial;
                RequireRelease();
                return;
            }

            if (requireUndoRelease)
            {
                if (!ReadUndo(false)) requireUndoRelease = false;
            }
            else if (ReadUndo(true) && (player.CanUndo || player.IsResolvingTurn))
            {
                player.UndoLastMove();
                RequireRelease();
                seenRewind = player.RewindSerial;
                return;
            }

            if (requirePointerRelease)
            {
                if (!PointerDown()) requirePointerRelease = false;
            }
            else if (ReadPointer(out Vector2Int swipe))
            {
                if (safeSwipeMoves) player.TrySafeMove(swipe);
                else player.TryMove(swipe);
                return;
            }

            Vector2Int newest = ReadKey(true);
            if (requireKeyRelease)
            {
                // A held key must not immediately repeat the same failed move after a rewind.
                if (ReadKey(false) != Vector2Int.zero) return;
                requireKeyRelease = false; held = Vector2Int.zero;
            }
            if (newest != Vector2Int.zero)
            {
                held = newest;
                nextRepeat = 0f;
                if (!player.CanReceiveInput && player.IsResolvingTurn)
                    player.TryQueueFreshMove(newest, this); // pressed edge; never the held repeat below
            }
            else if (held == Vector2Int.zero || !IsKeyHeld(held)) held = ReadKey(false);

            if (!player.CanReceiveInput || held == Vector2Int.zero || Time.unscaledTime < nextRepeat) return;
            if (player.TryMove(held))
            {
                eligible = false;
                nextRepeat = Time.unscaledTime + Mathf.Max(.04f, holdRepeatDelay);
            }
            else nextRepeat = Time.unscaledTime + .18f; // A held wall does not spam feedback.
        }

        private static bool ReadUndo(bool pressed)
        {
#if ENABLE_INPUT_SYSTEM
            var k = Keyboard.current;
            return k != null && k.enabled && (pressed ? k.zKey.wasPressedThisFrame || k.backspaceKey.wasPressedThisFrame :
                k.zKey.isPressed || k.backspaceKey.isPressed);
#elif ENABLE_LEGACY_INPUT_MANAGER
            return pressed ? Input.GetKeyDown(KeyCode.Z) || Input.GetKeyDown(KeyCode.Backspace) :
                Input.GetKey(KeyCode.Z) || Input.GetKey(KeyCode.Backspace);
#else
            return false;
#endif
        }

        private bool PointerDown()
        {
#if ENABLE_INPUT_SYSTEM
            var screen=Touchscreen.current;
            if(screen!=null)foreach(var touch in screen.touches)if(touch.press.isPressed)return true;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            return allowMouseSwipeInEditor && Mouse.current!=null && Mouse.current.leftButton.isPressed;
#else
            return false;
#endif
#elif ENABLE_LEGACY_INPUT_MANAGER
            return Input.touchCount>0 || (allowMouseSwipeInEditor && Input.GetMouseButton(0));
#else
            return false;
#endif
        }

        private static Vector2Int ReadKey(bool pressed)
        {
            if (Key(Vector2Int.up, pressed)) return Vector2Int.up;
            if (Key(Vector2Int.down, pressed)) return Vector2Int.down;
            if (Key(Vector2Int.left, pressed)) return Vector2Int.left;
            if (Key(Vector2Int.right, pressed)) return Vector2Int.right;
            return Vector2Int.zero;
        }

        private static bool IsKeyHeld(Vector2Int direction) => Key(direction, false);
        private static bool Key(Vector2Int dir, bool pressed)
        {
#if ENABLE_INPUT_SYSTEM
            var k = Keyboard.current;
            if (k == null || !k.enabled) return false;
            var a = dir == Vector2Int.up ? k.wKey : dir == Vector2Int.down ? k.sKey : dir == Vector2Int.left ? k.aKey : k.dKey;
            var b = dir == Vector2Int.up ? k.upArrowKey : dir == Vector2Int.down ? k.downArrowKey : dir == Vector2Int.left ? k.leftArrowKey : k.rightArrowKey;
            return pressed ? a.wasPressedThisFrame || b.wasPressedThisFrame : a.isPressed || b.isPressed;
#elif ENABLE_LEGACY_INPUT_MANAGER
            KeyCode a = dir == Vector2Int.up ? KeyCode.W : dir == Vector2Int.down ? KeyCode.S : dir == Vector2Int.left ? KeyCode.A : KeyCode.D;
            KeyCode b = dir == Vector2Int.up ? KeyCode.UpArrow : dir == Vector2Int.down ? KeyCode.DownArrow : dir == Vector2Int.left ? KeyCode.LeftArrow : KeyCode.RightArrow;
            return pressed ? Input.GetKeyDown(a) || Input.GetKeyDown(b) : Input.GetKey(a) || Input.GetKey(b);
#else
            return false;
#endif
        }

        private bool ReadPointer(out Vector2Int direction)
        {
            direction = Vector2Int.zero;
#if ENABLE_INPUT_SYSTEM
            var screen = Touchscreen.current;
            if (screen == null && trackedTouch)
            {
                trackedTouch = false;
                return Gesture(false, last, true, out direction);
            }
            if (screen != null && (screen.primaryTouch.press.isPressed || trackedTouch))
            {
                bool down = screen.primaryTouch.press.isPressed;
                int contacts=0;
                foreach(var contact in screen.touches)if(contact.press.isPressed)contacts++;
                bool canceled=screen.primaryTouch.phase.ReadValue()==UnityEngine.InputSystem.TouchPhase.Canceled ||
                    contacts>1 || (!down && contacts>0) || (tracking && !trackedTouch);
                Vector2 pos = screen.primaryTouch.position.ReadValue();
                trackedTouch = down;
                return Gesture(down,pos,canceled,out direction);
            }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            var mouse = Mouse.current;
            if (allowMouseSwipeInEditor && mouse != null)
                return Gesture(mouse.leftButton.isPressed, mouse.position.ReadValue(), false, out direction);
#endif
#elif ENABLE_LEGACY_INPUT_MANAGER
            if (Input.touchCount > 0)
            {
                Touch t = Input.GetTouch(0);
                bool down=t.phase!=TouchPhase.Canceled && t.phase!=TouchPhase.Ended;
                bool canceled=t.phase==TouchPhase.Canceled || Input.touchCount>1 || (tracking&&!trackedTouch);
                trackedTouch=down;
                return Gesture(down,t.position,canceled,out direction);
            }
            if (trackedTouch) { trackedTouch = false; return Gesture(false, last, true, out direction); }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (allowMouseSwipeInEditor)
                return Gesture(Input.GetMouseButton(0), Input.mousePosition, false, out direction);
#endif
#endif
            return false;
        }

        private bool Gesture(bool down, Vector2 position, bool canceled, out Vector2Int direction)
        {
            direction = Vector2Int.zero;
            if (down)
            {
                if (!tracking)
                {
                    tracking = true;
                    start = position;
                    eligible = player.CanReceiveInput && !IsOnInterface(position);
                }
                if (canceled || !player.CanReceiveInput) eligible = false;
                last = position;
                return false;
            }
            if (!tracking) return false;
            tracking = false;
            bool accepted = !canceled && eligible && player.CanReceiveInput;
            eligible = false;
            if (!accepted) return false;
            // Use the last touch sample when platforms clear the released primary position.
            Vector2 end = position == Vector2.zero && last != Vector2.zero ? last : position;
            float threshold = Mathf.Clamp(Mathf.Min(Screen.width, Screen.height) * .065f, 18f, Mathf.Max(18f, swipeThreshold));
            return GridSwipeMapping.TryFromSwipe(end-start,threshold,player.transform.position,out direction);
        }

#if UNITY_EDITOR
        /// <summary>Exercises the real release mapper and cancellation gate without dispatching a move.
        /// Only the isolated Editor batch harness may call this on a settled, untracked actor.</summary>
        public bool RehearseSwipeForQA(Vector2 from,Vector2 to,bool interrupted,out Vector2Int direction)
        {
            if(!Application.isBatchMode || player==null || !player.CanReceiveInput || tracking)
                throw new System.InvalidOperationException("Swipe QA requires a settled, isolated actor.");
            Vector2 savedStart=start,savedLast=last;bool savedEligible=eligible;
            try
            {
                Gesture(true,from,false,out _);
                if(interrupted)Gesture(true,(from+to)*.5f,true,out _);
                return Gesture(false,to,false,out direction);
            }
            finally{start=savedStart;last=savedLast;tracking=false;eligible=savedEligible;}
        }
#endif

        // IsPointerOverGameObject() in Update can refer to the preceding EventSystem tick
        // or a different touch ID. Query the actual press position once per gesture instead.
        private bool IsOnInterface(Vector2 position)
        {
            EventSystem es = EventSystem.current;
            if (es == null) return false;
            if (es != lastEventSystem) { lastEventSystem = es; uiPointer = new PointerEventData(es); }
            uiPointer.Reset(); uiPointer.position = position;
            uiHits.Clear(); es.RaycastAll(uiPointer, uiHits);
            foreach (RaycastResult hit in uiHits) if (hit.module is GraphicRaycaster) return true;
            return false;
        }
    }
}

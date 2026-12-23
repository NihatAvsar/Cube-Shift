using TMPro;
using CubeShift.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
#endif

namespace CubeShift.UI
{
    internal static class InterfaceKit
    {
        internal static RectTransform Node(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go.GetComponent<RectTransform>();
        }
        internal static RectTransform Place(RectTransform rect, float x, float y, float w, float h)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(w, h);
            return rect;
        }
        internal static void Pin(RectTransform rect, Vector2 anchor, Vector2 pivot, float x, float y, float w, float h)
        {
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = pivot;
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(w, h);
        }
        internal static void Stretch(RectTransform r)
        {
            r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
            r.offsetMin = r.offsetMax = Vector2.zero;
        }
        internal static Image Box(Transform p, string name, float x, float y, float w, float h, Color color, bool block = false)
        {
            var n = Place(Node(p, name), x, y, w, h);
            var im = n.gameObject.AddComponent<Image>();
            im.color = color; im.raycastTarget = block;
            return im;
        }
        internal static TextMeshProUGUI Label(Transform p, string name, string value, float x, float y, float w, float h, float size,
            Color color, bool bold = false, TextAlignmentOptions align = TextAlignmentOptions.Left, float min = 0f)
        {
            var n = Place(Node(p, name), x, y, w, h);
            var t = n.gameObject.AddComponent<TextMeshProUGUI>();
            t.text = AtlasText.Fixed(value); t.raycastTarget = false; t.fontSize = size; t.color = color;
            t.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal; t.alignment = align;
            t.textWrappingMode = TextWrappingModes.Normal;
            if (min > 0 && min < size) { t.enableAutoSizing = true; t.fontSizeMin = min; t.fontSizeMax = size; }
            return t;
        }

        internal static Button Button(Transform p, string id, string label, float x, float y, float w, float h,
            UnityAction action, Color accent, bool primary = false, bool back = false)
        {
            Image bg = Box(p, id, x, y, w, h, primary ? accent : CampaignTheme.Panel, true);
            var b = bg.gameObject.AddComponent<GuardedButton>();
            b.targetGraphic = bg; b.transition = Selectable.Transition.None;
            if (action != null) b.onClick.AddListener(action);
            var fx = bg.gameObject.AddComponent<UIButtonAnimator>();
            Color normal = bg.color;
            Color hover = primary ? Color.Lerp(accent, Color.white, .27f) : Color.Lerp(normal, accent, .23f);
            fx.SetColors(normal, hover, hover);
            var sound = bg.gameObject.AddComponent<UIAudioFeedback>(); sound.SetBackSound(back);
            var left = Box(bg.transform, "Edge", 0, 0, 3, 0, primary ? CampaignTheme.Ink : accent);
            left.rectTransform.anchorMin = new Vector2(0, .2f); left.rectTransform.anchorMax = new Vector2(0, .8f);
            left.rectTransform.pivot = new Vector2(0, .5f); left.rectTransform.anchoredPosition = new Vector2(4, 0);
            var text = Label(bg.transform, "Label", label, 0, 0, w - 15, h - 4, 17,
                primary ? CampaignTheme.Ink : CampaignTheme.Paper, true, TextAlignmentOptions.Center, 13);
            return b;
        }
        internal static void SetLabel(Button b, string text)
        {
            if (b != null && b.GetComponentInChildren<TMP_Text>(true) is TMP_Text t) t.text = AtlasText.Fixed(text);
        }
        internal static void Focus(Selectable target)
        {
            if (target != null && target.isActiveAndEnabled && target.IsInteractable() && EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(target.gameObject);
        }
        internal static string FocusKey(Transform scope)
        {
            var obj=EventSystem.current!=null?EventSystem.current.currentSelectedGameObject:null;
            return obj!=null && scope!=null && obj.transform.IsChildOf(scope)?obj.name:null;
        }
        internal static void RestoreFocusKey(Transform scope,string key)
        {
            if(scope==null || string.IsNullOrEmpty(key))return;
            foreach(var s in scope.GetComponentsInChildren<Selectable>(false))
                if(s.name==key && s.IsInteractable()){Focus(s);return;}
        }
        internal static void Navigate(Transform scope,Selectable preferred)
        {
            if(scope==null || EventSystem.current==null || !InterfaceInputGuard.Ready) return;
            bool next=false,reverse=false,intent=false;
#if ENABLE_INPUT_SYSTEM
            var keys=Keyboard.current;
            if(keys!=null)
            {
                next=keys.tabKey.wasPressedThisFrame;reverse=keys.shiftKey.isPressed;
                intent=keys.upArrowKey.wasPressedThisFrame || keys.downArrowKey.wasPressedThisFrame ||
                    keys.leftArrowKey.wasPressedThisFrame || keys.rightArrowKey.wasPressedThisFrame || keys.enterKey.wasPressedThisFrame;
            }
            var pad=Gamepad.current;
            if(pad!=null) intent|=pad.dpad.ReadValue().sqrMagnitude>.1f || pad.leftStick.ReadValue().sqrMagnitude>.22f || pad.buttonSouth.wasPressedThisFrame;
#else
            next=Input.GetKeyDown(KeyCode.Tab);
            reverse=Input.GetKey(KeyCode.LeftShift)||Input.GetKey(KeyCode.RightShift);
            intent=Input.GetKeyDown(KeyCode.UpArrow)||Input.GetKeyDown(KeyCode.DownArrow)||Input.GetKeyDown(KeyCode.LeftArrow)||Input.GetKeyDown(KeyCode.RightArrow)||Input.GetKeyDown(KeyCode.Return);
#endif
            var obj=EventSystem.current.currentSelectedGameObject;
            if(next)
            {
                // Subscribe to Tab only; arrows and pad axes remain native UGUI navigation, including slider steps.
                var items=scope.GetComponentsInChildren<Selectable>(false);
                int current=-1;
                for(int i=0;i<items.Length;i++) if(obj==items[i].gameObject){ current=i;break; }
                if(current<0){Focus(preferred);return;}
                for(int jump=1;jump<=items.Length;jump++)
                {
                    var s=items[(current+(reverse?-jump:jump)+items.Length)%items.Length];
                    if(s.IsInteractable() && s.navigation.mode!=Navigation.Mode.None){Focus(s);return;}
                }
            }
            else if(intent && (obj==null || !obj.activeInHierarchy || !obj.transform.IsChildOf(scope))) Focus(preferred);
        }

        internal static void Remove(Transform t)
        {
            if (t == null) return;
            t.gameObject.SetActive(false);
            Object.Destroy(t.gameObject);
        }
        internal static void EnsureEventSystem(Scene scene,Transform sceneOwner=null)
        {
            // A persistent HUD must never own a persistent EventSystem. Each scene supplies one:
            // the gameplay rig instantiates before sceneLoaded, and the menu creates its own.
            var systems=Object.FindObjectsByType<EventSystem>(FindObjectsInactive.Exclude);
            EventSystem chosen=null;
            foreach(var es in systems)
            {
                if(es.gameObject.scene!=scene || !es.isActiveAndEnabled)continue;
                if(chosen==null)chosen=es;
#if ENABLE_INPUT_SYSTEM
                if(es.GetComponent<InputSystemUIInputModule>() is InputSystemUIInputModule native && native.enabled){chosen=es;break;}
#endif
            }
            if(chosen==null)
            {
                var go=new GameObject("EventSystem");
                if(sceneOwner!=null && sceneOwner.gameObject.scene==scene)go.transform.SetParent(sceneOwner,false);
                else if(go.scene!=scene && scene.IsValid() && scene.isLoaded)SceneManager.MoveGameObjectToScene(go,scene);
                chosen=go.AddComponent<EventSystem>();
            }
            foreach(var es in systems)
            {
                if(es==chosen || es.gameObject.scene!=scene || !es.enabled)continue;
                foreach(var module in es.GetComponents<BaseInputModule>())module.enabled=false;
                if(es.GetComponent<InterfaceInputGuard>() is InterfaceInputGuard oldGuard)oldGuard.enabled=false;
                es.enabled=false;
            }
#if ENABLE_INPUT_SYSTEM
            foreach(var module in chosen.GetComponents<BaseInputModule>())
                if(!(module is InputSystemUIInputModule))module.enabled=false;
            var input=chosen.GetComponent<InputSystemUIInputModule>();
            if(input==null)input=chosen.gameObject.AddComponent<InputSystemUIInputModule>();
            input.enabled=true;
            // Runtime AddComponent auto-assigns all defaults; repair any partial legacy bindings as well.
            if(input.point?.action==null || input.leftClick?.action==null || input.move?.action==null ||
                input.submit?.action==null || input.cancel?.action==null)input.AssignDefaultActions();
#else
            if(chosen.GetComponent<StandaloneInputModule>()==null)chosen.gameObject.AddComponent<StandaloneInputModule>();
#endif
            var guard=chosen.GetComponent<InterfaceInputGuard>();
            if(guard==null)chosen.gameObject.AddComponent<InterfaceInputGuard>();else guard.enabled=true;
            if(EventSystem.current!=chosen)EventSystem.current=chosen;
        }
        internal static bool BackPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) ||
                (Gamepad.current != null && Gamepad.current.buttonEast.wasPressedThisFrame);
#else
            return Input.GetKeyDown(KeyCode.Escape);
#endif
        }
        internal static bool PausePressed()
        {
#if ENABLE_INPUT_SYSTEM
            return BackPressed() || (Keyboard.current != null && Keyboard.current.pKey.wasPressedThisFrame)
                || (Gamepad.current != null && Gamepad.current.startButton.wasPressedThisFrame);
#else
            return BackPressed() || Input.GetKeyDown(KeyCode.P);
#endif
        }
        internal static bool NotesPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current.hKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.H);
#endif
        }
        internal static SurveyPeekLatch.Action ReadPeek(SurveyPeekLatch latch)
        {
#if ENABLE_INPUT_SYSTEM
            var k=Keyboard.current;var g=Gamepad.current;
            bool keyboard=k!=null && k.enabled && k.added,controller=g!=null && g.enabled && g.added;
            return latch.Read(keyboard?k.deviceId:0,keyboard&&k.tabKey.isPressed,keyboard&&k.tabKey.wasPressedThisFrame,
                controller?g.deviceId:0,controller&&g.rightShoulder.isPressed,controller&&g.rightShoulder.wasPressedThisFrame);
#else
            return latch.Read(1,Input.GetKey(KeyCode.Tab),Input.GetKeyDown(KeyCode.Tab),0,false,false);
#endif
        }
        internal static bool ModalShortcutHeld()
        {
#if ENABLE_INPUT_SYSTEM
            var keys=Keyboard.current;var pad=Gamepad.current;
            return (keys!=null && (keys.escapeKey.isPressed || keys.pKey.isPressed || keys.hKey.isPressed)) ||
                (pad!=null && (pad.startButton.isPressed || pad.buttonEast.isPressed));
#else
            return Input.GetKey(KeyCode.Escape) || Input.GetKey(KeyCode.P) || Input.GetKey(KeyCode.H);
#endif
        }
        internal static bool HasGamepad()
        {
#if ENABLE_INPUT_SYSTEM
            return Gamepad.current!=null;
#else
            return false;
#endif
        }
        internal static bool HasTouch()
        {
#if ENABLE_INPUT_SYSTEM
            return Application.isMobilePlatform || Touchscreen.current != null;
#else
            return Application.isMobilePlatform || Input.touchSupported;
#endif
        }
    }
}

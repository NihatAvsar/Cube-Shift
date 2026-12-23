using CubeShift.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CubeShift.UI
{
    [RequireComponent(typeof(RectTransform))]
    public sealed class UIButtonAnimator : MonoBehaviour, IPointerEnterHandler,IPointerExitHandler,IPointerDownHandler,IPointerUpHandler,ISelectHandler,IDeselectHandler
    {
        [SerializeField] private float hoverScale=1.018f;
        [SerializeField] private float pressScale=.995f;
        [SerializeField] private float animationSpeed=18f;
        [SerializeField] private Color normalColor=CampaignTheme.Panel;
        [SerializeField] private Color highlightedColor=CampaignTheme.Stroke;
        [SerializeField] private Color selectedColor=CampaignTheme.Stroke;
        private RectTransform rect;
        private Graphic ink;
        private Selectable selectable;
        private Outline focusRing;
        private bool selected, focused, hover, down, dirty;
        private Color endColor;
        private float endSize;
        private void Awake()
        {
            rect=GetComponent<RectTransform>(); ink=GetComponent<Graphic>(); selectable=GetComponent<Selectable>();
            if(ink!=null)
            {
                normalColor=ink.color;
                focusRing=gameObject.AddComponent<Outline>();
                focusRing.effectColor=CampaignTheme.Paper;focusRing.effectDistance=new Vector2(1.5f,-1.5f);
                focusRing.useGraphicAlpha=false;focusRing.enabled=false;
            }
        }
        public void SetColors(Color normal,Color highlighted,Color selectedState)
        {
            normalColor=normal;highlightedColor=highlighted;selectedColor=selectedState;
            Change(true);
        }
        public void SetSelectedVisual(bool v)
        {
            if(selected==v) return;
            selected=v;Change(false);
        }
        private void Change(bool instant)
        {
            if(rect==null) rect=GetComponent<RectTransform>();
            if(ink==null) ink=GetComponent<Graphic>();
            if(selectable==null) selectable=GetComponent<Selectable>();
            bool live=selectable==null || selectable.IsInteractable();
            bool over=live && (hover||focused||down);
            if(focusRing!=null) focusRing.enabled=live && focused;
            endColor=selected ? (over?Color.Lerp(selectedColor,Color.white,.06f):selectedColor) : over?highlightedColor:normalColor;
            endSize=live && !PresentationSettings.ReducedEffects ? (down?pressScale:(hover||focused)?hoverScale:1f) : 1f;
            dirty=true;
            if(instant || PresentationSettings.ReducedEffects || !isActiveAndEnabled) Finish();
        }
        private void Update()
        {
            if(!dirty) return;
            if(PresentationSettings.ReducedEffects) { endSize=1f;Finish();return; }
            float t=1-Mathf.Exp(-animationSpeed*Time.unscaledDeltaTime);
            rect.localScale=Vector3.Lerp(rect.localScale,Vector3.one*endSize,t);
            if(ink!=null) ink.color=Color.Lerp(ink.color,endColor,t);
            if(Mathf.Abs(rect.localScale.x-endSize)<.0005f && (ink==null || MaxDifference(ink.color,endColor)<.005f)) Finish();
        }
        private static float MaxDifference(Color a,Color b)=>Mathf.Max(Mathf.Abs(a.r-b.r),Mathf.Max(Mathf.Abs(a.g-b.g),Mathf.Abs(a.b-b.b)));
        private void Finish() { rect.localScale=Vector3.one*endSize;if(ink!=null) ink.color=endColor;dirty=false; }
        private void OnEnable()=>PresentationSettings.ReducedEffectsChanged+=OnMotionChanged;
        private void OnMotionChanged(bool _) { Change(true); }
        private void OnDisable() { PresentationSettings.ReducedEffectsChanged-=OnMotionChanged;hover=focused=down=false; if(focusRing!=null)focusRing.enabled=false; }
        public void OnPointerEnter(PointerEventData e) {hover=true;Change(false);}
        public void OnPointerExit(PointerEventData e) {hover=down=false;Change(false);}
        public void OnPointerDown(PointerEventData e) {down=true;Change(false);}
        public void OnPointerUp(PointerEventData e) {down=false;Change(false);}
        public void OnSelect(BaseEventData e) {focused=true;Change(false);}
        public void OnDeselect(BaseEventData e) {focused=down=false;Change(false);}
    }
}

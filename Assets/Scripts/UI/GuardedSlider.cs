using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CubeShift.UI
{
    /// <summary>A drag from before focus was lost must not unexpectedly change a saved setting.</summary>
    public sealed class GuardedSlider : Slider
    {
        private int owner,ticket;
        private bool tracking;
        public override void OnPointerDown(PointerEventData e)
        {
            if(e.button!=PointerEventData.InputButton.Left || !InterfaceInputGuard.Ready || !IsInteractable())return;
            if(tracking && ticket==InterfaceInputGuard.Epoch && owner!=e.pointerId)return;
            owner=e.pointerId;ticket=InterfaceInputGuard.Epoch;tracking=true;base.OnPointerDown(e);
        }
        public override void OnDrag(PointerEventData e)
        {
            if(tracking && owner==e.pointerId && ticket==InterfaceInputGuard.Epoch && InterfaceInputGuard.Ready)base.OnDrag(e);
        }
        public override void OnPointerUp(PointerEventData e)
        {
            if(owner==e.pointerId)tracking=false;base.OnPointerUp(e);
        }
        protected override void OnDisable(){tracking=false;base.OnDisable();}
    }
}

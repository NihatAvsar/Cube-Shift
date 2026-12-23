using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CubeShift.UI
{
    /// <summary>A release must match this live button's down event in the same window-focus epoch.</summary>
    public sealed class GuardedButton : Button
    {
        private int owner,ticket;
        private bool pressed,clickReady;
        public override void OnPointerDown(PointerEventData e)
        {
            if(e.button!=PointerEventData.InputButton.Left || !InterfaceInputGuard.Ready || !IsInteractable())return;
            if(pressed && ticket==InterfaceInputGuard.Epoch && owner!=e.pointerId)return;
            pressed=true;clickReady=false;owner=e.pointerId;ticket=InterfaceInputGuard.Epoch;base.OnPointerDown(e);
        }
        public override void OnPointerUp(PointerEventData e)
        {
            // UGUI dispatches OnPointerClick after Up. Keep a valid matching ticket until Click or a new Down.
            if(pressed && owner==e.pointerId)
            {
                pressed=false;clickReady=ticket==InterfaceInputGuard.Epoch && InterfaceInputGuard.Ready;
                base.OnPointerUp(e);
            }
        }
        public override void OnPointerClick(PointerEventData e)
        {
            if(e.button!=PointerEventData.InputButton.Left || !clickReady || e.pointerId!=owner)return;
            bool accept=InterfaceInputGuard.Ready && ticket==InterfaceInputGuard.Epoch && IsInteractable();
            clickReady=false;if(!accept)return;
            GetComponent<UIAudioFeedback>()?.PlayAccepted();base.OnPointerClick(e);
        }
        public override void OnSubmit(BaseEventData e)
        {
            if(!InterfaceInputGuard.Ready || !IsInteractable())return;
            GetComponent<UIAudioFeedback>()?.PlayAccepted();base.OnSubmit(e);
        }
        protected override void OnDisable(){pressed=clickReady=false;base.OnDisable();}
    }
}

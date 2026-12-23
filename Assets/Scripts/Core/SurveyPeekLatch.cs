namespace CubeShift.Core
{
    /// <summary>Single-owner, fresh-edge hold-to-survey. A release can close only its own
    /// active peek. Foreign buttons/hot swaps/held controls across scenes do not open one.</summary>
    public sealed class SurveyPeekLatch
    {
        public enum Origin { None, Keyboard, Controller }
        public enum Action { None, Open, Release, Interrupted }
        public Origin Owner { get; private set; }
        private int keyboardId,controllerId,ownerId;
        private bool armed;
        public void Reset()
        {
            Owner=Origin.None;armed=false;ownerId=keyboardId=controllerId=0;
        }

        public Action Read(int keyboard,bool tabHeld,bool tabPressed,int controller,bool shoulderHeld,bool shoulderPressed)
        {
            if(keyboard<=0){keyboard=0;tabHeld=tabPressed=false;}
            if(controller<=0){controller=0;shoulderHeld=shoulderPressed=false;}
            bool swapped=keyboardId!=keyboard || controllerId!=controller;
            keyboardId=keyboard;controllerId=controller;
            if(Owner!=Origin.None)
            {
                bool key=Owner==Origin.Keyboard;
                int device=key?keyboard:controller;
                if(device!=ownerId)
                {
                    ClearOwner();return Action.Interrupted;
                }
                if(!(key?tabHeld:shoulderHeld))
                {
                    ClearOwner();return Action.Release;
                }
                return Action.None;
            }
            if(swapped)armed=false;
            if(!tabHeld&&!shoulderHeld){armed=true;return Action.None;}
            if(!armed)return Action.None;
            armed=false; // any held/ambiguous sample needs a new neutral interval before another attempt
            if(tabHeld&&tabPressed)
            {
                Owner=Origin.Keyboard;ownerId=keyboard;return Action.Open;
            }
            if(shoulderHeld&&shoulderPressed)
            {
                Owner=Origin.Controller;ownerId=controller;return Action.Open;
            }
            return Action.None;
        }
        private void ClearOwner(){Owner=Origin.None;ownerId=0;armed=false;}
    }
}

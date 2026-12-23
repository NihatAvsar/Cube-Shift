using System;

namespace CubeShift.Core
{
    /// <summary>Cardinal stick/D-pad intent. Hysteresis prevents wobble at diagonals;
    /// a held input cannot spill through a menu, fall, device swap or Undo.</summary>
    public sealed class GamepadGridPolicy
    {
        internal const float Engage=.56f, Release=.30f;
        private const float AxisHysteresis=.19f;
        private int x,y;
        private bool needNeutral=true, first=true;
        private float next;
        public void RequireNeutral(){needNeutral=true;x=y=0;first=true;next=0f;}

        public bool TryDirection(float horizontal,float vertical,bool digital,float now,bool ready,out int dx,out int dy)
        {
            dx=dy=0;
            if (!Finite(horizontal)||!Finite(vertical)||!Finite(now)){RequireNeutral();return false;}
            float ax=Math.Abs(horizontal),ay=Math.Abs(vertical),mag=Math.Max(ax,ay);
            if (mag<=Release)
            {
                needNeutral=false;x=y=0;next=0f;first=true;return false;
            }
            if (needNeutral) return false;
            int nx=0,ny=0;
            if (mag>=Engage)
            {
                bool keepX=x!=0 && Math.Sign(horizontal)==x && ax>Release &&
                    (digital?ax>=ay:ay<ax+AxisHysteresis);
                bool keepY=y!=0 && Math.Sign(vertical)==y && ay>Release &&
                    (digital?ay>=ax:ax<ay+AxisHysteresis);
                if (keepX) nx=x; else if (keepY) ny=y;
                else if (ax>ay) nx=Math.Sign(horizontal); else ny=Math.Sign(vertical);
            }
            else if (x!=0 && Math.Sign(horizontal)==x && ax>Release) nx=x;
            else if (y!=0 && Math.Sign(vertical)==y && ay>Release) ny=y;

            if(nx!=x||ny!=y){x=nx;y=ny;next=0f;first=true;}
            if (!ready || (x==0&&y==0) || now<next) return false;
            dx=x;dy=y;return true;
        }

        /// <summary>Use the same response for a tick that failed to enter a closed gate:
        /// the next held tick is throttled and does not hammer the rejection sound.</summary>
        public void Consumed(bool accepted,float now)
        {
            next = now + (accepted ? (first ? .35f : .18f) : .32f);
            first=false;
        }
        private static bool Finite(float n)=>!float.IsNaN(n)&&!float.IsInfinity(n);
    }
}

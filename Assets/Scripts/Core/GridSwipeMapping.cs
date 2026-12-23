using UnityEngine;

namespace CubeShift.Core
{
    /// <summary>Optional projection-aware accessibility mapping. Screen/cardinal swipes remain the default;
    /// keyboard, pad buttons and analog sticks do not use this preference.</summary>
    public static class GridSwipeMapping
    {
        private const string Key="CubeShift.Controls.FollowGridSwipe";
        public static bool FollowGrid
        {
            get=>CampaignPreferences.GetInt(Key,0)==1;
            set{CampaignPreferences.SetInt(Key,value?1:0);CampaignPreferences.Save();}
        }

        public static bool TryFromSwipe(Vector2 delta,float classicThreshold,Vector3 at,out Vector2Int direction)
            => TryFromCamera(delta,classicThreshold,at,FollowGrid?Camera.main:null,Screen.dpi,out direction);

        // The real projected pixel vectors include current viewport and lens asymmetry; no hard-coded isometric angle.
        public static bool TryFromCamera(Vector2 delta,float classicThreshold,Vector3 at,Camera camera,float dpi,out Vector2Int direction)
        {
            direction=Vector2Int.zero;
            if(!float.IsFinite(delta.x)||!float.IsFinite(delta.y))return false;
            if(camera==null || !camera.isActiveAndEnabled)return Classic(delta,classicThreshold,out direction);
            var o=camera.WorldToScreenPoint(at);
            var x=camera.WorldToScreenPoint(at+Vector3.right);
            var z=camera.WorldToScreenPoint(at+Vector3.forward);
            if(o.z<=0 || x.z<=0 || z.z<=0 || !Valid(o) || !Valid(x) || !Valid(z) ||
               camera.pixelWidth<2 || camera.pixelHeight<2)
                return Classic(delta,classicThreshold,out direction);
            double shortSide=Mathf.Min(camera.pixelWidth,camera.pixelHeight);
            double deadzone=ProjectedSwipePolicy.Deadzone(shortSide,dpi,classicThreshold);
            var choice=ProjectedSwipePolicy.Pick(delta.x,delta.y,x.x-o.x,x.y-o.y,z.x-o.x,z.y-o.y,deadzone);
            switch(choice)
            {
                case ProjectedSwipePolicy.Choice.InvalidProjection:return Classic(delta,classicThreshold,out direction);
                case ProjectedSwipePolicy.Choice.PositiveX:direction=Vector2Int.right;return true;
                case ProjectedSwipePolicy.Choice.NegativeX:direction=Vector2Int.left;return true;
                case ProjectedSwipePolicy.Choice.PositiveZ:direction=Vector2Int.up;return true;
                case ProjectedSwipePolicy.Choice.NegativeZ:direction=Vector2Int.down;return true;
                default:return false;
            }
        }
        private static bool Classic(Vector2 delta,float threshold,out Vector2Int direction)
        {
            if(delta==Vector2.zero || !float.IsFinite(threshold)){direction=Vector2Int.zero;return false;}
            return GridDirectionUtility.TryFromSwipeDelta(delta,threshold,out direction);
        }
        private static bool Valid(Vector3 p)=>float.IsFinite(p.x)&&float.IsFinite(p.y)&&float.IsFinite(p.z);
    }
}

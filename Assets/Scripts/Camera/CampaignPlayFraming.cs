using CubeShift.LevelDesign;
using CubeShift.UI;
using UnityEngine;

namespace CubeShift.Cameras
{
    public sealed partial class CameraFollow
    {
        private LevelBuilder stageBuilder;
        private LevelData framedStage;
        private bool fixedRoom;
        private Rect playPixels,playSafe;
        private float playAspect, playReach=.95f, playReducedRadius=1.5f;
        private float restMarginX,restMarginY,travelMarginX,travelMarginY;
        private bool playPad;
        private Vector3 fixedPosition,trackingBias;
        private Quaternion playRotation;

        private void UpdatePlayFrame()
        {
            if(stageBuilder==null || stageBuilder.LevelData==null || !lens.orthographic)return;
            Rect pix=lens.pixelRect,area=Screen.safeArea;
            if(pix.width<1||pix.height<1)return;
            if(area.width<1||area.height<1)area=pix;
            var stage=stageBuilder.LevelData;
            bool showPad=InterfacePreferences.ShouldShowPad;
            if(framedStage==stage && playPad==showPad && playPixels==pix && playSafe==area && Mathf.Approximately(playAspect,lens.aspect))return;
            playRotation=(lookOffset-offset).sqrMagnitude>.001f?Quaternion.LookRotation(lookOffset-offset,Vector3.up):transform.rotation;
            // Reuse the same data-source projection that powers Survey. No camera transforms
            // or player's state are mutated while sampling geometry.
            surveyRotation=playRotation;
            if(!SampleSurveyBounds())return;
            float scale=InterfaceViewport.ScaleForSafeArea(area.width,area.height,out bool small);
            float lowX=Mathf.Max(pix.xMin,area.xMin),highX=Mathf.Min(pix.xMax,area.xMax);
            float lowY=Mathf.Max(pix.yMin,area.yMin),highY=Mathf.Min(pix.yMax,area.yMax);
            // Leave room for the fixed HUD (and first-turn teaching card on a compact
            // display). The bottom control pad is off-centre; reserve the centre strip,
            // rather than pushing every large map behind the top title.
            double l=(lowX+12*scale-pix.xMin)/pix.width,r=(highX-12*scale-pix.xMin)/pix.width;
            double b=(lowY+(showPad?156f:59f)*scale-pix.yMin)/pix.height,t=(highY-165f*scale-pix.yMin)/pix.height;
            var size=stage.TileSize;
            if(!PlayFrameChoice.TryChoose(minRight,maxRight,minUp,maxUp,lens.aspect,l,r,b,t,
                size,pix.height,baseSize,out var chosen))return;
            framedStage=stage;playPad=showPad;playPixels=pix;playSafe=area;playAspect=lens.aspect;fixedRoom=chosen.FixedRoom;compact=small;
            lens.orthographicSize=(float)chosen.Size;
            playReducedRadius=(float)chosen.ReducedRadius;
            // A settled cube keeps its next tile visible. A long forced sequence gets a
            // single stable reframe only if the cube itself would leave the clear region.
            restMarginX=(float)chosen.RestX;
            restMarginY=(float)chosen.RestY;
            travelMarginX=(float)chosen.TravelX;
            travelMarginY=(float)chosen.TravelY;
            playReach=Mathf.Min(small?.55f:.95f,playReducedRadius*.64f);
            Vector3 right=playRotation*Vector3.right,up=playRotation*Vector3.up,fwd=playRotation*Vector3.forward;
            trackingBias=right*(float)chosen.BiasX+up*(float)chosen.BiasY;
            fixedPosition=right*(float)chosen.X+up*(float)chosen.Y+fwd*(minDepth-lens.nearClipPlane-2f);
            if(fixedRoom)transform.SetPositionAndRotation(fixedPosition,playRotation);
            else if(initialized)transform.SetPositionAndRotation(anchor+offset+trackingBias,playRotation);
        }
    }

}

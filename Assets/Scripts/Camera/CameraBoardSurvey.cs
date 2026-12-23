using CubeShift.LevelDesign;
using CubeShift.UI;
using UnityEngine;

namespace CubeShift.Cameras
{
    public sealed partial class CameraFollow
    {
        private bool surveying, surveyPlan;
        private Quaternion surveyRotation;
        private Vector3 previousCameraPosition;
        private Quaternion previousCameraRotation;
        private float previousCameraSize;
        private Rect surveyArea,surveyPixels;
        private float surveyAspect;
        private float minRight,maxRight,minUp,maxUp,minDepth,maxDepth;

        private static CameraFollow ActiveSurveyCamera()
        {
            var cam=Camera.main;
            return cam!=null?cam.GetComponent<CameraFollow>():null;
        }
        /// <summary>Read-only top-level UI control. A survey consumes no turn, never rotates
        /// the board under the controls and restores the original follow framing on exit.</summary>
        public static bool IsSurveying
        {
            get { var c=ActiveSurveyCamera();return c!=null && c.surveying; }
        }
        public static bool SurveyIsPlan { get { var c=ActiveSurveyCamera();return c!=null && c.surveying && c.surveyPlan; } }
        public static bool ToggleSurveyPlan()
        {
            var c=ActiveSurveyCamera();
            if(c==null||!c.surveying)return false;
            bool was=c.surveyPlan;
            Quaternion before=c.surveyRotation;
            c.surveyPlan=!was;
            // Screen right = world +X; screen up = world +Z, as on the route diagrams.
            c.surveyRotation=c.surveyPlan?Quaternion.LookRotation(Vector3.down,Vector3.forward):c.previousCameraRotation;
            if(c.SampleSurveyBounds()&&c.ApplySurveyFrame())return true;
            c.surveyPlan=was;c.surveyRotation=before;c.SampleSurveyBounds();c.ApplySurveyFrame();return false;
        }
        public static bool TrySetSurvey(bool enabled)
        {
            var c=ActiveSurveyCamera();
            if(c==null) return !enabled;
            if(!enabled) {c.ExitSurvey();return true;}
            return c.surveying || c.EnterSurvey();
        }
        private bool EnterSurvey()
        {
            if(lens==null || !lens.orthographic || Time.timeScale>0f)return false;
            previousCameraPosition=transform.position;previousCameraRotation=transform.rotation;previousCameraSize=lens.orthographicSize;
            surveyPlan=false;surveyRotation=previousCameraRotation;
            if(!SampleSurveyBounds())return false;
            surveying=true;
            if(ApplySurveyFrame())return true;
            ExitSurvey();return false;
        }
        private bool SampleSurveyBounds()
        {
            var builder=transform.root.GetComponentInChildren<LevelBuilder>();
            if(builder==null || builder.LevelData==null || builder.LevelData.Tiles==null)return false;
            var orientation=surveyRotation;
            var right=orientation*Vector3.right;var up=orientation*Vector3.up;var fwd=orientation*Vector3.forward;
            minRight=minUp=minDepth=float.PositiveInfinity;
            maxRight=maxUp=maxDepth=float.NegativeInfinity;
            void Include(Vector3 centre,Vector3 extents)
            {
                void Span(Vector3 axis,ref float low,ref float high)
                {
                    float d=Vector3.Dot(centre,axis);
                    float r=Mathf.Abs(axis.x)*extents.x+Mathf.Abs(axis.y)*extents.y+Mathf.Abs(axis.z)*extents.z;
                    low=Mathf.Min(low,d-r);high=Mathf.Max(high,d+r);
                }
                Span(right,ref minRight,ref maxRight);Span(up,ref minUp,ref maxUp);Span(fwd,ref minDepth,ref maxDepth);
            }
            var data=builder.LevelData;float spacing=data.TileSize;
            if(!float.IsFinite(spacing)||spacing<=0)return false;
            foreach(var tile in data.Tiles)
            {
                if(tile==null||tile.TileType==LevelTileType.Empty)continue;
                // Include visible supports, tall gates and the top face of a resting cube.
                float high=tile.HeightLevel*spacing+1.15f;
                float low=Mathf.Min(-.33f,tile.HeightLevel*spacing-.33f);
                Include(builder.transform.position+new Vector3(tile.Coordinate.x*spacing,(low+high)*.5f,tile.Coordinate.y*spacing),
                        new Vector3(spacing*.53f,(high-low)*.5f,spacing*.53f));
            }
            if(float.IsInfinity(minDepth))return false;
            // A pause during a spring/rim/fall includes the actual frozen cube as well.
            if(target!=null)Include(target.position,Vector3.one*.88f);
            return true;
        }
        private bool ApplySurveyFrame()
        {
            Rect pix=lens.pixelRect;
            Rect area=Screen.safeArea;
            if(pix.width<1f||pix.height<1f)return false;
            if(area.width<1f||area.height<1f)area=pix;
            float lowX=Mathf.Max(pix.xMin,area.xMin),highX=Mathf.Min(pix.xMax,area.xMax);
            float lowY=Mathf.Max(pix.yMin,area.yMin),highY=Mathf.Min(pix.yMax,area.yMax);
            if(highX<=lowX || highY<=lowY)return false;
            // Match the actual logical canvas scale. UI reserves 54 top / 50 bottom,
            // with six extra units of clearance; side padding is applied inside cutouts.
            float scale=InterfaceViewport.ScaleForSafeArea(area.width,area.height,out _);
            double left=(lowX+8*scale-pix.xMin)/pix.width,right=(highX-8*scale-pix.xMin)/pix.width;
            double bottom=(lowY+56*scale-pix.yMin)/pix.height,top=(highY-60*scale-pix.yMin)/pix.height;
            if(!BoardSurveyFit.TrySolve(minRight,maxRight,minUp,maxUp,lens.aspect,left,right,bottom,top,out var fit))return false;
            var q=surveyRotation;
            Vector3 plane=(q*Vector3.right)*(float)fit.X+(q*Vector3.up)*(float)fit.Y;
            // Orthographic distance does not alter scale; leave every support in front of near clip.
            Vector3 pos=plane+(q*Vector3.forward)*(minDepth-lens.nearClipPlane-2f);
            transform.SetPositionAndRotation(pos,q);lens.orthographicSize=(float)fit.Size;
            surveyArea=Screen.safeArea;surveyPixels=pix;surveyAspect=lens.aspect;return true;
        }
        private void TrackSurveyViewport()
        {
            if(Time.timeScale>0f) { ExitSurvey(); return; }
            if(surveyArea!=Screen.safeArea || surveyPixels!=lens.pixelRect || !Mathf.Approximately(surveyAspect,lens.aspect))
                ApplySurveyFrame();
        }
        private void ExitSurvey()
        {
            if(!surveying)return;
            surveying=false;surveyPlan=false;
            if(lens==null)return;
            transform.SetPositionAndRotation(previousCameraPosition,previousCameraRotation);
            lens.orthographicSize=previousCameraSize;
        }
    }
}

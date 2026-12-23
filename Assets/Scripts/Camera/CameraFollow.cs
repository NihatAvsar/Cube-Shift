using CubeShift.Core;
using CubeShift.Player;
using UnityEngine;

namespace CubeShift.Cameras
{
    /// <summary>A stable isometric camera. Follows the board plane, not the upswing of a rolling cube.</summary>
    [RequireComponent(typeof(Camera))]
    public sealed partial class CameraFollow : MonoBehaviour
    {
        // Field names are part of the shared campaign rig and pre-existing scene data.
        [SerializeField] private Transform target;
        [SerializeField] private Vector3 offset=new Vector3(6,7,-6);
        [SerializeField] private Vector3 lookOffset=Vector3.zero;
        [SerializeField,Min(.01f)] private float smoothTime=.12f;
        [SerializeField,Min(.01f)] private float rotationSmooth=12f;
        [SerializeField] private bool rotateTowardTarget=true;
        private Camera lens;
        private PlayerCubeController cube;
        private Vector3 anchor,velocity;
        private float settledY,baseSize;
        private bool initialized,compact;
        private bool reduced;
        private void Awake()
        {
            lens=GetComponent<Camera>();baseSize=lens.orthographicSize;
            if(target==null)
            {
                cube=FindAnyObjectByType<PlayerCubeController>();
                if(cube!=null) target=cube.transform;
            }
            else cube=target.GetComponent<PlayerCubeController>();
            reduced=PresentationSettings.ReducedEffects;
            stageBuilder=transform.root.GetComponentInChildren<CubeShift.LevelDesign.LevelBuilder>();
            // Snap after Start has placed the cube on the authored spawn, not its prefab pose.
        }
        private void OnEnable()=>PresentationSettings.ReducedEffectsChanged+=OnReducedChanged;
        private void OnDisable() { ExitSurvey();PresentationSettings.ReducedEffectsChanged-=OnReducedChanged; }
        private void OnReducedChanged(bool state)
        {
            reduced=state;velocity=Vector3.zero;
        }
        private void Snap()
        {
            settledY=target.position.y;
            anchor=target.position;
            transform.position=anchor+offset+trackingBias;
            if(rotateTowardTarget && (lookOffset-offset).sqrMagnitude>.001f)
                transform.rotation=Quaternion.LookRotation(lookOffset-offset,Vector3.up);
            initialized=true;
        }
        private void LateUpdate()
        {
            if(surveying) {TrackSurveyViewport();return;}
            if(target==null) return;
            if(!initialized) Snap();
            UpdatePlayFrame();
            if(fixedRoom)return;
            bool narrow=lens.aspect<1.26f;
            if(framedStage==null && narrow!=compact)
            {
                compact=narrow;
                // Preserve lateral context on a tall screen instead of cropping the path to a sliver.
                if(lens.orthographic) lens.orthographicSize=compact?baseSize*1.12f:baseSize;
            }
            if(Time.timeScale<=0f) return;
            bool stationary=cube==null || (!cube.IsMoving && !cube.IsFalling);
            if(stationary) settledY=target.position.y;
            if(cube!=null && cube.IsFalling) return;
            Vector3 next=target.position; next.y=settledY;
            Vector3 delta=next-anchor;
            if(reduced)
            {
                // One stable room while planning or rolling; reframe only on a settled tile near its edge.
                if(framedStage!=null)
                {
                    float right=Mathf.Abs(Vector3.Dot(delta,playRotation*Vector3.right));
                    float up=Mathf.Abs(Vector3.Dot(delta,playRotation*Vector3.up));
                    if(right<(stationary?restMarginX:travelMarginX) && up<(stationary?restMarginY:travelMarginY)) return;
                }
                else
                {
                    float radius=Mathf.Max(1.1f,Mathf.Min(3.4f,lens.orthographicSize*Mathf.Min(1f,lens.aspect)*.52f));
                    if(!stationary || (Vector2.SqrMagnitude(new Vector2(delta.x,delta.z))<radius*radius && Mathf.Abs(delta.y)<1.6f)) return;
                }
                anchor=next;velocity=Vector3.zero;
            }
            else
            {
                // Small movements inside the margin do not swing the camera or alter the directional axes.
                Vector3 planar=new Vector3(delta.x,0,delta.z);
                float reach=framedStage!=null?playReach:compact?.55f:.95f;
                Vector3 dest=next-Vector3.ClampMagnitude(planar,reach);
                if(delta.sqrMagnitude>64f){anchor=next;velocity=Vector3.zero;}
                else anchor=Vector3.SmoothDamp(anchor,dest,ref velocity,Mathf.Max(.05f,smoothTime));
                if(framedStage!=null)
                {
                    Vector3 right=playRotation*Vector3.right,up=playRotation*Vector3.up,lag=next-anchor;
                    float x=Vector3.Dot(lag,right),y=Vector3.Dot(lag,up);
                    anchor+=right*(x-Mathf.Clamp(x,-restMarginX,restMarginX))+up*(y-Mathf.Clamp(y,-restMarginY,restMarginY));
                }
            }
            transform.position=anchor+offset+trackingBias;
            if(rotateTowardTarget && (lookOffset-offset).sqrMagnitude>.001f)
                transform.rotation=Quaternion.Slerp(transform.rotation,Quaternion.LookRotation(lookOffset-offset,Vector3.up),1-Mathf.Exp(-rotationSmooth*Time.deltaTime));
        }
    }
}

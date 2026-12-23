using System;
using CubeShift.Audio;
using CubeShift.LevelDesign;
using CubeShift.Player;
using CubeShift.Tiles;
using UnityEngine;

namespace CubeShift.Core
{
    /// <summary>Optional audiovisual feedback must never strand a valid campaign turn when a
    /// native presentation component disappears. Three independent, stage-local circuit breakers.
    /// Calls are direct (no per-contact delegates, lambda captures or argument arrays).</summary>
    internal static class GameplayFeedback
    {
        private enum Cue { Roll, Undo, Fall, Reject, Ice, Jump, Switch, Turntable, Fracture, Win }
        private enum Burst { Landing, Fracture, Switch, Victory }
        private static bool audioUnavailable, particlesUnavailable, circuitUnavailable;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        internal static void BeginLevel()
        {
            audioUnavailable = particlesUnavailable = circuitUnavailable = false;
        }

        internal static void Roll(Vector3 target) { Sound(Cue.Roll); Visual(Burst.Landing,target,default); }
        internal static void Win() { Sound(Cue.Win); Visual(Burst.Victory,default,default); }
        internal static void Fracture(Vector3 position) { Sound(Cue.Fracture); Visual(Burst.Fracture,position,default); }
        internal static void Switch(Vector3 position,Color color) { Sound(Cue.Switch); Visual(Burst.Switch,position,color); }
        internal static void PlayFracture()=>Sound(Cue.Fracture);
        internal static void PlayUndo()=>Sound(Cue.Undo);
        internal static void PlayFall()=>Sound(Cue.Fall);
        internal static void PlayReject()=>Sound(Cue.Reject);
        internal static void PlayIce()=>Sound(Cue.Ice);
        internal static void PlayJump()=>Sound(Cue.Jump);
        internal static void PlaySwitch()=>Sound(Cue.Switch);
        internal static void PlayTurntable()=>Sound(Cue.Turntable);

        // In Unity 6000.4, MissingComponent/ReferenceException are siblings of UnityException,
        // not subclasses. No catch-all of programmer errors or the actual puzzle callbacks.
        private static bool ExpectedNative(Exception error) =>
            error is MissingReferenceException || error is MissingComponentException || error is UnityException;

        internal static bool DestroyedNativeObject(UnityEngine.Object value) =>
            !ReferenceEquals(value,null) && value==null;

        private static void Disable(ref bool lane, string name, string operation, string cause)
        {
            if(lane)return;
            lane=true;
            Debug.LogWarning("[Cube Shift] Optional "+name+" feedback unavailable until next stage/retry ("+
                operation+": "+cause+"). Continuing the puzzle.");
        }

        private static void Sound(Cue cue)
        {
            if(audioUnavailable)return;
            CubeShiftAudio hub=null;
            try
            {
                hub=CubeShiftAudio.Instance;
                if(hub==null || !hub.GameplayCueReady)
                {
                    Disable(ref audioUnavailable,"audio",cue.ToString(),hub==null?"Missing audio hub":"Missing/disabled audio source");
                    return;
                }
                switch(cue)
                {
                    case Cue.Roll: hub.PlayRoll();break;
                    case Cue.Undo: hub.PlayUndo();break;
                    case Cue.Fall: hub.PlayFall();break;
                    case Cue.Reject: hub.PlayReject();break;
                    case Cue.Ice: hub.PlayIce();break;
                    case Cue.Jump: hub.PlayJump();break;
                    case Cue.Switch: hub.PlaySwitch();break;
                    case Cue.Turntable: hub.PlayTurntable();break;
                    case Cue.Fracture: hub.PlayFracture();break;
                    case Cue.Win: hub.PlayWin();break;
                }
            }
            catch(Exception error) when (ExpectedNative(error) ||
                (error is NullReferenceException && (DestroyedNativeObject(hub) ||
                    (hub!=null && !hub.GameplayCueReady))))
            {
                Disable(ref audioUnavailable,"audio",cue.ToString(),error.GetType().Name);
            }
        }

        private static void Visual(Burst burst,Vector3 position,Color color)
        {
            if(particlesUnavailable)return;
            JuiceEffectsManager hub=null;
            try
            {
                hub=JuiceEffectsManager.Instance;
                if(hub==null || !hub.isActiveAndEnabled || hub.GameplayHasDestroyedEmitter)
                {
                    Disable(ref particlesUnavailable,"particle",burst.ToString(),hub==null?"Missing effect hub":"Missing emitter or disabled effect hub");
                    return;
                }
                switch(burst)
                {
                    case Burst.Landing:hub.SpawnLandingDust(position);break;
                    case Burst.Fracture:hub.SpawnTileBreakVisualOnly(position);break;
                    case Burst.Switch:hub.SpawnButtonPressVisualOnly(position,color);break;
                    case Burst.Victory:hub.SpawnVictoryConfetti();break;
                }
            }
            catch(Exception error) when (ExpectedNative(error) ||
                (error is NullReferenceException && (DestroyedNativeObject(hub) ||
                    (hub!=null && hub.GameplayHasDestroyedEmitter))))
            {
                Disable(ref particlesUnavailable,"particle",burst.ToString(),error.GetType().Name);
            }
        }

        internal static void CircuitActivated(CircuitFeedbackView view,TileBase source) =>
            Circuit(view,source,false,default,default);

        internal static void CircuitRejected(CircuitFeedbackView view,TileBase source,RequiredCubeFace needed,CubeFace actual) =>
            Circuit(view,source,true,needed,actual);

        private static void Circuit(CircuitFeedbackView view,TileBase source,bool rejected,RequiredCubeFace needed,CubeFace actual)
        {
            if(circuitUnavailable || ReferenceEquals(view,null))return; // optional unbound presenter is normal
            try
            {
                if(view==null)
                {
                    Disable(ref circuitUnavailable,"circuit",rejected?"Rejected":"Activated","MissingReferenceException");
                    return;
                }
                if(!view.isActiveAndEnabled)return;
                if(rejected)view.Rejected(source,needed,actual);
                else view.Activated(source);
            }
            catch(Exception error) when (ExpectedNative(error) || (error is NullReferenceException &&
                (DestroyedNativeObject(view) || DestroyedNativeObject(source) ||
                    (view!=null && view.GameplayNativeObjectLost))))
            {
                Disable(ref circuitUnavailable,"circuit",rejected?"Rejected":"Activated",error.GetType().Name);
                // A partially activated view can leave a floating mark or update it every frame.
                // Shut down this scene-local presentation only; no circuit links or tile callbacks
                // are inside this boundary. A partially destroyed cleanup can fail too.
                try
                {
                    if(view!=null)
                    {
                        view.enabled=false;
                        if(view.gameObject!=null)view.gameObject.SetActive(false);
                    }
                }
                catch(Exception cleanup) when (ExpectedNative(cleanup) || (cleanup is NullReferenceException &&
                    (DestroyedNativeObject(view) || (view!=null && view.GameplayNativeObjectLost))))
                { /* Already warned for this optional lane. */ }
            }
        }
    }
}

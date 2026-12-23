#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.IO;
using System.Text;
using CubeShift.Core;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.SceneManagement;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace CubeShift.Diagnostics
{
    /// <summary>Explicitly opt-in local developer aid. No service, hardware identifier, input
    /// trace, progress read/write, gameplay commands, ads or persistent setting. Entire component
    /// is absent from non-development players.</summary>
    [DefaultExecutionOrder(10000)]
    public sealed class LocalPerfCapture : MonoBehaviour
    {
        private const string Flag="-cubeLocalPerf100";
        private const string FileName="100-moves-last.json";
        private static LocalPerfCapture live;
        private LocalPerfStats stats;
        private PerfFrameGate frameGate;
        private ProfilerRecorder gcRecorder;
        private bool recorderOpen, running, focused, suspended, previousSceneValid;
        private Scene previousScene, scopeScene;
        private bool scopeKnown, scopeCampaign;
        private double startedAt;
        private int targetFrame=-1;

        public static bool IsActive => live != null && live.running;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetSession() { live=null;armed=false; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void ExplicitLaunchOptions()
        {
            if (!Application.isPlaying || Application.isBatchMode) return;
#if DEVELOPMENT_BUILD && CUBESHIFT_LOCAL_PERF && !UNITY_EDITOR
            BeginExplicit();
#else
            // Arguments are checked for exactly one opt-in flag; none are written to the report.
            // Reading flags on Editor/development startup creates no component or profiler by itself.
            try
            {
                foreach(string arg in Environment.GetCommandLineArgs())
                    if(string.Equals(arg,Flag,StringComparison.Ordinal)) { BeginExplicit();break; }
            }
            catch (Exception) { /* Optional on platforms without desktop command-line arguments. */ }
#endif
        }

        /// <summary>Called only from an explicit Editor menu or opt-in development invocation.</summary>
        public static bool BeginExplicit()
        {
            if (IsActive || !Application.isPlaying || Application.isBatchMode) return false;
            GameObject host=null;
            try
            {
                armed=true;
                host=new GameObject("Cube Shift · local performance capture");
                host.AddComponent<LocalPerfCapture>();
                return IsActive;
            }
            catch(Exception)
            {
                if(host!=null) Destroy(host);
                return false;
            }
            finally { armed=false; }
        }

        public static void StopExplicit() { if(IsActive) live.Finish(CaptureEnd.Manual); }

        private void Awake()
        {
            // Creating this type accidentally via an authored scene is not an opt-in:
            // don't even make an unarmed object persistent.
            if (!armed || (live != null && live != this)) { Destroy(gameObject);return; }
            live=this;
            DontDestroyOnLoad(gameObject);
        }

        private void OnEnable()
        {
            if (live!=this) return;
            // Guard accidental authored instances. BeginExplicit arms the next creation only.
            if (!armed) { Destroy(gameObject);return; }
            armed=false;
            stats=new LocalPerfStats();
            startedAt=Time.realtimeSinceStartupAsDouble;
            focused=Application.isFocused;
            suspended=false;
            targetFrame=-1;
            previousSceneValid=scopeKnown=false;
            frameGate.Invalidate();
            running=true;
            LevelManager.AcceptedMoveForDiagnostics+=OnAccepted;
            SceneManager.activeSceneChanged+=SceneChanged;
#if UNITY_EDITOR
            EditorApplication.pauseStateChanged+=EditorPauseChanged;
#endif
            try
            {
                gcRecorder=ProfilerRecorder.StartNew(ProfilerCategory.Memory,"GC Allocated In Frame",1);
                recorderOpen=gcRecorder.Valid;
            }
            catch(Exception){recorderOpen=false;}
            Debug.Log("[Cube Shift] Local-only 100-command performance capture started. No device identifiers or telemetry.");
        }
        private static bool armed;

        private FrameExcluded Eligibility(LevelManager manager, Scene scene)
        {
            if (!focused || suspended || !Application.isFocused) return FrameExcluded.UnfocusedOrSuspended;
#if UNITY_EDITOR
            if (EditorApplication.isPaused) return FrameExcluded.Paused;
#endif
            if (Time.timeScale<=0f) return FrameExcluded.Paused;
            if (!InCampaign(scene) || manager==null ||
                !manager.isActiveAndEnabled || manager.gameObject.scene!=scene || manager.ActiveLevel==null)
                return FrameExcluded.NotCampaign;
            if (manager.IsTransitioning) return FrameExcluded.TransitionOrResult;
            return FrameExcluded.None;
        }

        private bool InCampaign(Scene scene)
        {
            // Scene.name marshals a native string; don't allocate one every measured frame.
            // Only the first observed frame of a changed scene can incur this lookup, and
            // that boundary is excluded by the frame gate.
            if (!scopeKnown || scene!=scopeScene)
            {
                scopeScene=scene;scopeKnown=true;
                scopeCampaign=scene.IsValid() && CampaignRules.SceneNumber(scene.name)>0;
            }
            return scopeCampaign;
        }

        private void OnAccepted(LevelManager manager)
        {
            if (!running || stats.ReachedTarget || manager!=LevelManager.Instance) return;
            if (Eligibility(manager,SceneManager.GetActiveScene())!=FrameExcluded.None) return;
            if (stats.RecordAcceptedCommand()) targetFrame=Time.frameCount;
        }

        private void SceneChanged(Scene oldScene,Scene newScene)
        {
            if (!running) return;
            stats.NoteSceneChange();
            previousSceneValid=scopeKnown=false;
            frameGate.Invalidate();
        }
        private void OnApplicationFocus(bool value)
        {
            focused=value;
            frameGate.Invalidate(); // also handles lose/regain between two rendered frames
        }
        private void OnApplicationPause(bool paused)
        {
            suspended=paused;
            frameGate.Invalidate();
            // Android may be killed while paused without receiving OnApplicationQuit.
            // Write a partial best-effort checkpoint only for an already explicitly active
            // capture. It does not end sampling or touch the user save.
            if (running && paused) WriteReport(CaptureEnd.BackgroundCheckpoint);
        }
#if UNITY_EDITOR
        private void EditorPauseChanged(PauseState value) => frameGate.Invalidate();
#endif

        private void LateUpdate()
        {
            if (!running) return;
            Scene scene=SceneManager.GetActiveScene();
            FrameExcluded current=Eligibility(LevelManager.Instance,scene);
            FrameExcluded reason=frameGate.Evaluate(current,previousSceneValid && scene==previousScene);
            previousScene=scene;
            previousSceneValid=true;
            if (reason==FrameExcluded.None)
                stats.RecordFrame(Time.unscaledDeltaTime*1000d,ReadGc());
            else stats.Exclude(reason);

            // Include at most the next observed frame after the 100th accepted voluntary
            // command. If it led immediately to a result/scene change, that frame remains
            // excluded. We never wait for or force the last roll to settle.
            if (stats.ReachedTarget && Time.frameCount!=targetFrame)
            {
                Finish(CaptureEnd.Target);
                return;
            }
            if (stats.AtCapacity) { Finish(stats.ReachedTarget?CaptureEnd.Target:CaptureEnd.FrameLimit);return; }
            double elapsed=Elapsed;
            if (double.IsNaN(elapsed) || double.IsInfinity(elapsed)) Finish(CaptureEnd.ClockUnavailable);
            else if (elapsed>=LocalPerfStats.WallTimeoutSeconds) Finish(CaptureEnd.Timeout);
        }

        private double Elapsed => Math.Max(0d,Time.realtimeSinceStartupAsDouble-startedAt);

        private long? ReadGc()
        {
            if (!recorderOpen) return null;
            try
            {
                if (!gcRecorder.Valid || gcRecorder.Count<=0) return null;
                long value=gcRecorder.LastValue; // sample from the completed frame, not a running counter
                return value>=0?value:(long?)null;
            }
            catch(Exception)
            {
                ReleaseRecorder();
                return null;
            }
        }

        private void ReleaseRecorder()
        {
            if (!recorderOpen) return;
            recorderOpen=false;
            try { gcRecorder.Dispose(); }
            catch(Exception) { }
        }

        private void OnApplicationQuit() { if(running) Finish(CaptureEnd.Quit,false); }
        private void OnDisable() { if(running) Finish(CaptureEnd.Disabled,false); }
        private void OnDestroy()
        {
            if(running) Finish(CaptureEnd.Disabled,false);
            if(live==this) live=null;
        }

        private void Finish(CaptureEnd reason,bool destroy=true)
        {
            if (!running) return;
            running=false;
            LevelManager.AcceptedMoveForDiagnostics-=OnAccepted;
            SceneManager.activeSceneChanged-=SceneChanged;
#if UNITY_EDITOR
            EditorApplication.pauseStateChanged-=EditorPauseChanged;
#endif
            ReleaseRecorder();
            WriteReport(reason);
            stats=null;
            if(live==this)live=null;
            if(destroy) Destroy(gameObject);
        }

        private void WriteReport(CaptureEnd reason)
        {
            try
            {
                // Dedicated local directory, fixed filename; never PlayerPrefs or an asset/project
                // path. Only an explicitly started capture can overwrite its previous report.
                string folder=Path.Combine(Application.persistentDataPath,"LocalPerf");
                Directory.CreateDirectory(folder);
                string file=Path.Combine(folder,FileName);
                string json=stats.Report(reason,Elapsed,Application.isEditor);
                File.WriteAllText(file,json,new UTF8Encoding(false));
                Debug.Log("[Cube Shift] Local performance report in persistentDataPath/LocalPerf/"+FileName+
                    (reason==CaptureEnd.BackgroundCheckpoint?" (partial checkpoint; capture continues).":"."));
            }
            catch(Exception)
            {
                // Do not report machine paths or private exception messages; failed diagnostics
                // must never lock the cube or interrupt result/progress handling.
                Debug.LogWarning("[Cube Shift] Local performance report could not be written; gameplay was not changed.");
            }
        }
    }
}
#endif

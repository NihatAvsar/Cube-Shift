#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace CubeShift.Diagnostics
{
    public static class LocalPerfCaptureMenu
    {
        private const string StartCommand="Tools/Cube Shift/QA/Start local 100-command performance capture";
        private const string StopCommand="Tools/Cube Shift/QA/Stop and save local performance capture";
        [MenuItem(StartCommand,true)]
        private static bool CanStart()=>EditorApplication.isPlaying && !EditorApplication.isPaused &&
            !Application.isBatchMode && !LocalPerfCapture.IsActive;
        [MenuItem(StartCommand)]
        private static void StartCapture() { if(CanStart()) LocalPerfCapture.BeginExplicit(); }
        [MenuItem(StopCommand,true)]
        private static bool CanStop()=>EditorApplication.isPlaying && LocalPerfCapture.IsActive;
        [MenuItem(StopCommand)]
        private static void StopCapture()=>LocalPerfCapture.StopExplicit();
    }
}
#endif

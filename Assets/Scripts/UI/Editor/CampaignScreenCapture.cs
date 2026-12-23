#if UNITY_EDITOR
using System.Collections;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using CubeShift.UI;

namespace CubeShift.EditorTools
{
    /// <summary>Optional live-GameView capture for manual desktop/device-layout review; never runs during CI.</summary>
    public static class CampaignScreenCapture
    {
        private const string Command="Tools/Cube Shift/QA/Capture current Game view PNG";
        [MenuItem(Command,true)]
        private static bool MayCapture()=>EditorApplication.isPlaying && !Application.isBatchMode &&
            SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null && !EditorApplication.isPaused;

        [MenuItem(Command)]
        private static void Choose()
        {
            if(!MayCapture()) return;
            MonoBehaviour runner=UnityEngine.Object.FindAnyObjectByType<MainMenuController>();
            if(runner==null) runner=UnityEngine.Object.FindAnyObjectByType<GameplayPauseMenu>();
            if(runner==null) { Debug.LogWarning("Open the Cube Shift menu or a campaign stage to capture it.");return; }
            string path=EditorUtility.SaveFilePanel("Save actual Game view (outside the project)",
                System.Environment.GetFolderPath(System.Environment.SpecialFolder.MyPictures),
                "CubeShift-"+UnityEngine.SceneManagement.SceneManager.GetActiveScene().name+"-"+System.DateTime.Now.ToString("yyyyMMdd-HHmmss"),"png");
            if(string.IsNullOrEmpty(path))return;
            string project=Path.GetFullPath(Path.Combine(Application.dataPath,"..")).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar)+Path.DirectorySeparatorChar;
            if(Path.GetFullPath(path).StartsWith(project,System.StringComparison.OrdinalIgnoreCase))
            {
                EditorUtility.DisplayDialog("Choose another location","Save outside the Unity project so captures are not imported or accidentally committed.","OK");return;
            }
            // WaitForEndOfFrame samples what actually rendered, including ScreenSpaceOverlay controls, unlike Camera.Render.
            runner.StartCoroutine(Capture(path));
        }
        private static IEnumerator Capture(string path)
        {
            yield return null;
            yield return new WaitForEndOfFrame();
            if(!MayCapture()) yield break;
            Texture2D tex=null;
            try
            {
                tex=ScreenCapture.CaptureScreenshotAsTexture();
                if(tex==null || tex.width<1 || tex.height<1) throw new IOException("The active Game view has no rendered texture.");
                File.WriteAllBytes(path,tex.EncodeToPNG());
                Debug.Log("[Cube Shift] Captured live Game view ("+tex.width+" x "+tex.height+"): "+path);
            }
            catch(System.Exception e) { Debug.LogError("[Cube Shift] Capture failed: "+e.Message); }
            finally { if(tex!=null) UnityEngine.Object.Destroy(tex); }
        }
    }
}
#endif

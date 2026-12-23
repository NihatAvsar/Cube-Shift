// Only side effects outside the puzzle are replaced: no prefs, audio output, UI, particles or scene loads.
namespace CubeShift.Audio
{
    public sealed class CubeShiftAudio : UnityEngine.Object
    {
        public static readonly CubeShiftAudio Instance=new();
        public bool GameplayCueReady {get;set;}=true;
        public void PlayUndo()=>global::PresentationFaultPort.Cue("Undo",this);
        public void PlayRoll()=>global::PresentationFaultPort.Cue("Roll",this);
        public void PlayFall()=>global::PresentationFaultPort.Cue("Fall",this);
        public void PlayIce()=>global::PresentationFaultPort.Cue("Ice",this);
        public void PlayReject()=>global::PresentationFaultPort.Cue("Reject",this);
        public void PlayJump()=>global::PresentationFaultPort.Cue("Jump",this);
        public void PlaySwitch()=>global::PresentationFaultPort.Cue("Switch",this);
        public void PlayWin()=>global::PresentationFaultPort.Cue("Win",this);
        public void PlayTurntable()=>global::PresentationFaultPort.Cue("Turntable",this);
        public void PlayFracture()=>global::PresentationFaultPort.Cue("Fracture",this);
    }
}
namespace CubeShift.Core
{
    // Locale preference selection is an external UI preference; LevelData fallbacks are production.
    public static class CampaignLocale { public static bool TestTurkish; public static string T(string en,string tr)=>TestTurkish?tr:en; }
    public static class PresentationSettings{public static bool ReducedEffects {get;set;}}
    public sealed class JuiceEffectsManager : UnityEngine.Object
    {
        public static readonly JuiceEffectsManager Instance=new();
        public bool isActiveAndEnabled {get;set;}=true;
        internal bool GameplayHasDestroyedEmitter {get;set;}
        public void SpawnLandingDust(UnityEngine.Vector3 p)=>global::PresentationFaultPort.Cue("Dust",this);
        public void SpawnTileBreakParticles(UnityEngine.Vector3 p)=>SpawnTileBreakVisualOnly(p);
        public void SpawnButtonPressParticles(UnityEngine.Vector3 p,UnityEngine.Color c)=>SpawnButtonPressVisualOnly(p,c);
        internal void SpawnTileBreakVisualOnly(UnityEngine.Vector3 p)=>global::PresentationFaultPort.Cue("BreakVisual",this);
        internal void SpawnButtonPressVisualOnly(UnityEngine.Vector3 p,UnityEngine.Color c)=>global::PresentationFaultPort.Cue("ButtonVisual",this);
        public void SpawnVictoryConfetti()=>global::PresentationFaultPort.Cue("Confetti",this);
    }
    public sealed class CampaignResultView
    {
        public static CampaignResultView Create(LevelManager manager)=>new();
        public void Hide(){}public void Show(CubeShift.LevelDesign.LevelData data,int stage,int moves,float seconds,int rank,bool best)
        {
            UnityEngine.TestHost.ResultCount++;
            UnityEngine.TestHost.ResultStage=stage;UnityEngine.TestHost.ResultMoves=moves;UnityEngine.TestHost.ResultRank=rank;
            UnityEngine.TestHost.ResultSeconds=seconds;UnityEngine.TestHost.ResultIsBest=best;
        }
    }
}
namespace CubeShift.UI { public static class MainMenuController{public static void RequestAtlasOnArrival(){} } }
namespace TMPro {public class TMP_Text:UnityEngine.Component{public string text;} }

// Circuit pin/beam art is presentation-only. Actual links and tile state live in the
// source-linked binder and tile classes; this adapter never mutates the puzzle.
namespace CubeShift.LevelDesign
{
    // Contact projection itself has independent geometry tests + a native inspection gate.
    public static class CampaignContactShade
    {
        public static void Bind(UnityEngine.Transform parent,CubeShift.Player.PlayerCubeController actor,
            System.Collections.Generic.IReadOnlyList<CubeShift.Tiles.TileBase> tiles,float spacing,UnityEngine.Vector3 origin){}
    }
    public sealed class CircuitFeedbackView : UnityEngine.MonoBehaviour
    {
        internal bool GameplayNativeObjectLost {get;set;}
        public void Initialize(CubeShift.Player.PlayerCubeController player,CubeShift.Core.LevelManager manager,float tileSize){}
        public void Bind<T>(CubeShift.Tiles.TileBase source,T[] targets) where T:CubeShift.Tiles.TileBase{}
        public void Activated(CubeShift.Tiles.TileBase source)=>global::PresentationFaultPort.Cue("CircuitActivated",this);
        public void Rejected(CubeShift.Tiles.TileBase source,RequiredCubeFace needed,CubeShift.Player.CubeFace actual)=>global::PresentationFaultPort.Cue("CircuitRejected",this);
    }
}

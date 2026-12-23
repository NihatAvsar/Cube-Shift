using CubeShift.Core;
using CubeShift.LevelDesign;
using CubeShift.Player;
using CubeShift.Tiles;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace CubeShift.UI
{
    /// <summary>One passive readout for keyboard and touch; only the optional touch pad depends on the platform.</summary>
    [DefaultExecutionOrder(-450)]
    public sealed class MobileGameplayControls : MonoBehaviour
    {
        private static MobileGameplayControls instance;
        private InterfaceViewport view;
        private Canvas canvas;
        private RectTransform body,pad;
        private Button undo;
        private TMP_Text headline,detail,goals;
        private PlayerCubeController player;
        private LevelData lastData;
        private Scene boundScene;
        private bool hasScene;
        private int stage,lastMoves=-1,lastTarget=-1;
        private CubeFace lastFace;
        private bool lastPad, seenFace, hadGoals, wasAtGoal, wasInputReady, cachedTrap, showedTrap;
        private int movesAtProbe=-1,rewindAtProbe=-1;
        private Vector2Int cellAtProbe;
        private LevelObjective previousRequired, previousDone;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap() { if(instance==null)new GameObject("Campaign heads-up display").AddComponent<MobileGameplayControls>(); }
        private void Awake()
        {
            if(instance!=null && instance!=this){ Destroy(gameObject);return; }
            instance=this;DontDestroyOnLoad(gameObject);
        }
        private void OnEnable(){SceneManager.sceneLoaded+=Loaded;CampaignLocale.Changed+=Draw;}
        private void OnDisable(){SceneManager.sceneLoaded-=Loaded;CampaignLocale.Changed-=Draw;}
        private void OnDestroy(){ if(instance==this)instance=null; }
        private void Start()=>Enter(SceneManager.GetActiveScene());
        private void Loaded(Scene s,LoadSceneMode mode)=>Enter(s);
        private void Enter(Scene s)
        {
            if(hasScene && boundScene==s) return;
            hasScene=true;boundScene=s;stage=CampaignTheme.SceneLevel(s.name);
            if(view!=null)view.LayoutChanged-=Draw;
            if(canvas!=null)InterfaceKit.Remove(canvas.transform);
            canvas=null;view=null;body=null;player=null;lastData=null;undo=null;
            if(stage<1) return;
            InterfaceKit.EnsureEventSystem(s);
            // The original scene/prefab binds a decorative LevelText to the manager. Keep the binding valid
            // for editor tooling but do not render two level labels or two raycast surfaces in the player.
            foreach(var text in FindObjectsByType<TMP_Text>(FindObjectsInactive.Exclude))
                if(text.gameObject.scene==s && text.gameObject.name=="LevelText") {text.raycastTarget=false;text.enabled=false;}
            view=InterfaceViewport.Create(transform,"Route HUD",12,out canvas);
            view.LayoutChanged+=Draw;Draw();
        }
        private void Draw()
        {
            if(view==null) return;
            InterfaceKit.Remove(body);
            body=InterfaceKit.Node(view.transform,"Readout");InterfaceKit.Stretch(body);
            bool small=view.Compact; Color accent=CampaignTheme.AccentForChapter(CampaignTheme.ChapterOf(stage));
            float w=small?260:370,h=69;
            var readout=InterfaceKit.Box(body,"Stage readout",0,0,w,h,CampaignTheme.Inset).rectTransform;
            InterfaceKit.Pin(readout,new Vector2(0,1),new Vector2(0,1),8,-8,w,h);
            InterfaceKit.Box(readout,"Chapter edge",-w*.5f+2,0,3,h-8,accent);
            headline=InterfaceKit.Label(readout,"Stage title",stage.ToString("00")+"   /   "+CampaignTheme.ChapterName(CampaignTheme.ChapterOf(stage)),0,21,w-20,23,17,CampaignTheme.Paper,true,TextAlignmentOptions.Left,13);
            detail=InterfaceKit.Label(readout,"Move budget and lower face","",0,0,w-20,22,small?13:15,accent,false,TextAlignmentOptions.Left,12);
            goals=InterfaceKit.Label(readout,"Goal status","",0,-21,w-20,19,12,CampaignTheme.Secondary,false,TextAlignmentOptions.Left,10);
            var notes=InterfaceKit.Button(body,"Field guide",small?"Notes":"Notes  [H]",0,0,small?79:108,44,GameplayPauseMenu.OpenNotes,accent);
            InterfaceKit.Pin(notes.GetComponent<RectTransform>(),Vector2.zero,Vector2.zero,8,8,small?79:108,44);
            GameplayPauseMenu.DisableNavigation(notes);
            undo=InterfaceKit.Button(body,"Undo",small?"Undo":"Undo  [Z]",0,0,small?72:101,44,()=>{if(player!=null&&player.CanUndo)player.UndoLastMove();},accent);
            InterfaceKit.Pin(undo.GetComponent<RectTransform>(),Vector2.zero,Vector2.zero,small?93:123,8,small?72:101,44);
            GameplayPauseMenu.DisableNavigation(undo);
            pad=InterfaceKit.Node(body,"Direction pad");
            InterfaceKit.Pin(pad,new Vector2(1,0),new Vector2(1,0),-8,8,144,144);
            MakeDirection("Up","↑",0,48,Vector2Int.up,accent);
            MakeDirection("Left","←",-48,0,Vector2Int.left,accent);
            MakeDirection("Right","→",48,0,Vector2Int.right,accent);
            MakeDirection("Down","↓",0,-48,Vector2Int.down,accent);
            lastPad=InterfacePreferences.ShouldShowPad;pad.gameObject.SetActive(lastPad);
            lastMoves=lastTarget=movesAtProbe=rewindAtProbe=-1; seenFace=hadGoals=wasInputReady=cachedTrap=showedTrap=false; lastData=null;
            Refresh();
            SyncVisibility();
        }
        private void MakeDirection(string name,string label,float x,float y,Vector2Int direction,Color accent)
        {
            var control=InterfaceKit.Button(pad,name,label,x,y,46,46,null,accent);
            GameplayPauseMenu.DisableNavigation(control);
            // Rolls, blocked turns and falls already have world audio; the direction pad is not a menu click.
            var sound=control.GetComponent<UIAudioFeedback>();if(sound!=null)sound.enabled=false;
            control.gameObject.AddComponent<DirectionHoldButton>().Configure(player,direction);
        }
        private void Update()
        {
            if(view==null) return;
            SyncVisibility();
            if(!body.gameObject.activeSelf)return;
            Refresh();
        }
        internal static void SyncVisibility()
        {
            if(instance==null || instance.body==null)return;
            var lm=LevelManager.Instance;
            bool visible=!GameplayPauseMenu.IsPaused && (lm==null || (!lm.IsTransitioning && !lm.IsLevelComplete));
            if(instance.body.gameObject.activeSelf!=visible)instance.body.gameObject.SetActive(visible);
        }
        private void Refresh()
        {
            if(player==null) player=FindAnyObjectByType<PlayerCubeController>();
            var lm=LevelManager.Instance;
            if(lm==null || player==null)return;
            LevelData data=lm.ActiveLevel;
            if(data!=lastData)
            {
                lastData=data;
                headline.text=stage.ToString("00")+"   /   "+MainMenuController.StageTitle(stage,data);
            }
            if(lm.MoveCount!=lastMoves || lm.RankTargetMoves!=lastTarget || !seenFace || player.BottomFace!=lastFace)
            {
                seenFace=true;lastMoves=lm.MoveCount;lastTarget=lm.RankTargetMoves;lastFace=player.BottomFace;
                detail.text=AtlasText.T("Moves ","Hamle ")+lastMoves+(lastTarget>0?"  /  S "+lastTarget:"")+AtlasText.T("     |     Bottom: ","     |     Alt yüz: ")+RouteNotation.Face(lastFace);
            }
            LevelObjective req=data!=null?data.RequiredObjectives:LevelObjective.None, done=lm.CompletedObjectives;
            bool atGoal=player.CurrentTile is GoalTile;
            bool canStep=player.CanReceiveInput && player.CurrentTile!=null;
            if(canStep && (!wasInputReady || movesAtProbe!=lm.MoveCount || rewindAtProbe!=player.RewindSerial || cellAtProbe!=player.CurrentCell))
            {
                movesAtProbe=lm.MoveCount;rewindAtProbe=player.RewindSerial;cellAtProbe=player.CurrentCell;
                cachedTrap=!player.HasWalkableNeighbor;
            }
            wasInputReady=canStep;
            bool trap=canStep && cachedTrap;
            if(!hadGoals || req!=previousRequired || done!=previousDone || atGoal!=wasAtGoal || trap!=showedTrap)
            {
                hadGoals=true;previousRequired=req;previousDone=done;wasAtGoal=atGoal;showedTrap=trap;
                goals.color=trap?new Color32(255,208,154,255):CampaignTheme.Secondary;
                LevelObjective missing=req&~done;
                goals.text=trap ? AtlasText.T("No open step. Undo or restart.",view.Compact?"Yol kapalı. Geri al veya baştan başla.":"Geçilebilir karo yok. Hamleyi geri al veya yeniden başla.") : missing==LevelObjective.None ? AtlasText.T("Goal ready  /  Reach the marked tile","Çıkış açık  /  İşaretli karoya ulaş")
                    : atGoal ? AtlasText.T("Goal locked: ","Çıkış kilitli: ")+RouteNotation.Remaining(missing)
                    : AtlasText.T("Signals ","Koşullar ")+RouteNotation.Count(req&done)+"/"+RouteNotation.Count(req)+"  /  "+RouteNotation.Remaining(missing);
            }
            bool can=player.CanUndo;
            if(undo.interactable!=can)
            {
                undo.interactable=can;
                if(undo.GetComponentInChildren<TMP_Text>() is TMP_Text label)label.color=can?CampaignTheme.Paper:CampaignTheme.Secondary;
            }
            bool show=InterfacePreferences.ShouldShowPad;
            if(show!=lastPad) {lastPad=show;pad.gameObject.SetActive(show);}
        }
    }
}

using CubeShift.Core;
using CubeShift.LevelDesign;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CubeShift.UI
{
    /// <summary>A passive first-turn card: it never traps input or adds to the player's score. Notes can always be reopened.</summary>
    [DefaultExecutionOrder(-425)]
    public sealed class TutorialOverlay : MonoBehaviour
    {
        private const string Seen="CubeShift.Atlas.v1.TutorialSeen.";
        private static TutorialOverlay instance;
        private static readonly int[] Lessons={1,2,3,5,11,21,26,28,31,41,50};
        private Canvas canvas;
        private InterfaceViewport view;
        private RectTransform card;
        private LevelData source;
        private Scene boundScene;
        private bool hasScene;
        private int stage;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if(instance==null) new GameObject("First-turn notes").AddComponent<TutorialOverlay>();
        }
        private void Awake()
        {
            if(instance!=null && instance!=this){Destroy(gameObject);return;}
            instance=this;DontDestroyOnLoad(gameObject);
        }
        private void OnEnable(){SceneManager.sceneLoaded+=Loaded;CampaignLocale.Changed+=Draw;}
        private void OnDisable(){SceneManager.sceneLoaded-=Loaded;CampaignLocale.Changed-=Draw;}
        private void OnDestroy(){if(instance==this) instance=null;}
        private void Start()=>Enter(SceneManager.GetActiveScene());
        private void Loaded(Scene s,LoadSceneMode m)=>Enter(s);
        private void Clear()
        {
            if(view!=null) view.LayoutChanged-=Draw;
            if(canvas!=null) InterfaceKit.Remove(canvas.transform);
            view=null;canvas=null;card=null;source=null;
        }
        private void Enter(Scene s)
        {
            if(hasScene && boundScene==s) return;
            hasScene=true;boundScene=s;Clear();stage=CampaignTheme.SceneLevel(s.name);
            if(System.Array.IndexOf(Lessons,stage)<0 || CampaignPreferences.GetInt(Seen+stage,0)!=0) return;
            view=InterfaceViewport.Create(transform,"First turn canvas",14,out canvas);
            view.LayoutChanged+=Draw;
            Draw();
        }
        private void Update()
        {
            if(view==null) return;
            var lm=LevelManager.Instance;
            if(lm!=null && (lm.MoveCount>0 || lm.IsLevelComplete))
            {
                CampaignPreferences.SetInt(Seen+stage,1); CampaignPreferences.Save();
                Clear();return;
            }
            if(lm!=null && lm.ActiveLevel!=null && lm.ActiveLevel!=source) Draw();
            SyncVisibility();
        }
        internal static void SyncVisibility()
        {
            if(instance!=null && instance.card!=null && instance.card.gameObject.activeSelf==GameplayPauseMenu.IsPaused)
                instance.card.gameObject.SetActive(!GameplayPauseMenu.IsPaused);
        }
        private void Draw()
        {
            if(view==null) return;
            InterfaceKit.Remove(card);
            var lm=LevelManager.Instance;
            source=lm!=null?lm.ActiveLevel:null;
            LevelData data=source!=null?source:CampaignAtlas.Level(stage);
            bool small=view.Compact;
            float w=small?326:394,h=small?76:70;
            int c=CampaignTheme.ChapterOf(stage);Color accent=CampaignTheme.AccentForChapter(c);
            card=InterfaceKit.Box(view.transform,"First turn card",0,0,w,h,CampaignTheme.Inset).rectTransform;
            InterfaceKit.Pin(card,new Vector2(0,1),new Vector2(0,1),8,-85,w,h);
            InterfaceKit.Box(card,"Pencil line",-w*.5f+2,0,3,h-10,accent);
            InterfaceKit.Label(card,"Note label",stage==1?"HOW TO ROLL":AtlasText.T("FIELD NOTE   /   ","SAHA NOTU   /   ")+stage.ToString("00"),0,h*.5f-13,w-22,20,12,accent,true);
            string touchHelp=InterfacePreferences.ShouldShowPad?AtlasText.T("Swipe once or use the direction pad. Each roll changes the face below.","Kaydırarak ya da yön tuşlarına dokunarak ilerle. Her hamlede alt yüz değişir."):AtlasText.T("Swipe once in a direction to roll. Each move changes the face below.","Bir yöne kaydırarak ilerle. Her hamlede alt yüz değişir.");
            string padHelp=AtlasText.T("Roll with the D-pad or left stick. Each roll changes the face below.","Yön düğmeleri veya sol çubukla ilerle. Her hamlede alt yüz değişir.");
            string text=stage==1?(InterfaceKit.HasGamepad()?padHelp:InterfaceKit.HasTouch()?touchHelp:AtlasText.T("Roll with WASD or arrow keys. Each turn changes the face below.","WASD veya yön tuşlarıyla ilerle. Her hamlede alt yüz değişir.")):
                stage==28?AtlasText.T("The turntable rotates the four side faces clockwise. The bottom face stays put.","Döner tabla dört yan yüzü saat yönünde çevirir. Alt yüz değişmez."):StageHint(stage,data);
            InterfaceKit.Label(card,"First turn hint",text,0,-10,w-22,h-23,15,CampaignTheme.Paper,false,TextAlignmentOptions.Left,12);
            SyncVisibility();
        }
        internal static string StageHint(int n,LevelData data)
        {
            if(data!=null && !string.IsNullOrWhiteSpace(data.PlayerHint)) return data.PlayerHint;
            if(n==1) return AtlasText.T("Roll with WASD, arrow keys or a swipe. Each quarter-turn puts a new face on the floor. Reach the goal diamond.","WASD, yön tuşları veya kaydırmayla ilerle. Her çeyrek dönüşte başka bir yüz tabana gelir. Baklava işaretli çıkışa ulaş.");
            if(n==2) return AtlasText.T("Look at the cube face under the next roll before approaching a marked switch. The route diagram is shown from above.","Düğmeye yaklaşmadan önce sonraki hamlede hangi yüzün alta geleceğine bak. Planda rota üstten görünür.");
            return CampaignTheme.Description(CampaignTheme.ChapterOf(n));
        }
        internal static void ResetSeen()
        {
            for (int i=1;i<=ProgressManager.CampaignLevelCount;i++) CampaignPreferences.DeleteKey(Seen+i);
            CampaignPreferences.Save();
        }
    }
}

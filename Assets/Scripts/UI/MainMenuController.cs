using System.Collections.Generic;
using System.IO;
using CubeShift.Audio;
using CubeShift.Core;
using CubeShift.LevelDesign;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace CubeShift.UI
{
    /// <summary>Campaign front door. MainMenu.unity binds this component directly, not an editor-generated canvas.</summary>
    public sealed class MainMenuController : MonoBehaviour
    {
        private enum Page { Home, Atlas, Settings, Reset }
        private static MainMenuController instance;
        private static bool openAtlasOnce;
        private readonly Dictionary<int,string> routes = new();
        private InterfaceViewport viewport;
        private Canvas canvas;
        private RectTransform sheet, frame;
        private AtlasDiagram backdrop, map;
        private SceneTransitionController transition;
        private readonly List<LevelButtonUI> cards = new();
        private Button primary;
        private Selectable first;
        private TMP_Text detailTitle, detailCopy;
        private int chapter, selected;
        private Page page, settingsReturn;
        private bool storageWarning, protectedStorage;
        private static readonly Color StorageAmber=new Color32(255,204,148,255);

        /// <summary>For the result screen's Level Select action. Ordinary menu visits still open the cover.</summary>
        public static void RequestAtlasOnArrival() => openAtlasOnce = true;

        private void Awake()
        {
            if (instance != null && instance != this) { Destroy(gameObject); return; }
            instance = this;
            DiscoverLevels();
            InterfaceKit.EnsureEventSystem(gameObject.scene,transform);
            if (Camera.main == null)
            {
                var cameraObject = new GameObject("Atlas camera",typeof(Camera),typeof(AudioListener));
                cameraObject.tag="MainCamera";
                var camera=cameraObject.GetComponent<Camera>(); camera.clearFlags=CameraClearFlags.SolidColor;
                camera.backgroundColor=CampaignTheme.Night; camera.orthographic=true;
                camera.cullingMask=0; cameraObject.transform.SetParent(transform,false);
            }

            viewport=InterfaceViewport.Create(transform,"MainMenuCanvas",0,out canvas);
            var back=InterfaceKit.Box(canvas.transform,"Night paper",0,0,0,0,CampaignTheme.Night);
            InterfaceKit.Stretch(back.rectTransform); back.transform.SetAsFirstSibling();
            backdrop=AtlasDiagram.Create(canvas.transform,AtlasDiagram.View.PaperGrid,0,0,1,1,0);
            InterfaceKit.Stretch(backdrop.rectTransform); backdrop.transform.SetSiblingIndex(1);

            var fade=InterfaceKit.Box(canvas.transform,"Scene fade",0,0,1,1,Color.clear);
            InterfaceKit.Stretch(fade.rectTransform); transition=fade.gameObject.AddComponent<SceneTransitionController>();
            selected=ResumeLevel(); chapter=CampaignTheme.ChapterOf(selected);
            page=openAtlasOnce?Page.Atlas:Page.Home; openAtlasOnce=false;
            viewport.LayoutChanged+=Relocalize;
            CampaignLocale.Changed+=Relocalize;
            Draw();
        }
        private void Start()
        {
            CubeShiftAudio.Instance.PlayMusicState(page==Page.Atlas?MusicState.LevelSelect:MusicState.MainMenu);
            InterfaceKit.Focus(first);
        }
        private void OnDestroy()
        {
            if (viewport!=null) viewport.LayoutChanged-=Relocalize;
            CampaignLocale.Changed-=Relocalize;
            if (instance==this) instance=null;
        }
        private void Relocalize()
        {
            string focus=InterfaceKit.FocusKey(sheet);Draw();InterfaceKit.RestoreFocusKey(sheet,focus);
        }
        private void Update()
        {
            if((transition!=null && transition.IsLoading) || !InterfaceInputGuard.Ready) return;
            if(storageWarning!=ProgressManager.IsSessionOnly || protectedStorage!=ProgressManager.PreservedOlderSave)Relocalize();
            InterfaceKit.Navigate(sheet,first);
            if (!InterfaceKit.BackPressed()) return;
            switch (page)
            {
                case Page.Atlas: Go(Page.Home); break;
                case Page.Settings: Go(settingsReturn); break;
                case Page.Reset: Go(Page.Settings); break;
            }
        }
        private void DiscoverLevels()
        {
            for (int i=0;i<SceneManager.sceneCountInBuildSettings;i++)
            {
                string key=Path.GetFileNameWithoutExtension(SceneUtility.GetScenePathByBuildIndex(i));
                int n=CampaignTheme.SceneLevel(key);
                // Diagnostic scenes (or test scenes that contain digits) are never selectable.
                if (n>=1 && n<=ProgressManager.CampaignLevelCount && key=="Level_"+n.ToString("00")) routes[n]=key;
            }
        }
        private int ResumeLevel()
        {
            int n=Mathf.Clamp(ProgressManager.LastPlayedLevel,1,Mathf.Min(ProgressManager.UnlockedLevel,ProgressManager.CampaignLevelCount));
            if (routes.ContainsKey(n)) return n;
            while(n>1 && !routes.ContainsKey(n)) n--;
            return n;
        }
        private int CompletedCount(int c)
        {
            int count=0;
            for (int n=c*10+1;n<=c*10+10;n++) if(routes.ContainsKey(n) && ProgressManager.IsCompleted(n)) count++;
            return count;
        }
        private void Go(Page next)
        {
            if(transition!=null && transition.IsLoading) return;
            if (next==Page.Settings && page!=Page.Reset) settingsReturn=page;
            page=next;
            if (next==Page.Atlas) CubeShiftAudio.Instance.PlayMusicState(MusicState.LevelSelect);
            if (next==Page.Home) CubeShiftAudio.Instance.PlayMusicState(MusicState.MainMenu);
            Draw();
        }
        private void Draw()
        {
            storageWarning=ProgressManager.IsSessionOnly;protectedStorage=ProgressManager.PreservedOlderSave;
            InterfaceKit.Remove(sheet);
            cards.Clear(); primary=null; detailTitle=detailCopy=null; map=null; first=null;
            sheet=InterfaceKit.Node(viewport.transform,page.ToString()); InterfaceKit.Stretch(sheet);
            bool compact=viewport.Compact;
            frame=InterfaceKit.Place(InterfaceKit.Node(sheet,"Drawing frame"),0,0,compact?344:830,compact?554:468);
            backdrop.Set(AtlasDiagram.View.PaperGrid,chapter,null);
            switch(page)
            {
                case Page.Home: Cover(compact);break;
                case Page.Atlas: StageAtlas(compact);break;
                case Page.Settings: Settings(compact);break;
                case Page.Reset: ConfirmReset(compact);break;
            }
            InterfaceKit.Focus(first);
        }
        private static string ChLabel(int c) => AtlasText.T("CIRCUIT  ","DEVRE  ")+CampaignTheme.Roman(c);
        private Color Accent => CampaignTheme.AccentForChapter(chapter);
        private TextMeshProUGUI Text(string id,string value,float x,float y,float w,float h,float size,Color ink,
            bool bold=false,TextAlignmentOptions align=TextAlignmentOptions.Left,float min=0)
            => InterfaceKit.Label(frame,id,value,x,y,w,h,size,ink,bold,align,min);
        private void Line(float x,float y,float w,Color c) => InterfaceKit.Box(frame,"Rule",x,y,w,1,c);
        private void Backplate(float x,float y,float w,float h) => InterfaceKit.Box(frame,"Plate",x,y,w,h,CampaignTheme.Inset);
        private void Cover(bool compact)
        {
            int resume=ResumeLevel(), c=CampaignTheme.ChapterOf(resume);
            var ink=CampaignTheme.AccentForChapter(c);
            int complete=ProgressManager.CountCompleted(ProgressManager.CampaignLevelCount);
            bool mastered=complete>=ProgressManager.CampaignLevelCount;
            string action=mastered?"Revisit atlas":complete==0 && resume==1?"Begin route":AtlasText.T("Continue  /  ","Devam et  /  ")+resume.ToString("00");
            void OpenPrimary() { if(mastered) Go(Page.Atlas); else Load(resume); }
            string title="Cube Shift";
            string total=AtlasText.T(routes.Count==1?"1 playable stage":routes.Count+" playable stages",routes.Count+" oynanabilir bölüm");
            if(compact)
            {
                Backplate(0,0,334,548); Line(0,245,294,ink);
                Text("Imprint",storageWarning?AtlasText.SessionStorageStamp:"FIELD ATLAS    /    PUZZLE SERIES",0,224,290,20,12,storageWarning?StorageAmber:ink,true,TextAlignmentOptions.Left,11);
                AtlasDiagram.Create(frame,AtlasDiagram.View.Seal,0,137,135,135,c);
                Text("Title",title,0,40,292,58,53,CampaignTheme.Paper,true,TextAlignmentOptions.Center);
                Text("Subtitle","Turn the cube. Change the face.\nFind the way home.",0,-11,286,45,16,CampaignTheme.Secondary,false,TextAlignmentOptions.Center);
                first=primary=InterfaceKit.Button(frame,"Continue",action,0,-75,280,50,OpenPrimary,ink,true);
                InterfaceKit.Button(frame,"Atlas","Stage atlas",0,-133,280,46,()=>Go(Page.Atlas),ink);
                InterfaceKit.Button(frame,"Settings","Settings",0,-185,280,44,()=>Go(Page.Settings),ink);
                Text("Progress stamp",complete+" / "+routes.Count+AtlasText.T(" cleared    |    "," tamamlandı    |    ")+CampaignTheme.ChapterCount+AtlasText.T(" circuits"," devre"),0,-238,293,30,13,CampaignTheme.Secondary,true,TextAlignmentOptions.Center);
            }
            else
            {
                Backplate(0,0,802,438); Line(0,188,746,ink);
                Text("Imprint","CUBE SHIFT  /  FIELD ATLAS",0,163,736,22,13,ink,true);
                Text("Edition",storageWarning?AtlasText.SessionStorageStamp:"ORIENTATION STUDIES    /    01",0,163,736,22,12,storageWarning?StorageAmber:CampaignTheme.Secondary,true,TextAlignmentOptions.Right,11);
                AtlasDiagram.Create(frame,AtlasDiagram.View.Seal,211,0,250,250,c);
                InterfaceKit.Box(frame,"Spine",61,-5,1,276,CampaignTheme.Stroke);
                Text("Title",title,-164,70,410,90,72,CampaignTheme.Paper,true,TextAlignmentOptions.Left,58);
                Text("Subtitle","Turn the cube. Change the face.\nFind the way home.",-164,-1,408,67,22,CampaignTheme.Secondary);
                first=primary=InterfaceKit.Button(frame,"Continue",action,-221,-87,290,51,OpenPrimary,ink,true);
                InterfaceKit.Button(frame,"Atlas","Stage atlas",-288,-149,156,45,()=>Go(Page.Atlas),ink);
                InterfaceKit.Button(frame,"Settings","Settings",-130,-149,143,45,()=>Go(Page.Settings),ink);
                Text("Progress stamp",complete+" / "+routes.Count+AtlasText.T(" CLEARED"," TAMAMLANDI"),213,-157,252,24,13,ink,true,TextAlignmentOptions.Center);
                Text("Stage count",total+"    /    "+CampaignTheme.ChapterCount+AtlasText.T(" circuits"," devre"),213,-181,260,22,13,CampaignTheme.Secondary,false,TextAlignmentOptions.Center);
#if !UNITY_WEBGL && !UNITY_ANDROID && !UNITY_IOS
                InterfaceKit.Button(frame,"Quit","Quit",25,-149,72,45,ExitGame,ink,false,true);
#endif
            }
            if (primary!=null) primary.interactable=routes.ContainsKey(resume);
        }
        private void StageAtlas(bool compact)
        {
            CubeShiftAudio.Instance.PreviewChapter(chapter);
            Backplate(0,0,compact?340:812,compact?554:458);
            var ink=Accent;
            int start=chapter*10+1, end=start+9;
            int firstOpen=0;
            if(selected<start || selected>end || !routes.ContainsKey(selected) || !ProgressManager.IsUnlocked(selected)) selected=0;
            for(int n=start;n<=end;n++)
                if(routes.ContainsKey(n) && ProgressManager.IsUnlocked(n)) { firstOpen=n;break; }
            if(selected==0) selected=firstOpen;
            Text("Page title",storageWarning?AtlasText.SessionStorageStamp:AtlasText.T("STAGE ATLAS   /   ","BÖLÜM ATLASI   /   ")+ChLabel(chapter),compact?0:-211,compact?255:198,compact?302:322,22,13,storageWarning?StorageAmber:ink,true,TextAlignmentOptions.Left,11);
            if (!compact) Text("Total cleared",ProgressManager.CountCompleted(ProgressManager.CampaignLevelCount)+" / "+routes.Count+AtlasText.T(" CLEARED"," TAMAMLANDI"),215,198,310,22,13,CampaignTheme.Secondary,true,TextAlignmentOptions.Right);
            float navY=compact?207:148;
            Button prev=InterfaceKit.Button(frame,"Previous chapter","<",compact?-135:-350,navY,43,43,()=>Turn(-1),ink);
            Button next=InterfaceKit.Button(frame,"Next chapter",">",compact?135:-20,navY,43,43,()=>Turn(1),ink);
            prev.interactable=chapter>0; next.interactable=chapter<CampaignTheme.ChapterCount-1;
            Text("Chapter name",CampaignTheme.ChapterName(chapter),compact?0:-185,navY,compact?218:258,45,compact?26:32,CampaignTheme.Paper,true,TextAlignmentOptions.Center,18);
            Text("Chapter progress",start.ToString("00")+" - "+end.ToString("00")+"    /    "+CompletedCount(chapter)+AtlasText.T(" of 10 cleared"," / 10 tamamlandı"),compact?0:-184,compact?172:104,compact?285:360,24,15,CampaignTheme.Secondary,false,TextAlignmentOptions.Center);

            for(int index=0;index<10;index++)
            {
                int number=start+index;
                int cols=compact?2:5;
                int row=index/cols,col=index%cols;
                float x=compact?-79+col*158:-336+col*75, y=compact?136-row*48:36-row*81;
                float w=compact?150:69,h=compact?44:72;
                BuildCard(number,x,y,w,h,compact);
            }
            if(compact)
            {
                Line(0,-85,308,CampaignTheme.Stroke);
                map=AtlasDiagram.Create(frame,AtlasDiagram.View.Route,-97,-140,99,86,chapter);
                detailTitle=Text("Selected route","",56,-117,183,36,19,CampaignTheme.Paper,true,TextAlignmentOptions.Left,14);
                detailCopy=Text("Route record","",56,-159,183,61,14,CampaignTheme.Secondary,false,TextAlignmentOptions.Left,12);
                primary=InterfaceKit.Button(frame,"Start selected","Start stage",0,-206,299,45,StartSelected,ink,true);
                first=InterfaceKit.Button(frame,"Back","Back to cover",-77,-253,145,40,()=>Go(Page.Home),ink,false,true);
                InterfaceKit.Button(frame,"Settings","Settings",77,-253,145,40,()=>Go(Page.Settings),ink);
            }
            else
            {
                Text("Layout key","Select a stage to inspect its route.",-184,-115,354,34,15,CampaignTheme.Secondary);
                first=InterfaceKit.Button(frame,"Back","Back to cover",-279,-174,176,45,()=>Go(Page.Home),ink,false,true);
                InterfaceKit.Button(frame,"Settings","Settings",-103,-174,158,45,()=>Go(Page.Settings),ink);
                InterfaceKit.Box(frame,"Atlas spine",33,-18,1,365,CampaignTheme.Stroke);
                Text("Route label","ROUTE PLATE   /   TOP VIEW",211,144,298,23,12,ink,true);
                map=AtlasDiagram.Create(frame,AtlasDiagram.View.Route,217,55,282,133,chapter);
                detailTitle=Text("Selected route","",217,-42,298,43,25,CampaignTheme.Paper,true,TextAlignmentOptions.Left,18);
                detailCopy=Text("Route record","",217,-94,298,67,16,CampaignTheme.Secondary,false,TextAlignmentOptions.Left,13);
                primary=InterfaceKit.Button(frame,"Start selected","Start stage",217,-174,298,48,StartSelected,ink,true);
            }
            Preview(false);
            if(selected>0)
            {
                foreach(var card in cards) if(card.LevelNumber==selected) { first=card.GetComponent<Button>();break; }
            }
            else if(next.interactable) first=next;
            else if(prev.interactable) first=prev;
        }
        private void BuildCard(int n,float x,float y,float w,float h,bool slim)
        {
            bool available=routes.ContainsKey(n), locked=!available || !ProgressManager.IsUnlocked(n);
            Image bg=InterfaceKit.Box(frame,"Stage "+n.ToString("00"),x,y,w,h,CampaignTheme.Panel,true);
            Button b=bg.gameObject.AddComponent<GuardedButton>(); b.targetGraphic=bg; b.transition=Selectable.Transition.None;
            var fx=bg.gameObject.AddComponent<UIButtonAnimator>();
            var number=InterfaceKit.Label(bg.transform,"Number","",slim?-44:0,slim?0:9,slim?48:w-4,slim?h:35,slim?21:24,CampaignTheme.Paper,true,TextAlignmentOptions.Center);
            var status=InterfaceKit.Label(bg.transform,"State","",slim?24:0,slim?0:-17,slim?83:w-3,slim?h:22,12f,CampaignTheme.Secondary,true,TextAlignmentOptions.Center,10.5f);
            var card=bg.gameObject.AddComponent<LevelButtonUI>();
            card.Bind(b,bg,number,status,null,fx);
            card.Configure(n,locked,ProgressManager.IsCompleted(n),ProgressManager.GetStars(n),n==ResumeLevel());
            if(!available) status.text=AtlasText.T("NOT IN BUILD","YÜKLÜ DEĞİL");
            int captured=n;
            b.onClick.AddListener(()=>{ selected=captured; Preview(true); });
            cards.Add(card);
        }
        private void Preview(bool sound)
        {
            foreach(var card in cards) card.SetSelected(card.LevelNumber==selected);
            bool ready=selected>0 && routes.ContainsKey(selected) && ProgressManager.IsUnlocked(selected);
            LevelData data=ready?CampaignAtlas.Level(selected):null;
            if(map!=null) map.Set(ready?AtlasDiagram.View.Route:AtlasDiagram.View.Seal,chapter,data);
            if(detailTitle!=null) detailTitle.text=ready?StageTitle(selected,data):AtlasText.T("Circuit locked","Devre kilitli");
            if(detailCopy!=null)
            {
                if(!ready) detailCopy.text=chapter==0?AtlasText.T("No playable stage in this build.","Bu sürümde oynanabilir bölüm yok."):AtlasText.T("Clear stage "+(chapter*10).ToString("00")+" to enter this circuit.","Bu devreyi açmak için "+(chapter*10)+". bölümü tamamla.");
                else if(ProgressManager.IsCompleted(selected))
                {
                    int stars=ProgressManager.GetStars(selected);
                    if(stars<=0)
                    {
                        string text=AtlasText.T("Original route cleared. Replay to set an Atlas rank.","Eski rota tamamlandı. Atlas derecesi için yeniden oyna.");
                        if(!viewport.Compact && ProgressManager.HasLegacyRecord(selected))
                        {
                            int oldGrade=ProgressManager.GetLegacyStars(selected),oldMoves=ProgressManager.GetLegacyBestMoves(selected);
                            float oldTime=ProgressManager.GetLegacyBestTime(selected);
                            var pieces=new List<string>(3);
                            if(oldGrade>0) pieces.Add(AtlasText.T("rank ","derece ")+CampaignTheme.Rank(oldGrade));
                            if(oldMoves>0) pieces.Add(oldMoves+AtlasText.T(" moves"," hamle"));
                            if(oldTime>0) pieces.Add(AtlasText.Seconds(oldTime));
                            if(pieces.Count>0) text+=AtlasText.T("\nOriginal best: ","\nEski rekor: ")+string.Join(" / ",pieces);
                        }
                        detailCopy.text=text;
                    }
                    else
                    {
                        int best=ProgressManager.GetBestMoves(selected);
                        float time=ProgressManager.GetBestTime(selected);
                        detailCopy.text=AtlasText.T("Atlas rank ","Atlas derecesi: ")+CampaignTheme.Rank(stars)+(best>0?AtlasText.T("   /   "+best+" best moves","   /   En iyi: "+best+" hamle"):"")
                            +(time>0?AtlasText.T("\nBest time: ","\nEn iyi süre: ")+AtlasText.Seconds(time):"");
                    }
                }
                else detailCopy.text=(data!=null && data.ParMoves>0?AtlasText.T("S target: "+data.ParMoves+" moves\n","S hedefi: "+data.ParMoves+" hamle\n"):"")+AtlasText.T("Time does not affect rank.","Süre dereceyi etkilemez.");
            }
            if(primary!=null)
            {
                primary.interactable=ready;
                InterfaceKit.SetLabel(primary,ready?AtlasText.T("Enter stage  "+selected.ToString("00"),selected+". bölüme gir"):"Locked");
            }
            if(sound && ready) CubeShiftAudio.Instance.PlayUISelect();
        }
        internal static string StageTitle(int n,LevelData data)
        {
            if(data==null || string.IsNullOrWhiteSpace(data.DisplayName) || data.DisplayName==data.LevelName) return AtlasText.T("Stage ","Bölüm ")+n.ToString("00");
            return data.DisplayName;
        }
        private void Turn(int delta)
        {
            chapter=Mathf.Clamp(chapter+delta,0,CampaignTheme.ChapterCount-1);
            selected=CampaignTheme.ChapterOf(ResumeLevel())==chapter?ResumeLevel():0; Draw();
        }
        private void StartSelected() => Load(selected);
        private void Load(int level)
        {
            if(level<1 || !ProgressManager.IsUnlocked(level) || !routes.TryGetValue(level,out string name)) return;
            // Actual level start (not clicking or navigating the atlas) owns progress persistence.
            if(transition.IsLoading) return;
            var gate=sheet.gameObject.AddComponent<CanvasGroup>(); gate.interactable=false;
            transition.LoadScene(name);
        }
        private void Settings(bool compact)
        {
            float w=compact?332:588, h=compact?548:432;
            Backplate(0,0,w,h);
            Text("Section","FIELD SETTINGS",0,compact?238:182,w-40,22,13,Accent,true);
            Text("Title","Settings",0,compact?197:145,w-40,52,39,CampaignTheme.Paper,true);
            var root=InterfaceKit.Place(InterfaceKit.Node(frame,"Preferences"),0,compact?0:-13,w,h);
            first=InterfacePreferences.Draw(root,w-42,Accent,compact);
            float y=compact?-231:-178, buttonW=compact?141:207;
            InterfaceKit.Button(frame,"Reset","Reset progress",-(buttonW+8)*.5f,y,buttonW,44,()=>Go(Page.Reset),new Color32(250,162,150,255));
            InterfaceKit.Button(frame,"Close","Back",(buttonW+8)*.5f,y,buttonW,44,()=>Go(settingsReturn),Accent,true,true);
        }
        private void ConfirmReset(bool compact)
        {
            float w=compact?330:548;
            Backplate(0,0,w,compact?338:315);
            Text("Warning label","SAVE FILE   /   CONFIRMATION",0,119,w-44,26,13,new Color32(250,162,150,255),true);
            Text("Title","Erase progress?",0,66,w-44,60,33,CampaignTheme.Paper,true,TextAlignmentOptions.Left,28);
            string consequences=protectedStorage?AtlasText.T("This clears progress in this session only. The older device save stays protected.","Yalnızca bu oturumdaki ilerleme silinir. Eski cihaz kaydı korunur."):
                storageWarning?AtlasText.T("This clears progress in this session. Device storage is unavailable; a disk copy may remain.","Bu oturumdaki ilerleme silinir. Depolama kullanılamıyor; cihazdaki eski kopya kalabilir."):
                "Unlocked stages, ranks and personal records on this device will be erased. Your audio and display settings stay as they are.";
            Text("Reset consequences",consequences,0,-11,w-44,94,17,CampaignTheme.Secondary);
            float bw=(w-54)/2;
            first=InterfaceKit.Button(frame,"Cancel reset","Keep progress",-(bw+8)*.5f,-107,bw,47,()=>Go(Page.Settings),Accent,true,true);
            InterfaceKit.Button(frame,"Erase","Erase save",(bw+8)*.5f,-107,bw,47,()=>{
                ProgressManager.ResetProgress(); TutorialOverlay.ResetSeen(); selected=1;chapter=0;
                settingsReturn=Page.Home;Go(Page.Home);
            },new Color32(250,162,150,255));
        }
        private static void ExitGame()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying=false;
#else
            Application.Quit();
#endif
        }
    }
}

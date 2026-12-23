using CubeShift.Core;
using CubeShift.Cameras;
using CubeShift.LevelDesign;
using CubeShift.Player;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace CubeShift.UI
{
    [DefaultExecutionOrder(-500)]
    public sealed class GameplayPauseMenu : MonoBehaviour
    {
        private enum Tab { Pause, Notes, Checklist, Guide, PersonalRoute, Survey, Settings, Restart }
        private static GameplayPauseMenu instance;
        public static bool IsPaused => instance!=null && instance.paused;
        private Canvas canvas;
        private InterfaceViewport view;
        private RectTransform panel, frame;
        private Button pauseButton;
        private Selectable modalDefault;
        private GameObject dim;
        private Scene boundScene;
        private bool hasScene;
        private int stage;
        private bool paused, notesFromPlay, requireShortcutRelease;
        private bool hasFocus=true, suspended, surveyUnavailable, peeking;
        private readonly SurveyPeekLatch peekLatch=new();
        private int guidePage, savedBoundary;
        private PersonalRouteRecord savedRoute;
        private float previousTimeScale=1;
        private Tab tab;
        private Color Accent=>CampaignTheme.AccentForChapter(CampaignTheme.ChapterOf(stage));
        private static LevelManager Manager=>LevelManager.Instance;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if(instance!=null) return;
            var go=new GameObject("GameplayPauseMenu");
            go.AddComponent<GameplayPauseMenu>();
        }
        private void Awake()
        {
            if(instance!=null && instance!=this){Destroy(gameObject);return;}
            instance=this; DontDestroyOnLoad(gameObject);
        }
        private void OnEnable(){SceneManager.sceneLoaded+=Loaded;CampaignLocale.Changed+=Relocalize;}
        private void OnDisable()
        {
            SceneManager.sceneLoaded-=Loaded;CampaignLocale.Changed-=Relocalize;
            EndSurvey();peeking=false;peekLatch.Reset();savedRoute=null;
            if(paused)
            {
                FindAnyObjectByType<PlayerCubeController>()?.CancelBufferedInput();
                Time.timeScale=previousTimeScale;paused=false;
                InterfaceKit.Remove(panel);panel=null;frame=null;
                if(dim!=null)dim.SetActive(false);
            }
        }
        private void OnDestroy() { if(instance==this) instance=null; }
        private void Start()=>Enter(SceneManager.GetActiveScene());
        // Mobile backgrounding never leaves a rolling cube or a timing record running unattended.
        private void OnApplicationFocus(bool focused)
        {
            hasFocus=focused;
            if(!focused)
            {
                requireShortcutRelease=true;
                if(peeking)PromotePeek(Tab.Pause);
                peekLatch.Reset();
            }
        }
        private void OnApplicationPause(bool value)
        {
            suspended=value;
            if(value)
            {
                requireShortcutRelease=true;
                if(peeking)PromotePeek(Tab.Pause);
                peekLatch.Reset();
            }
            if(value && Application.isMobilePlatform && !paused && view!=null)Pause();
        }
#if UNITY_EDITOR
        public void RehearsePeekInterruptionForQA(bool suspend)
        {
            if(!Application.isBatchMode)throw new System.InvalidOperationException("Isolated batch session only.");
            if(suspend){OnApplicationPause(true);OnApplicationPause(false);}
            else{OnApplicationFocus(false);OnApplicationFocus(true);}
        }
#endif
        private void Loaded(Scene s,LoadSceneMode mode)=>Enter(s);
        private void Enter(Scene s)
        {
            if(hasScene && boundScene==s) return;
            EndSurvey();peeking=false;peekLatch.Reset();savedRoute=null;surveyUnavailable=false;
            hasScene=true;boundScene=s;
            if(view!=null) view.LayoutChanged-=Layout;
            if(canvas!=null) InterfaceKit.Remove(canvas.transform);
            canvas=null;view=null;panel=null;frame=null;pauseButton=null;dim=null;
            if(paused) Time.timeScale=previousTimeScale;
            requireShortcutRelease=true;
            paused=false;stage=CampaignTheme.SceneLevel(s.name);
            if(stage<1)return;
            InterfaceKit.EnsureEventSystem(s);
            view=InterfaceViewport.Create(transform,"Pause canvas",80,out canvas);
            view.LayoutChanged+=Layout;
            pauseButton=InterfaceKit.Button(view.transform,"Pause","Pause",0,0,72,44,Pause,Accent);
            DisableNavigation(pauseButton);
            InterfaceKit.Pin(pauseButton.GetComponent<RectTransform>(),Vector2.one,Vector2.one,-8,-8,72,44);
            // Full-bleed blocker lives under the safe-area container; interactive controls stay inside it.
            var blocker=InterfaceKit.Box(canvas.transform,"Modal shade",0,0,1,1,new Color32(4,10,16,226),true);
            dim=blocker.gameObject; InterfaceKit.Stretch(blocker.rectTransform); blocker.transform.SetAsFirstSibling();
            dim.SetActive(false);
        }
        internal static void DisableNavigation(Selectable s)
        {
            var n=s.navigation; n.mode=Navigation.Mode.None;s.navigation=n;
        }
        private void Update()
        {
            if(view==null) return;
            bool finished=Manager==null || Manager.IsTransitioning || Manager.IsLevelComplete;
            if(finished)
            {
                if(peeking)Resume();
                peekLatch.Reset();
            }
            if(pauseButton!=null && pauseButton.gameObject.activeSelf!=(!paused && !finished))
                pauseButton.gameObject.SetActive(!paused && !finished);
            if(finished)return;
            if(!hasFocus || suspended || !InterfaceInputGuard.Ready)
            {
                if(peeking)PromotePeek(Tab.Pause);
                peekLatch.Reset();return;
            }
            bool pausePressed=InterfaceKit.PausePressed(),notesPressed=InterfaceKit.NotesPressed();
            if(peeking)
            {
                // A sticky modal owns itself; the release of a former peek must never close it.
                if(pausePressed || notesPressed || !CameraFollow.IsSurveying)
                {
                    PromotePeek(notesPressed&&!pausePressed?Tab.Notes:Tab.Pause);return;
                }
                var action=InterfaceKit.ReadPeek(peekLatch);
                if(action==SurveyPeekLatch.Action.Release){Resume();return;}
                if(action==SurveyPeekLatch.Action.Interrupted)PromotePeek(Tab.Pause);
                return; // no Tab navigation or submit targets on a held peek
            }
            if(requireShortcutRelease)
            {
                if(InterfaceKit.ModalShortcutHeld()){peekLatch.Reset();return;}
                requireShortcutRelease=false;
            }
            if(paused)
            {
                peekLatch.Reset();InterfaceKit.Navigate(panel,modalDefault);
                if(pausePressed)Back();
                else if(notesPressed && tab==Tab.Notes)Back();
                return;
            }
            // Pause/Notes win simultaneous edges. A held peek button must return to neutral
            // after that modal closes, not open the camera behind the player's chosen menu.
            if(pausePressed){Pause();return;}
            if(notesPressed){OpenNotes();return;}
            if(Time.timeScale<=0){peekLatch.Reset();return;}
            if(InterfaceKit.ReadPeek(peekLatch)==SurveyPeekLatch.Action.Open)Begin(Tab.Survey,true);
        }
        private void Layout(){ if(paused)Relocalize(); }
        private void Relocalize()
        {
            if(pauseButton!=null)InterfaceKit.SetLabel(pauseButton,"Pause");
            if(!paused || view==null)return;
            string key=InterfaceKit.FocusKey(panel);DrawModal();InterfaceKit.RestoreFocusKey(panel,key);
        }
        public void Pause()=>Begin(Tab.Pause);
        public static void OpenNotes() { if(instance!=null) instance.Begin(Tab.Notes); }
        private void Begin(Tab start,bool openPeek=false)
        {
            if(paused || view==null || Manager==null || Manager.IsTransitioning || Manager.IsLevelComplete)
            {if(openPeek)peekLatch.Reset();return;}
            if(!openPeek)peekLatch.Reset();
            // A modal can open and close within one frame; invalidate every pending movement edge now.
            FindAnyObjectByType<PlayerCubeController>()?.CancelBufferedInput();
            previousTimeScale=Time.timeScale>0?Time.timeScale:1;
            paused=true; Time.timeScale=0;notesFromPlay=start==Tab.Notes;
            requireShortcutRelease|=InterfaceKit.ModalShortcutHeld();
            tab=start;peeking=openPeek;if(pauseButton!=null)pauseButton.gameObject.SetActive(false);
            MobileGameplayControls.SyncVisibility();TutorialOverlay.SyncVisibility();
            // A quick peek is deliberately top-down so a nearby face-lock pip cannot hide
            // behind the resting cube. The sticky Survey's own entry and projection toggle
            // remain unchanged; this camera's saved play pose is restored on every exit.
            if(openPeek && (!CameraFollow.TrySetSurvey(true) ||
                (!CameraFollow.SurveyIsPlan && !CameraFollow.ToggleSurveyPlan()) || !CameraFollow.SurveyIsPlan))
            {
                // A degenerate/unsupported plan fit must not leave time paused or an iso
                // camera stuck. End the same owned survey and require another fresh edge.
                Resume();return;
            }
            DrawModal();
        }
        private void PromotePeek(Tab destination)
        {
            if(!peeking || !paused)return;
            if(view==null || dim==null || Manager==null || Manager.IsTransitioning || Manager.IsLevelComplete)
            {Resume();return;}
            EndSurvey();peeking=false;peekLatch.Reset();notesFromPlay=false;
            FindAnyObjectByType<PlayerCubeController>()?.CancelBufferedInput();
            requireShortcutRelease=true;
            tab=destination;
            DrawModal();
        }
        public void Resume()
        {
            if(!paused) return;
            EndSurvey();peeking=false;peekLatch.Reset();savedRoute=null;
            FindAnyObjectByType<PlayerCubeController>()?.CancelBufferedInput();
            paused=false;Time.timeScale=previousTimeScale;
            requireShortcutRelease|=InterfaceKit.ModalShortcutHeld();
            MobileGameplayControls.SyncVisibility();TutorialOverlay.SyncVisibility();
            InterfaceKit.Remove(panel);panel=null;frame=null;if(dim!=null)dim.SetActive(false);
            if(pauseButton!=null)pauseButton.gameObject.SetActive(true);
            if(EventSystem.current!=null)EventSystem.current.SetSelectedGameObject(null);
        }
        public void ExitToMainMenu()
        {
            Resume();
            MainMenuController.RequestAtlasOnArrival();
            if(Manager!=null)Manager.LoadMainMenu();else SceneManager.LoadScene("MainMenu");
        }
        private void Back()
        {
            if(tab==Tab.Survey){EndSurvey();tab=Tab.Pause;DrawModal();return;}
            if(tab==Tab.PersonalRoute){savedRoute=null;tab=Tab.Guide;DrawModal();return;}
            if(tab==Tab.Checklist || tab==Tab.Guide) {tab=Tab.Notes;DrawModal();return;}
            if(tab==Tab.Pause || (tab==Tab.Notes&&notesFromPlay)) Resume();
            else {tab=Tab.Pause;DrawModal();}
        }
        private void OpenSurvey()
        {
            if(!paused || tab!=Tab.Pause)return;
            if(!CameraFollow.TrySetSurvey(true)){surveyUnavailable=true;DrawModal();return;}
            tab=Tab.Survey;DrawModal();
        }
        private void EndSurvey()
        {
            if(paused && tab==Tab.Survey && CameraFollow.IsSurveying)CameraFollow.TrySetSurvey(false);
        }
        private void Show(Tab t){tab=t;notesFromPlay=false;DrawModal();}
        private void DrawModal()
        {
            InterfaceKit.Remove(panel);dim.SetActive(true);
            // Survey blocks clicks but must not dim the physical board it is designed to show.
            dim.GetComponent<Image>().color=tab==Tab.Survey?Color.clear:new Color32(4,10,16,226);
            panel=InterfaceKit.Node(view.transform,"Modal "+tab);InterfaceKit.Stretch(panel);
            bool small=view.Compact;
            if(tab==Tab.Survey){modalDefault=DrawSurvey(small);InterfaceKit.Focus(modalDefault);return;}
            float w=small?332:((tab==Tab.Notes || tab==Tab.PersonalRoute)?764:526), h=small?548:430;
            frame=InterfaceKit.Box(panel,"Sheet",0,0,w,h,CampaignTheme.Inset,true).rectTransform;
            var header=InterfaceKit.Label(frame,"Eyebrow",AtlasText.T("FIELD ATLAS    /    ","SAHA ATLASI    /    ")+CampaignLocale.Upper(CampaignTheme.ChapterName(CampaignTheme.ChapterOf(stage))),
                0,h*.5f-26,w-42,22,13,Accent,true);
            InterfaceKit.Box(frame,"Rule",0,h*.5f-43,w-42,1,Accent);
            Selectable first=null;
            switch(tab)
            {
                case Tab.Pause:
                    var data=Manager!=null?Manager.ActiveLevel:null;
                    InterfaceKit.Label(frame,"Paused","Paused",0,h*.5f-87,w-42,63,39,CampaignTheme.Paper,true);
                    InterfaceKit.Label(frame,"Paused stage",AtlasText.T("Stage ","Bölüm ")+stage.ToString("00")+"   /   "+MainMenuController.StageTitle(stage,data),0,h*.5f-135,w-42,45,17,CampaignTheme.Secondary,false,TextAlignmentOptions.Left,14);
                    float y=small?55:37, step=small?52:44,bw=w-48,bh=small?45:39;
                    first=InterfaceKit.Button(frame,"Resume","Resume",0,y,bw,bh,Resume,Accent,true);
                    InterfaceKit.Button(frame,"Notes","Route notes",0,y-step,bw,bh,()=>Show(Tab.Notes),Accent);
                    var survey=InterfaceKit.Button(frame,"Survey",surveyUnavailable?AtlasText.T("Survey unavailable","Genel görünüm kullanılamıyor"):AtlasText.T("Survey board","Tahtanın genel görünümü"),
                        0,y-step*2,bw,bh,OpenSurvey,Accent);survey.interactable=!surveyUnavailable;
                    InterfaceKit.Button(frame,"Settings","Settings",0,y-step*3,bw,bh,()=>Show(Tab.Settings),Accent);
                    InterfaceKit.Button(frame,"Restart","Restart stage",0,y-step*4,bw,bh,()=>Show(Tab.Restart),Accent);
                    InterfaceKit.Button(frame,"Atlas","Stage atlas",0,y-step*5,bw,bh,ExitToMainMenu,Accent,false,true);
                    break;
                case Tab.Settings:
                    InterfaceKit.Label(frame,"Settings","Settings",0,h*.5f-79,w-43,52,36,CampaignTheme.Paper,true);
                    var controls=InterfaceKit.Place(InterfaceKit.Node(frame,"Preferences"),0,small?0:-14,w,h);
                    first=InterfacePreferences.Draw(controls,w-46,Accent,small);
                    InterfaceKit.Button(frame,"Back","Back to pause",0,-h*.5f+36,w-44,45,Back,Accent,true,true);
                    break;
                case Tab.Notes:
                    first=DrawNotes(small,w,h);break;
                case Tab.Checklist:
                    first=DrawChecklist(w,h);break;
                case Tab.Guide:
                    first=DrawGuide(w,h);break;
                case Tab.PersonalRoute:
                    first=DrawSavedRoute(small,w,h);break;
                case Tab.Restart:
                    InterfaceKit.Label(frame,"Restart heading","Restart this stage?",0,73,w-44,73,34,CampaignTheme.Paper,true,TextAlignmentOptions.Left,27);
                    InterfaceKit.Label(frame,"Restart help","This attempt will start again from its first tile. Unlocked stages and saved records stay intact.",0,-7,w-44,93,18,CampaignTheme.Secondary);
                    first=InterfaceKit.Button(frame,"Keep playing","Keep playing",0,-90,w-44,45,Resume,Accent,true,true);
                    InterfaceKit.Button(frame,"Confirm restart","Restart stage",0,-145,w-44,43,()=>{ Resume();Manager?.RestartLevel(); },new Color32(249,166,150,255));
                    break;
            }
            modalDefault=first;InterfaceKit.Focus(first);
        }
        private Selectable DrawSurvey(bool small)
        {
            // The board fitter budgets 54+6 units above, 50+6 below and 8 units laterally inside Screen.safeArea.
            Color bar=new Color32(13,27,35,230);
            RectTransform Strip(string name,bool top,float h)
            {
                var s=InterfaceKit.Box(panel,name,0,0,0,h,bar).rectTransform;
                s.anchorMin=new Vector2(0,top?1:0);s.anchorMax=new Vector2(1,top?1:0);
                s.pivot=new Vector2(.5f,top?1:0);s.anchoredPosition=Vector2.zero;s.sizeDelta=new Vector2(0,h);
                return s;
            }
            var top=Strip("Survey heading strip",true,54);
            var bottom=Strip("Survey return strip",false,50);
            InterfaceKit.Label(top,"Survey heading",AtlasText.T("Board survey","Tahtanın genel görünümü"),0,9,small?340:690,25,
                18,CampaignTheme.Paper,true,TextAlignmentOptions.Center,15);
            string Status()
            {
                string mode=CameraFollow.SurveyIsPlan?AtlasText.T("Top view","Üstten görünüm"):AtlasText.T("Isometric","İzometrik");
                return AtlasText.T("Paused  /  ","Oyun durdu  /  ")+mode+"    •    "+AtlasText.T("Stage ","Bölüm ")+stage.ToString("00");
            }
            string Alternative()=>CameraFollow.SurveyIsPlan?AtlasText.T("Isometric view","İzometrik görünüm"):AtlasText.T("Top view","Üstten görünüm");
            var status=InterfaceKit.Label(top,"Survey status",Status(),0,-12,small?340:690,20,13,Accent,false,TextAlignmentOptions.Center,11);
            if(peeking)
            {
                string hint=peekLatch.Owner==SurveyPeekLatch.Origin.Keyboard?
                    AtlasText.T("Top view / release Tab to play","Üstten görünüm / dönmek için Tab'ı bırak"):
                    AtlasText.T("Top view / release RB/R1 to play","Üstten görünüm / dönmek için RB/R1'i bırak");
                InterfaceKit.Label(bottom,"Peek release",hint,0,0,small?322:660,45,17,CampaignTheme.Paper,true,TextAlignmentOptions.Center,13);
                if(EventSystem.current!=null)EventSystem.current.SetSelectedGameObject(null);
                return null;
            }
            float bw=small?140:184,x=(bw+8)*.5f;
            Button projection=null;
            projection=InterfaceKit.Button(bottom,"Survey projection",Alternative(),-x,0,bw,42,()=>
            {
                if(!paused || tab!=Tab.Survey)return;
                CameraFollow.ToggleSurveyPlan();InterfaceKit.SetLabel(projection,Alternative());status.text=Status();
            },Accent);
            return InterfaceKit.Button(bottom,"Leave survey",AtlasText.T("Back to pause","Duraklama menüsü"),x,0,bw,42,Back,Accent,true,true);
        }

        private Selectable DrawGuide(float w,float h)
        {
            var data=Manager!=null?Manager.ActiveLevel:CampaignAtlas.Level(stage);
            var entries=FieldKey.Read(data);int pages=Mathf.Max(1,(entries.Count+2)/3);
            guidePage=Mathf.Clamp(guidePage,0,pages-1);
            float top=h*.5f;bool small=view.Compact;
            InterfaceKit.Label(frame,"Guide heading",AtlasText.T("Field guide","Oyun rehberi"),0,top-75,w-44,52,32,CampaignTheme.Paper,true);
            float pagerY=top-121;
            var prev=InterfaceKit.Button(frame,"Previous guide page","<",-w*.5f+46,pagerY,44,40,()=>{guidePage--;DrawModal();},Accent);
            var next=InterfaceKit.Button(frame,"Next guide page",">",w*.5f-46,pagerY,44,40,()=>{guidePage++;DrawModal();},Accent);
            prev.interactable=guidePage>0;next.interactable=guidePage<pages-1;
            string caption=guidePage==0?AtlasText.T("Controls","Kontroller"):AtlasText.T("Tiles","Karolar");
            InterfaceKit.Label(frame,"Guide page",caption+"   "+(guidePage+1)+" / "+pages,0,pagerY,w-150,29,16,Accent,true,TextAlignmentOptions.Center,13);
            for(int i=0;i<3 && guidePage*3+i<entries.Count;i++)
            {
                var note=entries[guidePage*3+i];
                float y=top-(small?172:159)-i*(small?91:70);
                InterfaceKit.Label(frame,"Key title "+i,note.Title,0,y,w-46,24,16,Accent,true);
                InterfaceKit.Label(frame,"Key description "+i,note.Body,0,y-(small?38:29),w-46,small?56:40,small?15:16,
                    CampaignTheme.Paper,false,TextAlignmentOptions.Left,small?12:13);
            }
            bool available=PersonalRouteNotebook.TryRead(data,out _);
            float lowerWidth=small?w-44:(w-58)*.5f, lowerX=small?0:(lowerWidth+10)*.5f;
            // This is always clearly labelled, but a route is exposed only after the player legitimately records one
            // for the exact authored layout. Legacy clears, migrated scores and unstarted stages reveal no moves.
            var best=InterfaceKit.Button(frame,"My best route",available?AtlasText.T("My best route","En iyi rotam"):AtlasText.T("No recorded route yet","Henüz kayıtlı rota yok"),
                -lowerX,small?-184:-top+32,lowerWidth,43,OpenSavedRoute,Accent);
            best.interactable=available;
            var close=InterfaceKit.Button(frame,"Back from key","Back to route notes",lowerX,-top+32,lowerWidth,43,Back,Accent,true,true);
            return next.interactable?next:prev.interactable?prev:available?best:close;
        }

        private void OpenSavedRoute()
        {
            if(!paused || tab!=Tab.Guide || Manager==null ||
                !PersonalRouteNotebook.TryRead(Manager.ActiveLevel,out savedRoute)){savedRoute=null;return;}
            savedBoundary=0;tab=Tab.PersonalRoute;DrawModal();
        }
        private Selectable DrawSavedRoute(bool compact,float w,float h)
        {
            if(savedRoute==null || Manager==null || Manager.ActiveLevel==null)
            {
                tab=Tab.Guide;
                DrawModal();return modalDefault;
            }
            var page=new PersonalRoutePage(frame,Manager.ActiveLevel,savedRoute,savedBoundary,CampaignTheme.ChapterOf(stage),
                compact,w,h,Accent,i=>savedBoundary=i,Back);
            return page.Preferred;
        }

        private Selectable DrawChecklist(float w,float h)
        {
            var data=Manager!=null?Manager.ActiveLevel:null;
            LevelObjective needed=data!=null?data.RequiredObjectives:LevelObjective.None;
            LevelObjective done=Manager!=null?Manager.CompletedObjectives:LevelObjective.None;
            float top=h*.5f;
            InterfaceKit.Label(frame,"Goals title","Goal checklist",0,top-78,w-44,50,31,CampaignTheme.Paper,true);
            int required=RouteNotation.Count(needed),cleared=RouteNotation.Count(needed&done);
            string intro=required==0?AtlasText.T("No switches are required. Reach the marked goal tile.","Ek koşul yok. İşaretli çıkış karosuna ulaş."):cleared==required?AtlasText.T("All signals ready. Reach the marked goal.","Tüm koşullar tamam. İşaretli çıkışa ulaş."):AtlasText.T(cleared+" of "+required+" required signals ready",required+" koşuldan "+cleared+" tanesi tamam.");
            InterfaceKit.Label(frame,"Progress",intro,0,top-123,w-44,52,17,CampaignTheme.Secondary,false,TextAlignmentOptions.Left,14);
            float y=top-168;
            foreach(var task in RouteNotation.Tasks)
            {
                if((needed&task)==0) continue;
                bool ok=(done&task)!=0;
                InterfaceKit.Label(frame,"Task "+task,(ok?"DONE":"OPEN"),-w*.5f+52,y,64,27,12,ok?Accent:CampaignTheme.Secondary,true);
                InterfaceKit.Label(frame,"Action "+task,RouteNotation.Action(task),32,y,w-110,29,16,CampaignTheme.Paper,false,TextAlignmentOptions.Left,13);
                y-=24;
            }
            return InterfaceKit.Button(frame,"Back to route","Back to route notes",0,-top+34,w-44,44,Back,Accent,true,true);
        }

        private Selectable DrawNotes(bool small,float w,float h)
        {
            LevelData data=Manager!=null?Manager.ActiveLevel:null;
            if(data==null)data=CampaignAtlas.Level(stage);
            var player=FindAnyObjectByType<PlayerCubeController>();
            Vector2Int? position=null;
            if(data!=null && player!=null)
            {
                position=player.CurrentCell;
            }
            int c=CampaignTheme.ChapterOf(stage);
            InterfaceKit.Label(frame,"Route title",MainMenuController.StageTitle(stage,data),0,h*.5f-74,w-42,47,small?28:33,CampaignTheme.Paper,true,TextAlignmentOptions.Left,20);
            float mapX=small?0:-181,mapY=small?99:13,mapW=small?w-44:342,mapH=small?130:204;
            InterfaceKit.Box(frame,"Diagram well",mapX,mapY,mapW,mapH,CampaignTheme.Night);
            var drawing=AtlasDiagram.Create(frame,AtlasDiagram.View.Route,mapX,mapY,mapW-18,mapH-14,c,data);
            drawing.Set(AtlasDiagram.View.Route,c,data,position); drawing.CaptureFloorState(player);
            InterfaceKit.Label(frame,"Map legend",AtlasText.T("Start: hollow square  /  Goal: diamond\nYou: filled square  /  X: missing  /  Bars: blocked","Başlangıç: boş kare  /  Çıkış: baklava\nKonum: dolu kare  /  X: boşluk  /  Çizgiler: kapalı"),mapX,mapY-mapH*.5f-20,mapW,42,12,CampaignTheme.Secondary,false,TextAlignmentOptions.Center,10.5f);
            float tx=small?0:180, tw=small?w-44:330, y=small?-20:94;
            string hint=TutorialOverlay.StageHint(stage,data);
            if(data!=null && (data.RequiredObjectives & LevelObjective.Turntable)!=0 &&
                hint.IndexOf(AtlasText.T("clockwise","saat yönünde"),System.StringComparison.OrdinalIgnoreCase)<0)
                hint+=AtlasText.T(" Turntables rotate the four side faces clockwise; the bottom stays put."," Döner tabla dört yan yüzü saat yönünde çevirir; alt yüz değişmez.");
            InterfaceKit.Label(frame,"Route tip label","ROUTE NOTES",tx,y,tw,24,12,Accent,true);
            InterfaceKit.Label(frame,"Route hint",hint,tx,y-(small?51:57),tw,small?76:88,small?15:18,CampaignTheme.Paper,false,TextAlignmentOptions.Left,small?13:15);
            var f=player!=null?player.FaceTracker:null;
            if(player!=null && player.IsResolvingTurn)
            {
                float fy=small?-128:-42;
                InterfaceKit.Label(frame,"Face forecast label",AtlasText.T("ROLL IN PROGRESS","HAMLE SÜRÜYOR"),tx,fy,tw,23,12,Accent,true);
                InterfaceKit.Label(frame,"Face forecast",AtlasText.T("Resume to finish the roll. The next-face forecast is available once the cube lands.","Hamleyi tamamlamak için oyuna dön. Sonraki alt yüzleri küp durduğunda görebilirsin."),tx,fy-35,tw,51,15,CampaignTheme.Paper,false,TextAlignmentOptions.Left,12);
            }
            else if(f!=null)
            {
                string next=AtlasText.T("Up: ","Yukarı: ")+RouteNotation.Face(f.PreviewBottomFace(Vector2Int.up))+AtlasText.T("    Down: ","    Aşağı: ")+RouteNotation.Face(f.PreviewBottomFace(Vector2Int.down))
                    +AtlasText.T("\nLeft: ","\nSol: ")+RouteNotation.Face(f.PreviewBottomFace(Vector2Int.left))+AtlasText.T("    Right: ","    Sağ: ")+RouteNotation.Face(f.PreviewBottomFace(Vector2Int.right));
                float fy=small?-128:-42;
                InterfaceKit.Label(frame,"Face forecast label","BOTTOM FACE AFTER ONE ROLL",tx,fy,tw,23,12,Accent,true);
                InterfaceKit.Label(frame,"Face forecast",next,tx,fy-35,tw,51,15,CampaignTheme.Paper);
            }
            float dy=-h*.5f+34;
            if(small)
            {
                float bw=(w-56)/3;
                InterfaceKit.Button(frame,"Objectives",AtlasText.T("Checklist","Koşullar"),-bw-7,dy,bw,44,()=>{tab=Tab.Checklist;DrawModal();},Accent);
                InterfaceKit.Button(frame,"Field key",AtlasText.T("Guide","Rehber"),0,dy,bw,44,()=>{guidePage=0;tab=Tab.Guide;DrawModal();},Accent);
                return InterfaceKit.Button(frame,"Leave notes",notesFromPlay?AtlasText.T("Play","Oyuna dön"):AtlasText.T("Back","Geri"),bw+7,dy,bw,44,Back,Accent,true,true);
            }
            InterfaceKit.Button(frame,"Field key",AtlasText.T("Controls and tile key","Kontroller ve karo rehberi"),-181,dy,335,44,
                ()=>{guidePage=0;tab=Tab.Guide;DrawModal();},Accent);
            InterfaceKit.Button(frame,"Objectives","Goal checklist",97,dy,158,44,()=>{tab=Tab.Checklist;DrawModal();},Accent);
            return InterfaceKit.Button(frame,"Leave notes",notesFromPlay?"Return to play":"Back to pause",263,dy,158,44,Back,Accent,true,true);
        }
    }
}

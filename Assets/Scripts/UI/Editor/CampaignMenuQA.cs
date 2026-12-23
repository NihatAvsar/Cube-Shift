#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using CubeShift.Core;
using CubeShift.Cameras;
using CubeShift.Player;
using CubeShift.Tiles;
using CubeShift.LevelDesign;
using CubeShift.UI;
using UnityEditor;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
#endif

namespace CubeShift.EditorTools
{
    /// <summary>
    /// Executed by CampaignQAReplay in its isolated editor play session. Checks the *actual live MainMenu*
    /// used by a player: runtime-created buttons, all five pages, level data identity and non-destructive cancel.
    /// No editor builder, fixture menu, manual PlayerPrefs manipulation or scene load is used here.
    /// </summary>
    public static class CampaignMenuQA
    {
        public static void VerifyFreshAtlas()
        {
            Require(Application.isPlaying, "Must run in a fresh isolated Play Mode campaign QA session.");
            Require(ProgressManager.LastPlayedLevel==1 && ProgressManager.UnlockedLevel==1 && !ProgressManager.IsCompleted(1),
                "Expected new isolated save; refusing to exercise UI on an existing player save.");
            VerifySceneInput();
            var menu=UnityEngine.Object.FindAnyObjectByType<MainMenuController>();
            Require(menu!=null,"The serialized MainMenu entry did not launch.");
            Require(Find(menu,"Continue").IsInteractable(),"New game button disabled.");
            CheckButtonGeometry(menu);
            Click(menu,"Atlas");
            for(int c=0;c<CampaignTheme.ChapterCount;c++)
            {
                var cards=menu.GetComponentsInChildren<LevelButtonUI>(false);
                Require(cards.Length==10,"Expected ten active cards on atlas page "+(c+1)+", found "+cards.Length);
                var slots=new HashSet<int>();
                foreach(var card in cards)
                {
                    int n=card.LevelNumber;
                    Require(n>=c*10+1 && n<=c*10+10 && slots.Add(n),"Duplicate or wrong number on chapter page.");
                    bool open=n==1;
                    Require(card.Locked!=open && card.GetComponent<Button>().IsInteractable()==open,"Incorrect lock for stage "+n);
                    var route=CampaignAtlas.Level(n);
                    var expected=AssetDatabase.LoadAssetAtPath<LevelData>("Assets/Levels/Level_"+n.ToString("00")+".asset");
                    Require(route!=null && route==expected && route.Tiles.Count>0 && route.ParMoves>0,
                        "Menu map or target does not reference the actual level data for stage "+n);
                }
                Require(Find(menu,"Start selected").IsInteractable()==(c==0),"Locked chapter exposes a launch button.");
                Require(Find(menu,"Previous chapter").IsInteractable()==(c>0),"Wrong previous chapter boundary.");
                Require(Find(menu,"Next chapter").IsInteractable()==(c<4),"Wrong next chapter boundary.");
                CheckButtonGeometry(menu);
                if(c<4) Click(menu,"Next chapter");
            }
            // Boundary navigation works both ways and does not unlock content on preview.
            for(int i=4;i>0;i--) Click(menu,"Previous chapter");
            Click(menu,"Stage 01");
            Require(Find(menu,"Start selected").IsInteractable(),"Stage 1 did not become ready after explicit selection.");
            Click(menu,"Back");
            Click(menu,"Settings"); CheckButtonGeometry(menu);
            Click(menu,"Reset"); CheckButtonGeometry(menu);
            Require(Find(menu,"Erase").IsInteractable() && Find(menu,"Cancel reset").IsInteractable(),"Reset is not explicitly confirmable and cancellable.");
            if(EventSystem.current!=null && EventSystem.current.currentSelectedGameObject!=null)
                Require(EventSystem.current.currentSelectedGameObject==Find(menu,"Cancel reset").gameObject,"Destructive confirmation must give default focus to Keep.");
            Click(menu,"Cancel reset");
            Require(ProgressManager.UnlockedLevel==1 && ProgressManager.LastPlayedLevel==1 &&
                ProgressManager.CountCompleted(ProgressManager.CampaignLevelCount)==0,"Browsing changed progression.");
            Click(menu,"Close");
            Require(Find(menu,"Continue").IsInteractable(),"Probe did not restore the cover.");
            VerifyVirtualBounds(menu);
            if(Application.isBatchMode) VerifyArchiveAndLanguage(menu);
            Debug.Log("[Cube Shift QA] Live cover, 50 loaded atlas references, five chapter boundaries, locks and cancel confirmed.");
        }

        // Safe to call in every settled scene, including the final return to the atlas.
        public static void VerifySceneInput()
        {
            var systems=UnityEngine.Object.FindObjectsByType<EventSystem>(FindObjectsInactive.Exclude);
            int count=0;EventSystem active=null;
            foreach(var es in systems)if(es.isActiveAndEnabled){count++;active=es;}
            Require(count==1 && active==EventSystem.current && active.gameObject.scene==SceneManager.GetActiveScene(),
                "Expected a single active scene-owned EventSystem, not a leaked system from a previous scene.");
#if ENABLE_INPUT_SYSTEM
            var native=active.GetComponent<InputSystemUIInputModule>();
            Require(native!=null && native.isActiveAndEnabled && active.currentInputModule==native && active.sendNavigationEvents &&
                native.actionsAsset!=null && native.move?.action!=null && native.submit?.action!=null && native.cancel?.action!=null &&
                native.point?.action!=null && native.leftClick?.action!=null,"Missing active new-Input-System UI bindings.");
            int enabled=0;foreach(var m in active.GetComponents<BaseInputModule>())if(m.isActiveAndEnabled)enabled++;
            Require(enabled==1,"A second UI input module would deliver duplicate controls.");
            bool Has(InputAction a,string path)
            {
                foreach(var b in a.bindings)if(string.Equals(b.path,path,StringComparison.OrdinalIgnoreCase))return true;
                return false;
            }
            Require(Has(native.move.action,"<Gamepad>/dpad") && Has(native.move.action,"<Gamepad>/leftStick/up") &&
                Has(native.move.action,"<Keyboard>/upArrow") && Has(native.leftClick.action,"<Touchscreen>/touch*/press") &&
                Has(native.leftClick.action,"<Mouse>/leftButton"),"Gameplay/menu UI lost a shipped keyboard, controller, touch or mouse binding.");
#else
            throw new InvalidOperationException("Campaign replay requires the project's modern Input System.");
#endif
        }

        // Synchronous and read-only for the board. Called before any player roll on 01/28.
        public static void VerifyStageNotebook(int stage)
        {
            Require(Application.isPlaying && Application.isBatchMode && !CampaignLocale.IsTurkish &&
                (stage==1 || stage==28),"Notebook fixture requires a settled, default-language, isolated replay.");
            VerifySceneInput();
            VerifyProjectedSwipe();
            var pause=UnityEngine.Object.FindAnyObjectByType<GameplayPauseMenu>();
            var hud=UnityEngine.Object.FindAnyObjectByType<MobileGameplayControls>();
            var p=UnityEngine.Object.FindAnyObjectByType<PlayerCubeController>();
            var m=LevelManager.Instance;
            Require(pause!=null && hud!=null && p!=null && m?.ActiveLevel!=null && p.CanReceiveInput &&
                !GameplayPauseMenu.IsPaused && Time.timeScale>0,"Notebook opened before gameplay was settled.");
            float scale=Time.timeScale;int moves=m.MoveCount,serial=p.RewindSerial,depth=p.UndoDepth,unlocked=ProgressManager.UnlockedLevel;
            int completed=ProgressManager.CountCompleted(ProgressManager.CampaignLevelCount),last=ProgressManager.LastPlayedLevel;
            var cell=p.CurrentCell;var faces=p.FaceTracker.CaptureOrientation();var obj=m.CompletedObjectives;
            var tiles=UnityEngine.Object.FindObjectsByType<ReversibleTile>(FindObjectsInactive.Exclude);
            int[] values=new int[tiles.Length];for(int i=0;i<tiles.Length;i++)values[i]=tiles[i].CaptureTurnState();
            var originalRng=UnityEngine.Random.state;
            Click(hud,"Field guide");
            Require(GameplayPauseMenu.IsPaused && Time.timeScale==0 && hud.GetComponentsInChildren<Button>(false).Length==0,
                "Notes did not freeze the run and remove the gameplay touch targets immediately.");
            ScanNotebook(pause,stage,false);
            Click(pause,"Leave notes");
            Require(!GameplayPauseMenu.IsPaused && Time.timeScale==scale,"Direct notebook did not restore the pre-pause clock rate.");
            Click(pause,"Pause");VerifyInterruptedPointer(pause);VerifySurvey(pause,false);
            Click(pause,"Settings");
            Require(!GridSwipeMapping.FollowGrid && Find(pause,"Swipe mode").GetComponentInChildren<TMP_Text>().text=="Swipe: Classic",
                "In-game settings did not reflect the shared classic preference.");
            Click(pause,"Swipe mode");Require(GridSwipeMapping.FollowGrid,"Pause could not select grid-aligned swipes.");
            EventSystem.current.SetSelectedGameObject(Find(pause,"Language").gameObject);
            Click(pause,"Language");
            Require(CampaignLocale.IsTurkish && EventSystem.current.currentSelectedGameObject==Find(pause,"Language").gameObject &&
                Find(pause,"Language").GetComponentInChildren<TMP_Text>().text=="Dil: Türkçe","Pause-language focus or translation was lost.");
            Require(Find(pause,"Swipe mode").GetComponentInChildren<TMP_Text>().text=="Kaydırma: Izgaraya göre",
                "Shared swipe mode lost its label when the paused UI relocalized.");
            Click(pause,"Swipe mode");Require(!GridSwipeMapping.FollowGrid,"Player could not restore classic while paused.");
            Click(pause,"Back");VerifySurvey(pause,true);
            Click(pause,"Notes");ScanNotebook(pause,stage,true);Click(pause,"Leave notes");
            Require(GameplayPauseMenu.IsPaused && Time.timeScale==0,"Notebook called from pause returned directly to gameplay.");
            Click(pause,"Settings");Click(pause,"Language");Click(pause,"Back");Click(pause,"Resume");
            Require(!GameplayPauseMenu.IsPaused && !CampaignLocale.IsTurkish && Time.timeScale==scale &&
                Find(hud,"Field guide").IsInteractable(),"Notebook did not restore controls, language and clock.");
            Require(m.MoveCount==moves && m.CompletedObjectives==obj && p.CurrentCell==cell && p.UndoDepth==depth &&
                p.RewindSerial==serial && p.FaceTracker.CaptureOrientation().Equals(faces),"Reading notes changed the cube or objectives.");
            Require(unlocked==ProgressManager.UnlockedLevel && last==ProgressManager.LastPlayedLevel &&
                completed==ProgressManager.CountCompleted(ProgressManager.CampaignLevelCount),"Notebook changed the saved progress.");
            for(int i=0;i<tiles.Length;i++)Require(tiles[i].CaptureTurnState()==values[i],"Notebook changed board state: "+tiles[i].name);
            Require(originalRng.Equals(UnityEngine.Random.state),"Notebook, settings or survey consumed gameplay RNG.");
            Debug.Log("[Cube Shift QA] Verified localized read-only route notes, objective checklist, field key and pause origin on stage "+stage);
        }
        // Called after the first genuine finish, from a normal Retry via the scorecard.
        public static void VerifyPersonalRouteNotebook()
        {
            Require(Application.isPlaying && Application.isBatchMode && !CampaignLocale.IsTurkish,"Saved route QA runs in a clean-language isolated replay.");
            var manager=LevelManager.Instance;var p=UnityEngine.Object.FindAnyObjectByType<PlayerCubeController>();
            var pause=UnityEngine.Object.FindAnyObjectByType<GameplayPauseMenu>();var hud=UnityEngine.Object.FindAnyObjectByType<MobileGameplayControls>();
            Require(manager!=null && p!=null && pause!=null && hud!=null && p.CanReceiveInput &&
                !GameplayPauseMenu.IsPaused && Time.timeScale>0 && manager.MoveCount==0,"Saved route check requires a settled retry.");
            Require(PersonalRouteNotebook.TryRead(manager.ActiveLevel,out var record) && record.Count>0 &&
                ProgressManager.IsCompleted(CampaignTheme.SceneLevel(SceneManager.GetActiveScene().name)),
                "A genuine best finish did not create the layout-specific notebook.");
            int stage=CampaignTheme.SceneLevel(SceneManager.GetActiveScene().name),stars=ProgressManager.GetStars(stage),best=ProgressManager.GetBestMoves(stage);
            float time=ProgressManager.GetBestTime(stage),scale=Time.timeScale;
            int depth=p.UndoDepth,serial=p.RewindSerial,lastLevel=ProgressManager.LastPlayedLevel,unlocked=ProgressManager.UnlockedLevel;
            var cell=p.CurrentCell;var faces=p.FaceTracker.CaptureOrientation();var obj=manager.CompletedObjectives;var rng=UnityEngine.Random.state;
            Click(hud,"Field guide");Click(pause,"Field key");
            Require(Find(pause,"My best route").IsInteractable(),"A legitimate current-layout finish didn't enable My best route.");
            Click(pause,"My best route");
            Require(GameplayPauseMenu.IsPaused && Time.timeScale==0,"Saved route did not remain paused.");
            VerifySavedStep(pause,record,0,false);CheckPauseBounds(pause);
            for(int i=1;i<=record.Count;i++){Click(pause,"Saved next");VerifySavedStep(pause,record,i,false);}
            Click(pause,"Saved first");VerifySavedStep(pause,record,0,false);
            Click(pause,"Saved last");VerifySavedStep(pause,record,record.Count,false);
            if(record.Count>1){Click(pause,"Saved previous");VerifySavedStep(pause,record,record.Count-1,false);}
            int selected=Mathf.Max(0,record.Count-1);
            if(record.Count==1)Click(pause,"Saved previous");
            EventSystem.current.SetSelectedGameObject(Find(pause,"Saved next").gameObject);
            CampaignLocale.SetTurkish(true);Canvas.ForceUpdateCanvases();
            Require(EventSystem.current.currentSelectedGameObject==Find(pause,"Saved next").gameObject &&
                TextNamed(pause,"Saved route heading").text=="En iyi rotam","Language change lost the personal notebook or its focus.");
            VerifySavedStep(pause,record,selected,true);CheckPauseBounds(pause);
            Click(pause,"Saved first");VerifySavedStep(pause,record,0,true);
            Click(pause,"Saved last");VerifySavedStep(pause,record,record.Count,true);
            Click(pause,"Back from saved route");
            Require(Find(pause,"My best route").IsInteractable(),"Saved route did not restore the caller guide.");
            CampaignLocale.SetTurkish(false);Click(pause,"Back from key");Click(pause,"Leave notes");
            Require(!GameplayPauseMenu.IsPaused && Time.timeScale==scale && p.CurrentCell==cell &&
                p.FaceTracker.CaptureOrientation().Equals(faces) && manager.MoveCount==0 && manager.CompletedObjectives==obj &&
                p.UndoDepth==depth && p.RewindSerial==serial && rng.Equals(UnityEngine.Random.state),
                "Browsing the saved route mutated live gameplay.");
            Require(stars==ProgressManager.GetStars(stage) && best==ProgressManager.GetBestMoves(stage) &&
                time==ProgressManager.GetBestTime(stage) && lastLevel==ProgressManager.LastPlayedLevel && unlocked==ProgressManager.UnlockedLevel,
                "Browsing the saved route rewrote progress or the best time.");
            Require(PersonalRouteNotebook.TryRead(manager.ActiveLevel,out var same) && same.Count==record.Count,"Browsing changed the saved trace.");
            for(int i=0;i<=record.Count;i++)
                Require(same.GetX(i)==record.GetX(i) && same.GetZ(i)==record.GetZ(i) && same.GetDirection(i)==record.GetDirection(i) &&
                    same.GetBottom(i)==record.GetBottom(i) && same.GetDistance(i)==record.GetDistance(i),"Browsing rewrote a saved boundary.");
            Debug.Log("[Cube Shift QA] Legitimate player-earned personal route shown read-only, bilingual, all recorded boundaries verified.");
        }
        private static void VerifySavedStep(GameplayPauseMenu pause,PersonalRouteRecord record,int step,bool tr)
        {
            Require(Find(pause,"Saved first").IsInteractable()==(step>0) && Find(pause,"Saved previous").IsInteractable()==(step>0) &&
                Find(pause,"Saved next").IsInteractable()==(step<record.Count) && Find(pause,"Saved last").IsInteractable()==(step<record.Count),
                "Saved route page allowed an out-of-range boundary.");
            Require(TextNamed(pause,"Saved move").text.StartsWith((tr?"Hamle ":"Move ")+step+" / "+record.Count,StringComparison.Ordinal) &&
                TextNamed(pause,"Saved cell").text.EndsWith("("+record.GetX(step)+", "+record.GetZ(step)+")",StringComparison.Ordinal),
                "Saved route did not show the selected actual settled boundary.");
            string[] en={"White","Blue","Red","Yellow","Green","Purple"},turkish={"Beyaz","Mavi","Kırmızı","Sarı","Yeşil","Mor"};
            int bottom=record.GetBottom(step);
            Require(TextNamed(pause,"Saved bottom face").text.EndsWith((tr?turkish:en)[bottom]+" "+(bottom+1),StringComparison.Ordinal),
                "Saved route substituted a live face instead of the observed saved face.");
            if(step>0)
            {
                string arrow=record.GetDirection(step) switch {'U'=>"↑",'D'=>"↓",'L'=>"←",'R'=>"→",_=>"?"};
                string caption=TextNamed(pause,"Saved direction and distance").text;
                Require(caption.Contains(arrow) && caption.Contains(record.GetDistance(step).ToString()),"Saved movement direction/span was not readable.");
            }
        }
        private static void VerifyProjectedSwipe()
        {
            var p=UnityEngine.Object.FindAnyObjectByType<PlayerCubeController>();
            var adapter=p!=null?p.GetComponent<PlayerInputHandler>():null;
            var camera=Camera.main;
            Require(adapter!=null && p.CanReceiveInput && camera!=null && !GridSwipeMapping.FollowGrid,
                "Default isolated run did not expose the classic real swipe adapter.");
            Require(GridSwipeMapping.TryFromCamera(new Vector2(0,100),18,p.transform.position,null,0,out var fallback) &&
                fallback==Vector2Int.up,"No-camera fallback was not classic.");
            if(camera.pixelWidth<32 || camera.pixelHeight<32)return; // a null device may provide no meaningful raster projection
            Vector2 center=camera.pixelRect.center;
            Vector2 basePoint=camera.WorldToScreenPoint(p.transform.position);
            Vector2 x=(Vector2)camera.WorldToScreenPoint(p.transform.position+Vector3.right)-basePoint;
            Vector2 z=(Vector2)camera.WorldToScreenPoint(p.transform.position+Vector3.forward)-basePoint;
            float span=Mathf.Min(camera.pixelWidth,camera.pixelHeight)*.34f;
            GridSwipeMapping.FollowGrid=true;
            try
            {
                void Probe(Vector2 axis,Vector2Int expected)
                {
                    Vector2 end=center+axis.normalized*span;
                    Require(adapter.RehearseSwipeForQA(center,end,false,out var mapped) && mapped==expected,
                        "Real swipe release disagreed with a visible signed camera axis: "+expected);
                    Require(!adapter.RehearseSwipeForQA(center,end,true,out _),"Interrupted/multi-contact swipe dispatched a direction.");
                }
                Probe(x,Vector2Int.right);Probe(-x,Vector2Int.left);Probe(z,Vector2Int.up);Probe(-z,Vector2Int.down);
                Require(!adapter.RehearseSwipeForQA(center,center+Vector2.one,false,out _),"Projected mode bypassed the dead zone.");
            }
            finally{GridSwipeMapping.FollowGrid=false;}
            Require(managerNoMove(p),"Swipe rehearsal altered real board state.");
            static bool managerNoMove(PlayerCubeController actor)=>actor.CanReceiveInput && LevelManager.Instance.MoveCount==0;
        }
        public static void VerifyInterruptedUndo()
        {
            Require(Application.isBatchMode && Application.isPlaying && !GameplayPauseMenu.IsPaused,
                "Interrupted Undo test requires the isolated gameplay replay.");
            var p=UnityEngine.Object.FindAnyObjectByType<PlayerCubeController>();
            var hud=UnityEngine.Object.FindAnyObjectByType<MobileGameplayControls>();
            var undo=Find(hud,"Undo");var guard=EventSystem.current.GetComponent<InterfaceInputGuard>();
            Require(p!=null && p.CanUndo && undo is GuardedButton && undo.IsInteractable() && guard!=null,"Real resettable Undo control not ready.");
            int moves=LevelManager.Instance.MoveCount,depth=p.UndoDepth,serial=p.RewindSerial;var cell=p.CurrentCell;
            foreach(bool suspend in new[]{false,true})
            {
                var e=new PointerEventData(EventSystem.current){button=PointerEventData.InputButton.Left,pointerId=2308};
                undo.OnPointerDown(e);guard.RehearseInterruptionForQA(suspend);undo.OnPointerUp(e);undo.OnPointerClick(e);
                Require(moves==LevelManager.Instance.MoveCount && depth==p.UndoDepth && serial==p.RewindSerial &&
                    cell==p.CurrentCell && p.CanUndo,"A stale release undid a real turn after focus loss or suspension.");
            }
        }
        private static void VerifyInterruptedPointer(GameplayPauseMenu pause)
        {
            var guard=EventSystem.current.GetComponent<InterfaceInputGuard>();
            Require(guard!=null,"Actual event system has no focus guard.");
            foreach(bool suspend in new[]{false,true})
            {
                var e=new PointerEventData(EventSystem.current){button=PointerEventData.InputButton.Left,pointerId=1204};
                var resume=Find(pause,"Resume");Require(resume is GuardedButton,"Resume is not a guarded pointer target.");
                resume.OnPointerDown(e);guard.RehearseInterruptionForQA(suspend);
                resume.OnPointerUp(e);resume.OnPointerClick(e);
                Require(GameplayPauseMenu.IsPaused && Time.timeScale==0,"A stale pointer-up resumed play after an app switch.");
                var notes=Find(pause,"Notes");notes.OnPointerDown(e);notes.OnPointerUp(e);notes.OnPointerClick(e);
                Require(Find(pause,"Leave notes").IsInteractable(),"A new complete press was lost after focus returned.");
                Click(pause,"Leave notes");
            }
        }
        private static void ScanNotebook(GameplayPauseMenu pause,int stage,bool tr)
        {
            Require(TextNamed(pause,"Face forecast").text.Contains(tr?"Yukarı: ":"Up: "),"Real face preview unavailable on a settled stage.");
            CheckPauseBounds(pause);
            Click(pause,"Field key");
            Require(!Find(pause,"My best route").IsInteractable(),"An untouched or migrated-only stage exposed a personal route.");
            var seen=new List<string>();
            string moveText=TextNamed(pause,"Key description 0").text,undoText=TextNamed(pause,"Key description 1").text;
            Require(moveText.Contains(tr?"sol çubuk":"left stick") && undoText.Contains("LB/L1") && undoText.Contains("Start") &&
                undoText.Contains("Tab") && undoText.Contains("RB/R1") && undoText.Contains(tr?"Üstten görünüm":"top view"),
                "The localized physical-controller or held-survey controls are missing.");
            for(int i=0;i<8;i++)
            {
                foreach(var label in pause.GetComponentsInChildren<TMP_Text>(false))
                    if(label.name.StartsWith("Key title ",StringComparison.Ordinal))seen.Add(label.text);
                var next=Find(pause,"Next guide page");if(!next.IsInteractable())break;
                Click(pause,"Next guide page");
                Require(i<7,"Unexpected unbounded guide pagination.");
            }
            Require(seen.Contains(tr?"Döner tabla":"Clockwise turntable")==(stage==28),"Field key does not reflect real stage mechanics.");
            CheckPauseBounds(pause);Click(pause,"Back from key");Click(pause,"Objectives");
            Require(TextNamed(pause,"Goals title").text==(tr?"Çıkış koşulları":"Goal checklist"),"Checklist did not retain locale.");
            if(stage==28)Require(!string.IsNullOrEmpty(TextNamed(pause,"Action Turntable").text),"Required turntable signal missing.");
            CheckPauseBounds(pause);Click(pause,"Back to route");
        }
        private static void CheckPauseBounds(GameplayPauseMenu pause)
        {
            var viewport=pause.GetComponentInChildren<InterfaceViewport>(false);
            try
            {
                foreach(bool small in new[]{true,false})
                {
                    viewport.PreviewCategoryForQA(small);Canvas.ForceUpdateCanvases();
                    CheckVirtualPage(pause,SafeFrames(),small,"Sheet");
                }
            }
            finally{viewport.PreviewCategoryForQA(null);Canvas.ForceUpdateCanvases();}
        }
        private static void VerifySurvey(GameplayPauseMenu pause,bool tr)
        {
            var lens=Camera.main; Require(lens!=null,"Shared rig has no tagged main camera.");
            if(lens.pixelWidth<32 || lens.pixelHeight<32)
            {
                Debug.Log("[Cube Shift QA] No raster viewport for the physical survey; pure projection tests remain separate.");
                return;
            }
            var pos=lens.transform.position;var rot=lens.transform.rotation;float size=lens.orthographicSize;
            Click(pause,"Survey");
            Require(CameraFollow.IsSurveying && GameplayPauseMenu.IsPaused && Time.timeScale==0 &&
                TextNamed(pause,"Survey heading").text==(tr?"Tahtanın genel görünümü":"Board survey"),"Survey was not safely entered in the current language.");
            var controls=pause.GetComponentsInChildren<Button>(false);
            Require(!CameraFollow.SurveyIsPlan && controls.Length==2 && Find(pause,"Survey projection").IsInteractable() &&
                EventSystem.current.currentSelectedGameObject==Find(pause,"Leave survey").gameObject,
                "Survey must open in isometric view with only two reachable display/return buttons.");
            CheckSurveyProjection(pause,lens);
            var projection=Find(pause,"Survey projection");
            Require(projection.GetComponentInChildren<TMP_Text>().text==(tr?"Üstten görünüm":"Top view"),"Missing translated plan-view action.");
            Click(pause,"Survey projection");
            Require(CameraFollow.SurveyIsPlan && CameraFollow.IsSurveying && Time.timeScale==0 &&
                projection.GetComponentInChildren<TMP_Text>().text==(tr?"İzometrik görünüm":"Isometric view"),"Could not switch to the read-only board plan.");
            CheckSurveyProjection(pause,lens);
            Require(Vector3.Dot(lens.transform.right,Vector3.right)>.999f && Vector3.Dot(lens.transform.up,Vector3.forward)>.999f,
                "Top view doesn't share the map's +X right / +Z up axes.");
            Click(pause,"Survey projection");
            Require(!CameraFollow.SurveyIsPlan,"Could not return to isometric survey.");
            CheckSurveyProjection(pause,lens);
            Click(pause,"Survey projection"); // returning directly from the plan must restore the normal camera too
            Click(pause,"Leave survey");
            Require(!CameraFollow.IsSurveying && GameplayPauseMenu.IsPaused && Time.timeScale==0 &&
                lens.transform.position==pos && lens.transform.rotation==rot && Mathf.Approximately(lens.orthographicSize,size),
                "Survey return failed to restore the precise play camera and paused origin.");
        }
        private static void CheckSurveyProjection(GameplayPauseMenu pause,Camera lens)
        {
            Rect area=Screen.safeArea;if(area.width<1 || area.height<1)area=lens.pixelRect;
            float low=area.yMin,high=area.yMax;var corners=new Vector3[4];
            foreach(var image in pause.GetComponentsInChildren<Image>(false))
            {
                if(image.name=="Modal shade")Require(image.color.a==0 && image.raycastTarget,"Survey blocked vision or leaked pointer presses.");
                if(image.name=="Survey heading strip"){image.rectTransform.GetWorldCorners(corners);high=RectTransformUtility.WorldToScreenPoint(null,corners[0]).y;}
                if(image.name=="Survey return strip"){image.rectTransform.GetWorldCorners(corners);low=RectTransformUtility.WorldToScreenPoint(null,corners[2]).y;}
            }
            Require(high>low && high<area.yMax && low>area.yMin,"Survey strips did not leave a clear central viewing region.");
            void Visible(Vector3 world)
            {
                var v=lens.WorldToScreenPoint(world);Require(v.z>0 && v.x>=area.xMin-.5f && v.x<=area.xMax+.5f && v.y>=low-.5f && v.y<=high+.5f,
                    "A real board surface fell outside the unobscured survey viewport in "+SceneManager.GetActiveScene().name);
            }
            float half=LevelManager.Instance.ActiveLevel.TileSize*.48f;int tested=0;
            foreach(var tile in UnityEngine.Object.FindObjectsByType<TileBase>(FindObjectsInactive.Exclude))
            {
                if(tile.gameObject.scene!=SceneManager.GetActiveScene())continue;
                var centre=tile.transform.position;
                for(int x=-1;x<=1;x+=2)for(int z=-1;z<=1;z+=2)Visible(centre+new Vector3(x*half,.08f,z*half));
                tested++;
            }
            Require(tested>0,"Survey did not inspect any runtime board tiles.");
            var cube=UnityEngine.Object.FindAnyObjectByType<PlayerCubeController>();Visible(cube.transform.position+Vector3.up*.5f);
        }

        private static TMP_Text TextNamed(Component menu,string id)
        {
            foreach(var t in menu.GetComponentsInChildren<TMP_Text>(false)) if(t.name==id)return t;
            throw new InvalidOperationException("Missing active menu label: "+id);
        }
        private static void VerifyArchiveAndLanguage(MainMenuController menu)
        {
            Require(!CampaignLocale.IsTurkish,"New isolated session must default to English.");
            var descriptions=new string[CampaignTheme.ChapterCount];
            for(int i=0;i<descriptions.Length;i++)descriptions[i]=CampaignTheme.Description(i);
            // All of these setters target CampaignPreferences' in-memory batch session only.
            ProgressManager.SeedLegacyForQA(1,3,27,6.5f);
            Click(menu,"Atlas");Click(menu,"Stage 01");
            Require(TextNamed(menu,"Route record").text.Contains("Original route cleared.") &&
                ProgressManager.GetStars(1)==0 && ProgressManager.GetLegacyStars(1)==3,
                "A historic clear was presented as a score against the new route.");
            Click(menu,"Back");Click(menu,"Settings");
            Require(!GridSwipeMapping.FollowGrid && Find(menu,"Swipe mode").GetComponentInChildren<TMP_Text>().text=="Swipe: Classic",
                "Fresh saves must keep classic swipes.");
            Click(menu,"Swipe mode");Click(menu,"Close");Click(menu,"Settings");
            Require(GridSwipeMapping.FollowGrid && Find(menu,"Swipe mode").GetComponentInChildren<TMP_Text>().text=="Swipe: Follow grid",
                "Grid swipe opt-in did not survive reopening settings.");
            int driverQuality=QualitySettings.GetQualityLevel();string selectedQuality=null;
            if(QualitySettings.names.Length>1)
            {
                string old=Find(menu,"Graphics quality").GetComponentInChildren<TMP_Text>().text;
                Click(menu,"Graphics quality");selectedQuality=Find(menu,"Graphics quality").GetComponentInChildren<TMP_Text>().text;
                Require(old!=selectedQuality && QualitySettings.GetQualityLevel()==driverQuality,"Temporary graphics choice escaped into the editor's real renderer.");
                Click(menu,"Close");Click(menu,"Settings");
                Require(Find(menu,"Graphics quality").GetComponentInChildren<TMP_Text>().text==selectedQuality,"Named quality choice did not survive closing Settings.");
            }
            if(EventSystem.current!=null) EventSystem.current.SetSelectedGameObject(Find(menu,"Language").gameObject);
            Click(menu,"Language");
            Require(CampaignLocale.IsTurkish && Find(menu,"Language").GetComponentInChildren<TMP_Text>().text=="Dil: Türkçe",
                "Settings did not change languages immediately.");
            if(EventSystem.current!=null) Require(EventSystem.current.currentSelectedGameObject==Find(menu,"Language").gameObject,
                "Language switch lost focus or left its settings panel.");
            Require(Find(menu,"Swipe mode").GetComponentInChildren<TMP_Text>().text=="Kaydırma: Izgaraya göre",
                "Projected swipe preference lost its Turkish label.");
            Click(menu,"Swipe mode");
            Require(!GridSwipeMapping.FollowGrid && Find(menu,"Swipe mode").GetComponentInChildren<TMP_Text>().text=="Kaydırma: Klasik",
                "Player could not restore classic swipe mode.");
            for(int i=0;i<descriptions.Length;i++)Require(!string.IsNullOrWhiteSpace(CampaignTheme.Description(i)) &&
                CampaignTheme.Description(i)!=descriptions[i],"Chapter fallback kept its English text: "+i);
            Click(menu,"Reset");
            Require(TextNamed(menu,"Title").text=="İlerleme silinsin mi?","Turkish destructive-action confirmation was not translated.");
            Click(menu,"Cancel reset");Click(menu,"Close");Click(menu,"Atlas");Click(menu,"Stage 01");
            Require(TextNamed(menu,"Route record").text.Contains("Eski rota tamamlandı.") &&
                TextNamed(menu,"Chapter name").text=="Röle Sahası","Localized legacy clear or chapter heading is missing.");
            Click(menu,"Back");
            VerifyVirtualBounds(menu); // same actual pages and safe-area variants in the longer second language
            ProgressManager.MarkLevelComplete(1,2,9.3f,32);
            Click(menu,"Atlas");Click(menu,"Stage 01");
            string current=TextNamed(menu,"Route record").text;
            Require(current.Contains("Atlas derecesi: A") && current.Contains("32 hamle") && current.Contains("9,3 sn") &&
                !current.Contains("Eski rota"),"New record did not supersede the archive in its native locale.");
            Click(menu,"Back");Click(menu,"Settings");Click(menu,"Language");Click(menu,"Close");
            ProgressManager.BeginTemporarySession();
            Click(menu,"Atlas");Click(menu,"Back");
            Require(!CampaignLocale.IsTurkish && ProgressManager.UnlockedLevel==1 && ProgressManager.GetStars(1)==0 &&
                Find(menu,"Continue").GetComponentInChildren<TMP_Text>().text=="Begin route","Failed to restore clean replay entry.");
        }

        private static void VerifyVirtualBounds(MainMenuController menu)
        {
            var viewport=menu.GetComponentInChildren<InterfaceViewport>();
            Require(viewport!=null,"No responsive viewport on menu.");
            // These are *usable* viewports, not claimed on-device renders. They include offset notch and home bar cases.
            var frames=SafeFrames();
            try
            {
                foreach(bool compact in new[]{true,false})
                {
                    viewport.PreviewCategoryForQA(compact);Canvas.ForceUpdateCanvases();
                    CheckVirtualPage(menu,frames,compact);
                    Click(menu,"Atlas");CheckVirtualPage(menu,frames,compact);
                    Click(menu,"Next chapter");CheckVirtualPage(menu,frames,compact);
                    Click(menu,"Previous chapter");Click(menu,"Back");
                    Click(menu,"Settings");CheckVirtualPage(menu,frames,compact);
                    Click(menu,"Reset");CheckVirtualPage(menu,frames,compact);
                    Click(menu,"Cancel reset");Click(menu,"Close");
                }
            }
            finally { viewport.PreviewCategoryForQA(null);Canvas.ForceUpdateCanvases(); }
            Require(Find(menu,"Continue").IsInteractable(),"Virtual layout review did not restore original cover.");
        }

        private static Rect[] SafeFrames()=>new[]{new Rect(0,0,320,568),new Rect(0,22,360,570),new Rect(0,34,390,763),new Rect(12,25,720,690),
            new Rect(0,0,568,320),new Rect(47,21,750,350),new Rect(0,0,1024,768),new Rect(0,0,2560,1080)};
        private static void CheckVirtualPage(Component menu,Rect[] candidates,bool compact,string frameName="Drawing frame")
        {
            RectTransform frame=null;
            foreach(var t in menu.GetComponentsInChildren<RectTransform>(false)) if(t.name==frameName){frame=t;break;}
            Require(frame!=null,"Missing drawing frame.");
            var current=EventSystem.current!=null?EventSystem.current.currentSelectedGameObject:null;
            if(EventSystem.current!=null) Require(current!=null && current.activeInHierarchy && current.transform.IsChildOf(frame),
                "Focus leaked outside the active page after changing layout.");
            var buttons=menu.GetComponentsInChildren<Selectable>(false);
            var corners=new Vector3[4];
            foreach(Rect area in candidates)
            {
                float scale=InterfaceViewport.ScaleForSafeArea(area.width,area.height,out bool small);
                if(small!=compact)continue;
                var boxes=new List<Rect>();var names=new List<string>();
                foreach(var b in buttons)
                {
                    b.GetComponent<RectTransform>().GetWorldCorners(corners);
                    Vector2 bl=area.center+(Vector2)frame.InverseTransformPoint(corners[0])*scale;
                    Vector2 tr=area.center+(Vector2)frame.InverseTransformPoint(corners[2])*scale;
                    Rect box=Rect.MinMaxRect(bl.x,bl.y,tr.x,tr.y);
                    Require(box.xMin>=area.xMin-.5f && box.xMax<=area.xMax+.5f && box.yMin>=area.yMin-.5f && box.yMax<=area.yMax+.5f,
                        "Safe-area clip ("+area.width+" x "+area.height+"): "+b.name);
                    // Active targets remain usable even in the historical 568x320 landscape viewport.
                    Require(box.width>=24 && box.height>=24,"Undersized target for virtual viewport: "+b.name);
                    for(int i=0;i<boxes.Count;i++)
                    {
                        Rect other=boxes[i];
                        float w=Mathf.Min(box.xMax,other.xMax)-Mathf.Max(box.xMin,other.xMin);
                        float h=Mathf.Min(box.yMax,other.yMax)-Mathf.Max(box.yMin,other.yMin);
                        Require(w<=1 || h<=1,"Virtual targets overlap: "+b.name+" and "+names[i]);
                    }
                    boxes.Add(box);names.Add(b.name);
                }
            }
        }

        private static Button Find(Component root,string name)
        {
            foreach(var b in root.GetComponentsInChildren<Button>(false))
                if(b.gameObject.activeInHierarchy && b.name==name) return b;
            throw new InvalidOperationException("Missing active menu control: "+name);
        }
        private static void Click(Component root,string name)
        {
            var b=Find(root,name);
            Require(b.IsInteractable(),"Button disabled: "+name);
            b.onClick.Invoke(); Canvas.ForceUpdateCanvases();
        }
        private static void Require(bool valid,string message)
        {
            if(!valid) throw new InvalidOperationException("[Cube Shift UI QA] "+message);
        }
        private static void CheckButtonGeometry(MainMenuController menu)
        {
            if(Screen.width<16 || Screen.height<16) return; // null-device runs may not expose a GameView
            Canvas.ForceUpdateCanvases();
            Rect bounds=Screen.safeArea;
            if(bounds.width<=1 || bounds.height<=1) bounds=new Rect(0,0,Screen.width,Screen.height);
            var active=menu.GetComponentsInChildren<Selectable>(false);
            var boxes=new List<Rect>();var names=new List<string>();
            var corners=new Vector3[4];
            foreach(var b in active)
            {
                if(!b.gameObject.activeInHierarchy) continue;
                var rc=b.GetComponent<RectTransform>();rc.GetWorldCorners(corners);
                Vector2 bl=RectTransformUtility.WorldToScreenPoint(null,corners[0]);
                Vector2 tr=RectTransformUtility.WorldToScreenPoint(null,corners[2]);
                var rect=Rect.MinMaxRect(bl.x,bl.y,tr.x,tr.y);
                Require(rect.width>1 && rect.height>1 && rect.xMin>=bounds.xMin-2 && rect.xMax<=bounds.xMax+2 &&
                    rect.yMin>=bounds.yMin-2 && rect.yMax<=bounds.yMax+2,"Button clipped outside safe frame: "+b.name);
                for(int i=0;i<boxes.Count;i++)
                {
                    Rect other=boxes[i];
                    float width=Mathf.Min(rect.xMax,other.xMax)-Mathf.Max(rect.xMin,other.xMin);
                    float height=Mathf.Min(rect.yMax,other.yMax)-Mathf.Max(rect.yMin,other.yMin);
                    Require(width<=2 || height<=2,"Buttons overlap: "+b.name+" and "+names[i]);
                }
                boxes.Add(rect);names.Add(b.name);
            }
        }
    }
}
#endif

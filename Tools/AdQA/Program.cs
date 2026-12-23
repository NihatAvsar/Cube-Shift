using System;
using System.Reflection;
using CubeShift.Core;
using UnityEngine;
using UnityEngine.SceneManagement;
using GoogleMobileAds.Api;
using GoogleMobileAds.Common;
using U=UnityEngine.Object;

internal static class Program
{
    private static int checks,cases;
    private static void Need(bool value,string label){checks++;if(!value)throw new Exception(label);}
    private static void Start(int stage,bool done=false)
    {
        SceneManager.Travel($"Level_{stage:00}");
        AdManager.PrepareChapterBreak(stage,done);
    }
    private static void Clear(int stage,bool done=false)=>AdManager.NotifyChapterClear(stage,done);
    private static void Pump()=>MobileAdsEventExecutor.Pump();
    private static void Reset()
    {
        U.DestroyAll();MobileAdsEventExecutor.Reset();MobileAds.Reset();InterstitialAd.Reset();Application.Reset();
    }
    private static void InitAndStart(int stage)
    {
        Start(stage);MobileAds.Finish();Pump();
    }
    private static void Config(bool enabled)
    {
        typeof(AdManager).GetField("showAdEveryNLevels",BindingFlags.Instance|BindingFlags.NonPublic)
            .SetValue(AdManager.Instance,enabled?2:0);
    }

    private static void PurePolicy()
    {
        var p=new ChapterBreakAdPolicy();
        for(int stage=-4;stage<=54;stage++)
        for(int input=0;input<64;input++)
        {
            p.Cancel();
            bool done=(input&1)!=0,entry=(input&2)!=0,loadAllowed=(input&4)!=0,
                success=(input&8)!=0,atClear=(input&16)!=0,ready=(input&32)!=0;
            bool expectedEligible=stage is 10 or 20 or 30 or 40 && !done;
            Need(ChapterBreakAdPolicy.Eligible(stage,done)==expectedEligible,"eligibility");
            bool candidate=p.BeginStage(stage,done,entry);long ticket=p.CurrentTicket;
            bool loaded=p.TryBeginLoad(ticket,loadAllowed);
            bool retained=p.FinishLoad(ticket,success,loadAllowed);
            bool shown=p.OnClear(stage,done,atClear,ready);
            Need(candidate==(expectedEligible&&entry),"candidate");
            Need(loaded==(candidate&&loadAllowed),"load decision");
            Need(retained==(loaded&&success),"handle acceptance");
            Need(shown==(retained&&atClear&&ready),"clear decision");
            Need(!p.OnClear(stage,done,true,true) && !p.FinishLoad(ticket,true,true),"one opportunity only");
            cases++;
        }
        Console.WriteLine($"PASS: {cases} pure eligibility/readiness combinations.");
    }

    private static void Adapter()
    {
        Reset();
        for(int stage=1;stage<=50;stage++)
            if(stage%10!=0 || stage==50) {Start(stage);Clear(stage);}
        foreach(int stage in new[]{10,20,30,40}){Start(stage,true);Clear(stage,true);}
        Start(0);Clear(0);
        Application.isBatchMode=true;Start(10);Clear(10);Application.isBatchMode=false;
        Application.isFocused=false;Start(10);Clear(10);Application.isFocused=true;
        Application.internetReachability=NetworkReachability.NotReachable;Start(10);Clear(10);
        Application.internetReachability=NetworkReachability.ReachableViaLocalAreaNetwork;
        Clear(10); // internet restoration cannot create a late show/request
        Need(MobileAds.InitCalls==0 && InterstitialAd.LoadCalls==0 && InterstitialAd.ShowCalls==0 && U.ComponentCount==0,
            "no eager setup on regular/replayed/preview/offline stages");

        // Clear before SDK initialization finishes; when callback arrives the opportunity is gone.
        Start(10);AdManager.PrepareChapterBreak(10,false);
        Need(MobileAds.InitCalls==1 && InterstitialAd.LoadCalls==0,"one lazy initialization");
        Clear(10);MobileAds.Finish();Pump();
        Need(InterstitialAd.LoadCalls==0 && InterstitialAd.ShowCalls==0,"late initialization cannot queue a request");

        // Clear while native load is outstanding; delayed handle is immediately destroyed.
        Start(20);AdManager.PrepareChapterBreak(20,false);
        Need(InterstitialAd.LoadCalls==1,"one preload");
        Clear(20);InterstitialAd late=InterstitialAd.Finish();Pump();
        Need(late.OwnDisposals==1 && late.OwnShows==0 && InterstitialAd.ShowCalls==0,"late completion discarded");

        Start(30);var ready=InterstitialAd.Finish();Pump();
        Need(ready.OwnShows==0 && ready.OwnDisposals==0,"load itself never shows");
        Clear(20);Need(ready.OwnDisposals==0,"stale clear must not discard ready current candidate");
        Clear(30);Clear(30);AdManager.PrepareChapterBreak(30,false);
        Need(ready.OwnShows==1 && InterstitialAd.ShowCalls==1 && InterstitialAd.LoadCalls==2,"exactly one immediate boundary show");
        ready.Close();ready.Fail();Pump();
        Need(ready.OwnDisposals==1 && InterstitialAd.LoadCalls==2,"completion/failure release once, no post-ad preload");

        Start(40);var unreachable=InterstitialAd.Finish();Pump();
        Application.internetReachability=NetworkReachability.NotReachable;
        Clear(40);Application.Reset();Clear(40);
        Need(unreachable.OwnDisposals==1 && unreachable.OwnShows==0,"offline at result skips cached ad permanently");

        // Background, OS focus and in-game overlays forfeit instead of postponing.
        Start(40);
        U.Lifecycle("OnApplicationPause",true);U.Lifecycle("OnApplicationPause",false);
        var afterSuspend=InterstitialAd.Finish();Pump();AdManager.PrepareChapterBreak(40,false);Clear(40);
        Need(afterSuspend.OwnShows==0 && afterSuspend.OwnDisposals==1,"backgrounded request can't revive after return");
        Start(40);var behindOverlay=InterstitialAd.Finish();Pump();
        Time.timeScale=0;U.Tick();Time.timeScale=1;AdManager.PrepareChapterBreak(40,false);Clear(40);
        Need(behindOverlay.OwnShows==0 && behindOverlay.OwnDisposals==1,"paused overlay forfeits prepared ad");
        Start(40);U.Lifecycle("OnApplicationFocus",false);U.Lifecycle("OnApplicationFocus",true);
        var afterFocus=InterstitialAd.Finish();Pump();Clear(40);
        Need(afterFocus.OwnDisposals==1 && afterFocus.OwnShows==0,"focus loss forfeits pending handle");
        Start(40);Application.internetReachability=NetworkReachability.NotReachable;U.Tick();Application.Reset();
        var afterReconnect=InterstitialAd.Finish();Pump();Clear(40);
        Need(afterReconnect.OwnDisposals==1 && afterReconnect.OwnShows==0,"network loss cannot defer an impression");

        // Retrying an unfinished scene creates a fresh ticket, invalidating orphaned callbacks.
        Start(10);Start(10);
        var old=InterstitialAd.Finish();Pump();
        Need(old.OwnDisposals==1 && old.OwnShows==0,"retry invalidates stale request");
        var current=InterstitialAd.Finish();Pump();
        SceneManager.Travel("MainMenu");
        Need(current.OwnDisposals==1 && current.OwnShows==0,"leaving destroys unused prepared ad");
        Clear(10);Need(InterstitialAd.ShowCalls==1,"no callback can show on menu");

        Start(20);var unsupported=InterstitialAd.Finish(new InterstitialAd{CanShow=false});Pump();
        Clear(20);Need(unsupported.OwnShows==0 && unsupported.OwnDisposals==1,"expired/unready skip");
        Start(30);var unfocused=InterstitialAd.Finish();Pump();
        Application.isFocused=false;Clear(30);Application.isFocused=true;Clear(30);
        Need(unfocused.OwnShows==0 && unfocused.OwnDisposals==1,"unfocused result skipped permanently");
        Start(40);var readinessError=InterstitialAd.Finish(new InterstitialAd{ThrowOnCanShow=true});Pump();
        Clear(40);Need(readinessError.OwnShows==0 && readinessError.OwnDisposals==1,"SDK readiness exception is optional");

        Start(10);var failedShow=InterstitialAd.Finish(new InterstitialAd{ThrowOnShow=true});Pump();
        Clear(10);Clear(10);
        Need(failedShow.OwnShows==1 && failedShow.OwnDisposals==1,"SDK presentation exception releases consumed resource");
        Start(20);Config(false);var disabled=InterstitialAd.Finish();Pump();Clear(20);
        Need(disabled.OwnDisposals==1 && disabled.OwnShows==0,"config change discards pending handle");
        int priorLoads=InterstitialAd.LoadCalls;
        Start(30);Clear(30);
        Need(InterstitialAd.LoadCalls==priorLoads,"legacy nonpositive setting disables loads");
        Config(true);

        Start(30);var live=InterstitialAd.Finish();Pump();U.DestroyAll();
        Need(live.OwnDisposals==1,"manager teardown releases unshown handle");

        // SDK load/initialize exceptions must not block progression or cause repeated attempts.
        Reset();MobileAds.ThrowOnInit=true;Start(10);AdManager.PrepareChapterBreak(10,false);Clear(10);
        Need(MobileAds.InitCalls==1 && InterstitialAd.LoadCalls==0,"failed initialization no same-stage retry");
        MobileAds.ThrowOnInit=false;Start(20);MobileAds.Finish(false);Pump();
        AdManager.PrepareChapterBreak(20,false);Clear(20);
        Need(InterstitialAd.LoadCalls==0,"null SDK status stays skipped");
        Start(30);InterstitialAd.ThrowOnLoad=true;MobileAds.Finish();Pump();
        AdManager.PrepareChapterBreak(30,false);Clear(30);
        Need(InterstitialAd.LoadCalls==1 && InterstitialAd.ShowCalls==0,"failed load no same-stage retry");
        InterstitialAd.ThrowOnLoad=false;Start(40);var errorAd=InterstitialAd.Finish(new InterstitialAd(),true);Pump();
        Need(errorAd.OwnDisposals==1,"error callback with handle cleaned");
        Clear(40);Need(InterstitialAd.ShowCalls==0,"all failure paths no impression");

        // Teardown during a load leaves callback with no current owner; dispose that returned handle.
        Start(10);U.DestroyAll();var orphan=InterstitialAd.Finish();Pump();
        Need(orphan.OwnDisposals==1 && orphan.OwnShows==0,"destroyed owner discards late handle");
        Reset();
    }

    public static int Main()
    {
        PurePolicy();Adapter();
        Console.WriteLine($"PASS: {checks} assertions; production policy + Android adapter using only fake SDK/Unity callbacks. No SDK traffic, device impression or real ad.");
        return 0;
    }
}

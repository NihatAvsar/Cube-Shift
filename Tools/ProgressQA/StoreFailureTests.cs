using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using CubeShift.Core;
using UnityEngine;

// Two independent layers: a fake platform staging/durable store and the real Atlas
// PlayerPrefs wrapper. Faults are synthetic; no device data or disk is touched.
internal static class StoreFailureTests
{
    const string P="CubeShift.Progress.";
    static int checks;
    static void Need(bool truth,string label){checks++;if(!truth)throw new Exception("storage acceptance: "+label);}
    static void Reload() {
        typeof(CampaignPreferences).GetMethod("ResetSession",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,null);
        CampaignLocale.RefreshFromStore();
    }
    static void Fresh(){PlayerPrefs.Empty();Reload();}
    static bool Equal(Dictionary<string,object>a,Dictionary<string,object>b)=>a.Count==b.Count&&a.All(kv=>b.TryGetValue(kv.Key,out var v)&&Equals(kv.Value,v));
    static bool Mutation(string op)=>op=="set"||op=="delete"||op=="flush";
    internal static void Run()
    {
        Fresh();
        Func<Exception>[] faults={ ()=>new IOException("full"),()=>new UnauthorizedAccessException("locked"),()=>new PlayerPrefsException() };
        int interruptionSites=0;
        // Discover the real writer sequence, then inject every mutation/flush boundary.
        int commits=0;PlayerPrefs.Fault=(op,k)=>{if(Mutation(op))commits++;return null;};
        ProgressManager.MarkLevelComplete(2,3,12,7);Need(commits>=6,"real finish writes");
        foreach(var make in faults)for(int stop=1;stop<=commits;stop++)
        {
            Fresh();PlayerPrefs.SetString("Vendor.Unrelated","untouched");PlayerPrefs.SetFloat(P+"BestTime.2",3.5f);PlayerPrefs.Save();
            var old=PlayerPrefs.DurableCopy();int i=0,blocked=0;
            PlayerPrefs.Fault=(op,k)=>Mutation(op)&&++i==stop ? make():null;
            ProgressManager.MarkLevelComplete(2,3,12,7);
            Need(ProgressManager.IsSessionOnly&&!ProgressManager.PreservedOlderSave,"interruption is explicit");
            Need(ProgressManager.IsCompleted(2)&&ProgressManager.GetStars(2)==3&&ProgressManager.GetBestMoves(2)==7&&
                ProgressManager.UnlockedLevel==3&&ProgressManager.GetBestTime(2)==12,"complete and next live in RAM");
            Need(Equal(old,PlayerPrefs.DurableCopy()),"failed platform flush left previous durable snapshot");
            PlayerPrefs.Fault=(op,k)=>{if(Mutation(op)){blocked++;return make();}return null;};
            ProgressManager.MarkLevelComplete(3,2,9,8);ProgressManager.MarkLevelStarted(4);
            Need(ProgressManager.IsCompleted(3)&&ProgressManager.LastPlayedLevel==4&&blocked==0,"ordinary next play does not hammer unavailable store");
            Need(!ProgressManager.TrySaveSession()&&blocked==1&&Equal(old,PlayerPrefs.DurableCopy()),"exactly one failing explicit retry");
            PlayerPrefs.Fault=null;Need(ProgressManager.TrySaveSession()&&!ProgressManager.IsSessionOnly,"explicit successful recovery");
            PlayerPrefs.Restart();Reload();Need(ProgressManager.GetBestMoves(2)==7&&ProgressManager.GetStars(3)==2&&ProgressManager.UnlockedLevel==4,"actual saved/reopened state");
            Need(PlayerPrefs.GetString("Vendor.Unrelated","")=="untouched"&&PlayerPrefs.GetFloat(P+"BestTime.2",0)==3.5f,"foreign and legacy fields unchanged");
            interruptionSites++;
        }
        Fresh();PlayerPrefs.SetInt(P+"UnlockedLevel",45);PlayerPrefs.SetInt(P+"LastPlayedLevel",44);
        PlayerPrefs.SetString("Vendor.Unrelated","previous");PlayerPrefs.Save();var legacy=PlayerPrefs.DurableCopy();
        PlayerPrefs.Fault=(op,k)=>op=="read"?new IOException("read blocked"):null;
        Need(ProgressManager.UnlockedLevel==1&&ProgressManager.IsSessionOnly,"cold unreadable starts safely");
        ProgressManager.MarkLevelComplete(1,3,15,4);PlayerPrefs.Fault=null;
        Need(!ProgressManager.TrySaveSession()&&ProgressManager.PreservedOlderSave&&Equal(legacy,PlayerPrefs.DurableCopy()),"do not lower an unseen old unlock on retry");
        Need(ProgressManager.IsCompleted(1)&&ProgressManager.UnlockedLevel==2,"refused disk merge retains session run");
        ProgressManager.ResetProgress();Need(ProgressManager.UnlockedLevel==1&&!ProgressManager.IsCompleted(1),"confirmed local-only reset affects session");
        Need(!ProgressManager.TrySaveSession()&&Equal(legacy,PlayerPrefs.DurableCopy()),"blind reset cannot delete hidden durable progress");
        PlayerPrefs.Restart();Reload();Need(ProgressManager.UnlockedLevel==45&&ProgressManager.LastPlayedLevel==44,"old save still opens");
        // An empty store that becomes readable CAN accept the new campaign.
        Fresh();PlayerPrefs.Fault=(op,k)=>op=="read"?new PlayerPrefsException():null;
        Need(ProgressManager.UnlockedLevel==1,"new unreadable profile");ProgressManager.MarkLevelComplete(1,2,5,6);
        PlayerPrefs.Fault=null;Need(ProgressManager.TrySaveSession(),"no existing keys to conflict");
        PlayerPrefs.Restart();Reload();Need(ProgressManager.GetBestMoves(1)==6&&ProgressManager.IsUnlocked(2),"fresh protected upgrade durable");
        // Known reads survive subsequent lost read access; recovery never hides unrelated errors.
        Fresh();PlayerPrefs.SetInt(P+"UnlockedLevel",12);PlayerPrefs.Save();Need(ProgressManager.UnlockedLevel==12,"read known");
        PlayerPrefs.Fault=(op,k)=>op=="read"?new UnauthorizedAccessException():null;Need(ProgressManager.UnlockedLevel==12&&ProgressManager.IsSessionOnly,"last known value retained");
        PlayerPrefs.Fault=null;Need(ProgressManager.TrySaveSession(),"retry previously known store");
        Fresh();PlayerPrefs.Fault=(op,k)=>op=="set"?new InvalidOperationException("programming failure"):null;bool propagated=false;
        try{ProgressManager.MarkLevelComplete(1,1,1,1);}catch(InvalidOperationException){propagated=true;}
        Need(propagated&&!ProgressManager.IsSessionOnly,"unexpected code bugs are not swallowed");
        Fresh();PlayerPrefs.SetString("CubeShift.Audio.Fixture","retain");PlayerPrefs.Save();
        PlayerPrefs.Fault=(op,k)=>op=="flush"?new PlayerPrefsException():null;ProgressManager.MarkLevelComplete(1,1,3,8);
        for(int x=0;x<4;x++){ProgressManager.ResetProgress();for(int n=1;n<=50;n++)ProgressManager.MarkLevelComplete(n,3,n,n+3);}
        Need(ProgressManager.IsSessionOnly&&ProgressManager.CountCompleted(50)==50,"bounded repeated full campaign/reset in one memory session");
        PlayerPrefs.Fault=null;Need(ProgressManager.TrySaveSession(),"whole-session retry flushed");PlayerPrefs.Restart();Reload();
        Need(ProgressManager.CountCompleted(50)==50&&PlayerPrefs.GetString("CubeShift.Audio.Fixture","")=="retain","reboot preserved 50 current results + unrelated settings");
        Fresh();Console.WriteLine($"PASS: actual progress wrapper under {interruptionSites} injected write/flush interruptions, three platform exception classes, cold unreadable older-save protection, explicit retry + reboot, {checks} checks; no OS/device failure simulated as native evidence.");
    }
}

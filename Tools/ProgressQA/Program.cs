using System;
using System.Collections.Generic;
using CubeShift.Core;
using UnityEngine;

// Actual production rules, save migration, rank boundaries, retry bests and full-game
// progression are compiled into this executable. Only the machine's PlayerPrefs and
// two pure Mathf operations are shimmed. No Unity installation or player data required.
static class Program
{
    private static int checks;
    private static void Assert(bool value, string label)
    {
        ++checks;
        if (!value) throw new InvalidOperationException("FAIL: " + label);
    }
    public static void Main(string[] args)
    {
        if (Array.IndexOf(args,"--minimal-locale")>=0)
        {
            // A separate process with invariant-only run-time data (not a claim about any phone).
            if(!Equals(Environment.GetEnvironmentVariable("DOTNET_SYSTEM_GLOBALIZATION_INVARIANT"),"1"))
                throw new Exception("--minimal-locale requires the invariant-only runtime profile");
            var before=System.Globalization.CultureInfo.CurrentCulture;
            Assert(!CampaignLocale.IsTurkish && CampaignLocale.Upper("ice")=="ICE","English boot without a Turkish culture table");
            Assert(12.4f.ToString("0.0",CampaignLocale.Culture)=="12.4","English timer retained");
            CampaignLocale.SetTurkish(true);
            Assert(CampaignLocale.T("first room","ilk oda")=="ilk oda","Turkish strings available");
            Assert(CampaignLocale.Upper("ilk ışık · özgür · çığöşü")=="İLK IŞIK · ÖZGÜR · ÇIĞÖŞÜ","all Turkish uppercase in fallback");
            Assert(12.4f.ToString("0.0",CampaignLocale.Culture)=="12,4","Turkish clock with no ICU table");
            Assert(CampaignLocale.Culture.IsReadOnly&&object.Equals(System.Globalization.CultureInfo.CurrentCulture,before),"no process-wide locale edits");
            CampaignLocale.SetTurkish(false);Assert(CampaignLocale.T("Back","Geri")=="Back","switch back");
            Console.WriteLine($"PASS {checks} EN/TR startup, alphabet and time-format assertions with invariant-only runtime data.");return;
        }
        StoreFailureTests.Run();
        GamepadPolicyTests.Run();
        PersonalRouteTests.Run();
        BoardSurveyTests.Run();
        SceneryTests.Run(args);
        LightPassTests.Run();
        FinishTests.Run();FinishTests.ContactRun();
        const string prefix = "CubeShift.Progress.";
        Assert(ProgressManager.UnlockedLevel == 1 && ProgressManager.LastPlayedLevel == 1, "fresh save");
        for (int n=1; n<=50; n++)
        {
            Assert(CampaignRules.SceneNumber($"Level_{n:00}") == n, "scene mapping "+n);
            Assert(ProgressManager.IsUnlocked(n) && !ProgressManager.IsUnlocked(n+1),"unlock boundary "+n);
            ProgressManager.MarkLevelStarted(n);
            ProgressManager.MarkLevelComplete(n, 2, 18f, 8);
            Assert(ProgressManager.GetBestMoves(n)==8 && ProgressManager.GetBestTime(n)==18f && ProgressManager.GetStars(n)==2,"save "+n);
            Assert(ProgressManager.CountCompleted(500)==n,"completed count "+n);
            Assert(ProgressManager.LastPlayedLevel==Math.Min(n+1,50),"continue "+n);
        }
        Assert(!ProgressManager.IsUnlocked(0) && !ProgressManager.IsUnlocked(51), "invalid unlock");
        Assert(CampaignRules.NextLevel(int.MaxValue) == 50, "overflow-safe next level");
        foreach(string name in new[]{null,"","MainMenu","Level_00","Level_51","Level_5","Test_01","Level_2X","Level_５０"})
            Assert(CampaignRules.SceneNumber(name)==0,"reject noncampaign scene "+name);
        // Retry: rank, best time and best moves each persist independently.
        ProgressManager.MarkLevelComplete(3,3,24,6);
        ProgressManager.MarkLevelComplete(3,1,10,15);
        Assert(ProgressManager.GetStars(3)==3 && ProgressManager.GetBestTime(3)==10 && ProgressManager.GetBestMoves(3)==6,"independent records");
        ProgressManager.MarkLevelComplete(3,1,float.NaN,0);
        Assert(ProgressManager.GetBestTime(3)==10 && ProgressManager.GetBestMoves(3)==6,"invalid records ignored");
        foreach(var badTime in new[]{float.NaN,float.NegativeInfinity,float.PositiveInfinity,-42f})
        {
            PlayerPrefs.SetFloat("CubeShift.Atlas.v1.BestTime.8",badTime);
            Assert(ProgressManager.GetBestTime(8)==0,"corrupt time becomes no record");
            ProgressManager.MarkLevelComplete(8,2,17,14);
            Assert(ProgressManager.GetBestTime(8)==17,"corrupt time recovers on legitimate clear");
        }
        int writes=PlayerPrefs.Writes;
        ProgressManager.MarkLevelComplete(51,3,2,1);
        ProgressManager.MarkLevelStarted(0);
        Assert(PlayerPrefs.Writes==writes,"test scenes cannot mutate save");
        for(int par=1; par<=200; par++)
        {
            Assert(CampaignRules.Grade(par,par)==3 && CampaignRules.Grade(par+1,par)==2,"S bound "+par);
            int a=CampaignRules.GradeAMoveLimit(par);
            Assert(CampaignRules.Grade(a,par)==2 && CampaignRules.Grade(a+1,par)==1,"A bound "+par);
        }
        Assert(CampaignRules.GradeAMoveLimit(int.MaxValue)==int.MaxValue,"overflow-safe A");
        Assert(CampaignRules.Grade(2,0)==1 && CampaignRules.Grade(0,12)==1,"no imaginary par");
        PlayerPrefs.SetFloat("CubeShift.Audio.Music",.3f);
        PlayerPrefs.SetString(PersonalRouteTape.Prefix+8,"test archived run");
        ProgressManager.ResetProgress();
        Assert(PlayerPrefs.GetString(PersonalRouteTape.Prefix+8,"")=="","confirmed reset removes personal route");
        Assert(ProgressManager.UnlockedLevel==1 && ProgressManager.CountCompleted(50)==0,"reset");
        Assert(PlayerPrefs.GetFloat("CubeShift.Audio.Music",0f)==.3f,"reset preserves preferences");
        // Test exact legacy key names, including the original L25 -> nonexistent L26 save.
        PlayerPrefs.SetInt(prefix+"UnlockedLevel",26); PlayerPrefs.SetInt(prefix+"LastPlayedLevel",26);
        PlayerPrefs.SetInt(prefix+"Completed.25",1); PlayerPrefs.SetInt(prefix+"Stars.25",3);
        PlayerPrefs.SetInt(prefix+"BestMoves.25",2); PlayerPrefs.SetFloat(prefix+"BestTime.25",1.5f);
        int beforeMigration = PlayerPrefs.Writes;
        for(int i=0;i<3;i++)
        {
            Assert(ProgressManager.IsCompleted(25) && ProgressManager.GetStars(25)==0 && ProgressManager.LastPlayedLevel==26,"legacy progress preserved");
            Assert(ProgressManager.HasLegacyRecord(25) && ProgressManager.GetLegacyStars(25)==3,"existing mastery is historical");
            Assert(ProgressManager.GetLegacyBestMoves(25)==2 && ProgressManager.GetLegacyBestTime(25)==1.5f,"historic records intact");
            Assert(ProgressManager.GetBestMoves(25)==0 && ProgressManager.GetBestTime(25)==0,"no impossible inherited target");
        }
        Assert(beforeMigration==PlayerPrefs.Writes,"idempotent and non-destructive load");
        ProgressManager.MarkLevelComplete(25,2,66f,31);
        Assert(ProgressManager.GetStars(25)==2 && ProgressManager.GetBestMoves(25)==31 && ProgressManager.GetBestTime(25)==66,"replay establishes new Atlas personal best");
        Assert(ProgressManager.GetLegacyStars(25)==3 && ProgressManager.GetLegacyBestMoves(25)==2 && ProgressManager.GetLegacyBestTime(25)==1.5f,"replay does not overwrite old records");
        Assert(!ProgressManager.HasLegacyRecord(26) && ProgressManager.GetLegacyStars(26)==0,"no fictional legacy expansion progress");
        PlayerPrefs.SetInt(prefix+"UnlockedLevel",int.MaxValue);
        PlayerPrefs.SetInt(prefix+"LastPlayedLevel",int.MaxValue);
        Assert(ProgressManager.UnlockedLevel==50 && ProgressManager.LastPlayedLevel==50,"corrupt high clamp");
        PlayerPrefs.SetInt(prefix+"UnlockedLevel",0);
        Assert(ProgressManager.UnlockedLevel==1 && ProgressManager.LastPlayedLevel==1,"corrupt low clamp");
        // Automatic batch mode always keeps the real same-product save untouched.
        Assert(!CampaignLocale.IsTurkish && CampaignLocale.T("English","Türkçe")=="English","English default");
        int changed=0; CampaignLocale.Changed+=()=>changed++;
        CampaignLocale.SetTurkish(true); CampaignLocale.SetTurkish(true);
        Assert(changed==1 && CampaignLocale.T("English","Türkçe")=="Türkçe","one live change event");
        Assert(CampaignLocale.T("fallback","")== "fallback" && CampaignLocale.Upper("ilk ışık")=="İLK IŞIK","native casing and fallback");
        Assert(12.4f.ToString("0.0",CampaignLocale.Culture)=="12,4","Turkish time decimal");
        // Entering a selected-stage editor preview creates a new in-memory ledger even
        // without batch mode. It cannot change real unlocks if an author jumps to stage 50.
        int previousUnlock=PlayerPrefs.GetInt(prefix+"UnlockedLevel",0);
        UnityEditor.SessionState.PreviewScene="Assets/Scenes/Level_50.unity";
        int beforePreview=PlayerPrefs.Writes;
        Assert(CampaignPreferences.InTemporarySession,"preview state explicitly exposed");
        CampaignPreferences.SetString("quality","Mobile");
        Assert(CampaignPreferences.GetString("quality","")=="Mobile" && PlayerPrefs.GetString("quality","")=="","preview string isolation");
        CampaignPreferences.DeleteKey("quality");
        Assert(CampaignPreferences.GetString("quality","default")=="default","preview string deletion");
        ProgressManager.MarkLevelComplete(50,3,3,1);
        Assert(ProgressManager.GetStars(50)==3 && ProgressManager.UnlockedLevel==50,"preview can play arbitrary stage");
        Assert(PlayerPrefs.Writes==beforePreview && previousUnlock==PlayerPrefs.GetInt(prefix+"UnlockedLevel",0),"preview does not unlock real stages");
        bool prevented=false;
        try { ProgressManager.SeedLegacyForQA(1,2,2,2); } catch(InvalidOperationException) { prevented=true; }
        Assert(prevented,"seed refuses nonbatch use");
        UnityEditor.SessionState.PreviewScene=null;
        int persistentWrites=PlayerPrefs.Writes;
        Application.isBatchMode=true;
        ProgressManager.BeginTemporarySession();
        Assert(!CampaignLocale.IsTurkish,"isolated test language is fresh");
        ProgressManager.SeedLegacyForQA(2,2,8,7);
        Assert(ProgressManager.HasLegacyRecord(2) && ProgressManager.GetStars(2)==0,"seeded legacy menu state");
        CampaignLocale.SetTurkish(true); ProgressManager.ResetProgress();
        Assert(CampaignLocale.IsTurkish && !ProgressManager.HasLegacyRecord(2) && !ProgressManager.IsCompleted(2),"explicit reset erases historic results, not locale");
        ProgressManager.MarkLevelComplete(5,3,11,7);
        Assert(ProgressManager.GetStars(5)==3 && ProgressManager.IsUnlocked(6),"batch progress recorded");
        ProgressManager.ResetProgress();
        Assert(PlayerPrefs.Writes==persistentWrites && PlayerPrefs.GetInt(prefix+"Completed.25",0)==1,"no QA writes to user save");
        ProgressManager.BeginTemporarySession();
        Assert(ProgressManager.UnlockedLevel==1 && ProgressManager.CountCompleted(50)==0,"explicit QA reset");
        Console.WriteLine($"PASS {checks} assertions against production progression/rank code.");
    }
}

namespace UnityEngine
{
    public static class Mathf
    {
        public static int Max(int x,int y)=>Math.Max(x,y);
        public static float Max(float x,float y)=>Math.Max(x,y);
        public static int Min(int x,int y)=>Math.Min(x,y);
        public static int Clamp(int x,int a,int b)=>Math.Clamp(x,a,b);
    }
    public static class Application { public static bool isBatchMode; }
    public enum RuntimeInitializeLoadType { SubsystemRegistration }
    public sealed class RuntimeInitializeOnLoadMethodAttribute : Attribute
    { public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType _) {} }
    public class PlayerPrefsException : System.Exception { }
    public static class PlayerPrefs
    {
        static Dictionary<string,object> cache=new(),disk=new();
        internal static Func<string,string,Exception> Fault;
        internal static int Attempts; public static int Writes {get;private set;}
        static void Call(string op,string k) { Attempts++; var e=Fault?.Invoke(op,k);if(e!=null)throw e; }
        static T Read<T>(string key,T fallback) { Call("read",key);return cache.TryGetValue(key,out var x)&&x is T t?t:fallback; }
        static void Write(string key,object v) { Call("set",key);cache[key]=v;Writes++; }
        public static bool HasKey(string k){Call("has",k);return cache.ContainsKey(k);}
        public static string GetString(string key,string d)=>Read(key,d);
        public static void SetString(string key,string s)=>Write(key,s);
        public static int GetInt(string key,int d)=>Read(key,d);
        public static float GetFloat(string key,float d)=>Read(key,d);
        public static void SetInt(string key,int n)=>Write(key,n);
        public static void SetFloat(string key,float n)=>Write(key,n);
        public static void DeleteKey(string key){Call("delete",key);cache.Remove(key);Writes++;}
        public static void Save(){Call("flush","");disk=new(cache);Writes++;}
        internal static void Empty(){Fault=null;cache=new();disk=new();Writes=Attempts=0;}
        internal static void Restart(){Fault=null;cache=new(disk);}
        internal static Dictionary<string,object> DurableCopy()=>new(disk);

    }
}

namespace UnityEditor
{
    public static class SessionState
    {
        public static string PreviewScene;
        public static string GetString(string key,string fallback) => key=="CubeShift.Editor.PreviewScene" ? PreviewScene ?? fallback : fallback;
    }
}

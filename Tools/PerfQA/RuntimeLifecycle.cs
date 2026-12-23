using System;
using System.IO;
using System.Reflection;
using System.Text.Json;
using CubeShift.Core;
using CubeShift.Diagnostics;
using UnityEngine;
using UnityEngine.SceneManagement;
using Unity.Profiling;
using U=UnityEngine.Object;

internal static class RuntimeLifecycle
{
    public static void Run(Action<bool,string> need)
    {
        string temporary=Path.Combine(Path.GetTempPath(),"cube-local-perf-fake-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temporary);
        var type=typeof(LocalPerfCapture);
        void Call(string method)=>type.GetMethod(method,BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,null);
        string file=Path.Combine(temporary,"LocalPerf","100-moves-last.json");
        JsonDocument Read()=>JsonDocument.Parse(File.ReadAllText(file));
        LevelManager Travel(string scene)
        {
            SceneManager.Travel(scene);
            var level=new GameObject("fake-level").AddComponent<LevelManager>();
            LevelManager.Instance=level;
            return level;
        }
        static double N(JsonElement obj,string key)=>obj.GetProperty(key).GetDouble();
        static JsonElement F(JsonElement report)=>report.GetProperty("frames");
        static string S(JsonElement obj,string key)=>obj.GetProperty(key).GetString();

        try
        {
            Application.persistentDataPath=temporary;
            Call("ResetSession");Call("ExplicitLaunchOptions");
            need(!LocalPerfCapture.IsActive && ProfilerRecorder.StartCalls==0 && !File.Exists(file),"default dev boot is inert");
            new GameObject("unarmed accidental scene component").AddComponent<LocalPerfCapture>();
            need(!LocalPerfCapture.IsActive && ProfilerRecorder.StartCalls==0 && !File.Exists(file),"unarmed component cannot capture");
            Application.isBatchMode=true;
            need(!LocalPerfCapture.BeginExplicit(),"batch environment cannot start");
            Application.isBatchMode=false;Application.isPlaying=false;
            need(!LocalPerfCapture.BeginExplicit(),"edit-time cannot start");
            Application.isPlaying=true;
            need(LocalPerfCapture.BeginExplicit() && !LocalPerfCapture.BeginExplicit() && LevelManager.ListenerCount==1,"one explicit listener");
            need(ProfilerRecorder.StartCalls==1 && !File.Exists(file),"no report/profiler duplicate");
            U.Tick(8);
            var a=Travel("Level_03");
            U.Tick(2000);U.Tick(16,0); // loading boundary, one valid GC-unknown frame
            for(int i=0;i<40;i++)a.Accepted();
            Time.timeScale=0;U.Tick(500);a.Accepted();Time.timeScale=1;
            U.Tick(1500);U.Tick(17,1,0); // resumed boundary, valid zero sample
            U.SignalFocus(false);a.Accepted();U.SignalFocus(true);
            U.Tick(1700);U.Tick(18,1,8);
            U.SignalPause(true);
            using(var checkpoint=Read())
            {
                var r=checkpoint.RootElement;
                need(S(r,"result")=="partial" && S(r,"reason")=="background-checkpoint-still-in-progress" &&
                    N(r,"acceptedCommands")==40 && ProfilerRecorder.DisposeCalls==0 && LocalPerfCapture.IsActive,
                    "background checkpoints, but capture stays active and excludes paused accepted event");
            }
            U.SignalPause(false);U.Tick(5000);U.Tick(19,1,4);
            a.IsTransitioning=true;U.Tick(2300);
            var b=Travel("Level_04");
            U.Tick(1800);U.Tick(20,1,1);
            a.Accepted(); // old manager cannot count stale event
            U.BeginFrame(22,1,2);
            for(int i=0;i<60;i++)b.Accepted();
            U.Late();
            need(LocalPerfCapture.IsActive,"doesn't finish in same frame as final command");
            U.Tick(21,1,0);
            using(var report=Read())
            {
                var r=report.RootElement;var frames=F(r);var gc=r.GetProperty("gcAllocatedInFrame");
                need(S(r,"result")=="complete" && S(r,"reason")=="100-accepted-commands" &&
                    N(r,"acceptedCommands")==100 && N(r,"sceneChanges")==2,"100 carries across scenes");
                need(N(frames,"maxMs")<23 && N(frames,"excludedFirstReturnOrSceneBoundary")>=5 &&
                    N(frames,"excludedTransitionOrResult")==1 && N(frames,"excludedPaused")==1,
                    "exclude actual fake loading, transition, focus and pause intervals");
                need(S(gc,"availability")=="partial" && N(gc,"sampledFrames")>0 && N(gc,"missingFrames")>0,
                    "valid marker samples mixed with explicit missing samples");
            }
            need(!LocalPerfCapture.IsActive && LevelManager.ListenerCount==0 && ProfilerRecorder.DisposeCalls==1,
                "successful target removes listener and recorder");

            ProfilerRecorder.Supported=false; // valid process, no allocation marker
            need(LocalPerfCapture.BeginExplicit(),"second explicit capture");
            U.Tick(15);U.Tick(12,0);b.Accepted();LocalPerfCapture.StopExplicit();
            using(var report=Read())
            {
                var r=report.RootElement;var gc=r.GetProperty("gcAllocatedInFrame");
                need(S(r,"result")=="partial" && S(r,"reason")=="manual-stop" && S(gc,"availability")=="unavailable" &&
                    gc.GetProperty("meanBytesOnSampledFrames").ValueKind==JsonValueKind.Null,"manual partial and absent marker");
            }
            need(LevelManager.ListenerCount==0,"stop unsubscribes");
            need(LocalPerfCapture.BeginExplicit(),"timeout capture");Time.timeScale=0;
            U.Tick(901000);Time.timeScale=1;
            using(var report=Read())need(S(report.RootElement,"reason")=="wall-time-limit","timeout while paused is partial");
            need(LocalPerfCapture.BeginExplicit(),"invalid clock capture");
            Time.realtimeSinceStartupAsDouble=double.NaN;U.Tick(10);
            using(var report=Read())need(S(report.RootElement,"reason")=="wall-clock-unavailable" &&
                report.RootElement.GetProperty("wallSeconds").ValueKind==JsonValueKind.Null,"broken wall clock stops with null");
            Time.realtimeSinceStartupAsDouble=0;
            ProfilerRecorder.Supported=true;
            need(LocalPerfCapture.BeginExplicit(),"quit capture");U.Tick(10);U.Tick(10);
            U.Quit();
            using(var report=Read())need(S(report.RootElement,"reason")=="app-quit-or-editor-stop","quit partial");
            need(LevelManager.ListenerCount==0 && ProfilerRecorder.DisposeCalls==2,"quit and completion dispose supported recorders");
            Console.WriteLine("PASS: actual capture runtime with fake Unity time/scenes/profiler: explicit-only activation, pause/scene/focus filtering, carry-over, checkpoint, target, manual/timeout/quit teardown (no hardware measurement).");
        }
        finally
        {
            U.DestroyAll();Directory.Delete(temporary,true);
        }
    }
}

using System;
using System.Globalization;
using System.Text.Json;
using CubeShift.Diagnostics;

internal static class Program
{
    private static int assertions;
    private static void Need(bool pass,string name){assertions++;if(!pass)throw new Exception(name);}
    private static void Eq(double actual,double expected,string name,double tolerance=.0001d)=>
        Need(Math.Abs(actual-expected)<=tolerance,name+" (not equal)");
    private static JsonElement E(JsonElement json,string property)=>json.GetProperty(property);
    private static double Read(JsonElement json,string property)=>E(json,property).GetDouble();
    private static string Str(JsonElement json,string property)=>E(json,property).GetString();
    private static void Null(JsonElement json,string property)=>Need(E(json,property).ValueKind==JsonValueKind.Null,property+" unavailable must be null");

    private static void FrameGate()
    {
        PerfFrameGate gate=default;
        Need(gate.Evaluate(FrameExcluded.NotCampaign,false)==FrameExcluded.NotCampaign,"menu");
        Need(gate.Evaluate(FrameExcluded.None,false)==FrameExcluded.Boundary,"entry delta discarded");
        Need(gate.Evaluate(FrameExcluded.None,true)==FrameExcluded.None,"continuing play");
        Need(gate.Evaluate(FrameExcluded.Paused,true)==FrameExcluded.Paused,"overlay");
        Need(gate.Evaluate(FrameExcluded.None,true)==FrameExcluded.Boundary,"resume delta discarded");
        Need(gate.Evaluate(FrameExcluded.None,true)==FrameExcluded.None,"resumed contiguous");
        gate.Invalidate(); // a lose/regain callback can occur before any observed frame
        Need(gate.Evaluate(FrameExcluded.None,true)==FrameExcluded.Boundary,"between-frames suspension");
        Need(gate.Evaluate(FrameExcluded.None,true)==FrameExcluded.None,"focus restored");
        Need(gate.Evaluate(FrameExcluded.UnfocusedOrSuspended,true)==FrameExcluded.UnfocusedOrSuspended,"background");
        Need(gate.Evaluate(FrameExcluded.TransitionOrResult,true)==FrameExcluded.TransitionOrResult,"result");
        Need(gate.Evaluate(FrameExcluded.None,false)==FrameExcluded.Boundary,"load interval");
        Need(gate.Evaluate(FrameExcluded.None,true)==FrameExcluded.None,"next canonical stage");
        Need(gate.Evaluate(FrameExcluded.None,false)==FrameExcluded.Boundary,"scene identity change");
        Need(gate.Evaluate(FrameExcluded.None,true)==FrameExcluded.None,"same scene stable");
    }

    private static void Statistics()
    {
        var s=new LocalPerfStats();
        // The caller sends only actual accepted voluntary events. Extra events cannot
        // overflow or re-arm the 100-command boundary; scene changes don't reset them.
        for(int i=1;i<=100;i++)
        {
            if(i==27 || i==64) s.NoteSceneChange();
            Need(s.RecordAcceptedCommand()==(i==100),"target crossing");
            Need(s.Accepted==i,"accepted count");
        }
        Need(s.ReachedTarget && !s.RecordAcceptedCommand() && s.Accepted==100,"target saturates");
        for(int i=1;i<=100;i++)Need(s.RecordFrame(i,i%2==0?(long?)i*100:null),"valid duration");
        s.Exclude(FrameExcluded.NotCampaign);s.Exclude(FrameExcluded.NotCampaign);
        s.Exclude(FrameExcluded.Paused);s.Exclude(FrameExcluded.Boundary);s.Exclude(FrameExcluded.UnfocusedOrSuspended);
        s.Exclude(FrameExcluded.TransitionOrResult);
        foreach(double invalid in new[]{0d,-1d,double.NaN,double.NegativeInfinity,double.PositiveInfinity,double.MaxValue,double.Epsilon})
            Need(!s.RecordFrame(invalid,23),"invalid duration");
        CultureInfo old=CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("tr-TR"); // JSON still invariant
            using var doc=JsonDocument.Parse(s.Report(CaptureEnd.Target,125.5,false));
            var r=doc.RootElement;var f=E(r,"frames");var gc=E(r,"gcAllocatedInFrame");
            Need(Str(r,"result")=="complete" && Str(r,"reason")=="100-accepted-commands","target report");
            Eq(Read(r,"wallSeconds"),125.5,"locale-independent decimal");
            Eq(Read(r,"acceptedCommands"),100,"accepted independent of scene changes");Eq(Read(r,"sceneChanges"),2,"scene count");
            Eq(Read(f,"kept"),100,"frame count");Eq(Read(f,"excludedTotal"),13,"excluded count");
            Eq(Read(f,"excludedInvalidDuration"),7,"corrupt sample exclusion");
            Eq(Read(f,"sumMs"),5050,"sum");Eq(Read(f,"meanMs"),50.5,"mean");
            Eq(Read(f,"p50Ms"),50,"p50 nearest rank");Eq(Read(f,"p95Ms"),95,"p95");
            Eq(Read(f,"p99Ms"),99,"p99");Eq(Read(f,"maxMs"),100,"max");
            Eq(Read(f,"over33_333ms"),67,"budget exceedances");Eq(Read(f,"hitchesAtLeast50ms"),51,"50ms hitches");
            Eq(Read(f,"hitchesAtLeast100ms"),1,"100ms hitches");
            Need(Str(gc,"availability")=="partial","partial GC");Eq(Read(gc,"sampledFrames"),50,"GC samples");
            Eq(Read(gc,"missingFrames"),50,"GC unavailable frames");
            Eq(Read(gc,"totalBytesOnSampledFrames"),255000,"GC bytes");Eq(Read(gc,"meanBytesOnSampledFrames"),5100,"GC mean");
            Eq(Read(gc,"maxBytesOnSampledFrames"),10000,"GC peak");
        }
        finally{CultureInfo.CurrentCulture=old;}
    }

    private static void MissingAndBounded()
    {
        var empty=new LocalPerfStats(2);
        using(var doc=JsonDocument.Parse(empty.Report(CaptureEnd.Timeout,901,true)))
        {
            var r=doc.RootElement;var f=E(r,"frames");var gc=E(r,"gcAllocatedInFrame");
            Need(Str(r,"result")=="partial" && Str(r,"reason")=="wall-time-limit","timeout partial");
            Eq(Read(f,"kept"),0,"no frames");Null(f,"meanMs");Null(f,"p50Ms");Null(f,"p95Ms");Null(f,"p99Ms");Null(f,"maxMs");
            Need(Str(gc,"availability")=="unavailable","missing recorder");
            Null(gc,"totalBytesOnSampledFrames");Null(gc,"meanBytesOnSampledFrames");Null(gc,"maxBytesOnSampledFrames");
        }
        empty.RecordFrame(8,null);empty.RecordFrame(10,-1);
        Need(empty.AtCapacity && !empty.RecordFrame(1000,123),"bounded");
        using(var doc=JsonDocument.Parse(empty.Report(CaptureEnd.FrameLimit,2,true)))
        {
            var r=doc.RootElement;var f=E(r,"frames");var gc=E(r,"gcAllocatedInFrame");
            Need(Str(r,"reason")=="frame-sample-limit" && Str(r,"result")=="partial","capacity partial");
            Eq(Read(f,"kept"),2,"no overflow");Eq(Read(f,"meanMs"),9,"mean remains bounded");
            Need(Str(gc,"availability")=="unavailable","negative marker not fabricated zero");
            Null(gc,"totalBytesOnSampledFrames");
        }
        var zero=new LocalPerfStats(4);
        zero.RecordAcceptedCommand();zero.RecordFrame(16.67,0);zero.RecordFrame(33.5,0);
        using(var doc=JsonDocument.Parse(zero.Report(CaptureEnd.BackgroundCheckpoint,3,false)))
        {
            var r=doc.RootElement;var gc=E(r,"gcAllocatedInFrame");
            Need(Str(r,"result")=="partial" && Str(r,"reason")=="background-checkpoint-still-in-progress","checkpoint partial");
            Need(Str(gc,"availability")=="all-kept-frames","real sampled zero distinguishable from unknown");
            Eq(Read(gc,"totalBytesOnSampledFrames"),0,"actual sampled zero");
        }
        zero.RecordAcceptedCommand();zero.RecordFrame(5,8); // append after in-place checkpoint sort
        using(var doc=JsonDocument.Parse(zero.Report(CaptureEnd.Manual,6,false)))
        {
            var r=doc.RootElement;var f=E(r,"frames");
            Need(Str(r,"reason")=="manual-stop" && Str(r,"result")=="partial","manual partial");
            Eq(Read(r,"acceptedCommands"),2,"checkpoint keeps commands");
            Eq(Read(f,"kept"),3,"checkpoint keeps frames");Eq(Read(f,"p50Ms"),16.67,"resorted checkpoint append",.001);
        }
    }

    private static void Allocations()
    {
        var warm=new LocalPerfStats();
        PerfFrameGate gate=default;
        for(int i=0;i<1024;i++)
        {
            gate.Evaluate(FrameExcluded.None,true);warm.RecordFrame(16.2,0);
        }
        var s=new LocalPerfStats();int checksum=0;
        long before=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<100000;i++)
        {
            if(i%100==0)gate.Invalidate();
            var reason=gate.Evaluate(FrameExcluded.None,true);
            if(reason!=FrameExcluded.None)s.Exclude(reason);
            else if(s.RecordFrame(16.2,0))checksum++;
        }
        long used=GC.GetAllocatedBytesForCurrentThread()-before;
        Need(checksum==99000 && used==0,"warmed pure observer allocated");
        Console.WriteLine("PASS: 100,000 warmed frame observations; 99,000 kept, 1,000 boundaries, 0 managed bytes.");
    }

    public static int Main()
    {
        FrameGate();Statistics();MissingAndBounded();Allocations();RuntimeLifecycle.Run(Need);
        Console.WriteLine($"PASS: {assertions} exact production accumulator/runtime assertions. Synthetic frame/GC inputs; no real FPS/device claim.");
        return 0;
    }
}

#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Globalization;
using System.Text;

namespace CubeShift.Diagnostics
{
    internal enum FrameExcluded
    {
        None, NotCampaign, TransitionOrResult, Paused, UnfocusedOrSuspended, Boundary, InvalidDuration
    }

    /// <summary>unscaledDeltaTime describes the preceding frame. Both adjacent observations
    /// must be eligible; scene/focus interruptions between observations explicitly break continuity.</summary>
    internal struct PerfFrameGate
    {
        private bool previousEligible;
        internal void Invalidate() => previousEligible=false;

        internal FrameExcluded Evaluate(FrameExcluded current, bool sameScene)
        {
            if (current != FrameExcluded.None)
            {
                previousEligible=false;
                return current;
            }
            bool continuous=previousEligible && sameScene;
            previousEligible=true;
            return continuous ? FrameExcluded.None : FrameExcluded.Boundary;
        }
    }

    internal enum CaptureEnd { Target, Manual, Timeout, FrameLimit, Quit, Disabled, ClockUnavailable, BackgroundCheckpoint }

    /// <summary>Bounded, local measurements only. One preallocated duration array, no per-frame
    /// boxing, strings, lists, profiler API or game state. Report sorting/writing occurs off-sample.</summary>
    internal sealed class LocalPerfStats
    {
        internal const int CommandTarget=100;
        internal const int MaxFrameSamples=120000;
        internal const double WallTimeoutSeconds=900d;
        internal const double BudgetMs=1000d/30d;
        private readonly float[] durations;
        private readonly int[] excluded=new int[7];
        private int retained, accepted, sceneChanges, overBudget, hitch50, hitch100, gcFrames;
        private double durationSum, gcSum;
        private long gcPeak;

        internal LocalPerfStats(int capacity=MaxFrameSamples)
        {
            if (capacity<1 || capacity>MaxFrameSamples) throw new ArgumentOutOfRangeException(nameof(capacity));
            durations=new float[capacity];
        }

        internal int Accepted => accepted;
        internal int RetainedFrames => retained;
        internal int Capacity => durations.Length;
        internal bool ReachedTarget => accepted>=CommandTarget;
        internal bool AtCapacity => retained>=durations.Length;
        internal void NoteSceneChange() { if (sceneChanges<int.MaxValue) sceneChanges++; }
        internal bool RecordAcceptedCommand()
        {
            if (ReachedTarget) return false;
            accepted++;
            return ReachedTarget;
        }
        internal void Exclude(FrameExcluded reason)
        {
            int n=(int)reason;
            if (n>0 && n<excluded.Length && excluded[n]<int.MaxValue) excluded[n]++;
        }

        internal bool RecordFrame(double elapsedMs, long? allocatedBytes)
        {
            if (AtCapacity) return false;
            if (double.IsNaN(elapsedMs) || double.IsInfinity(elapsedMs) || elapsedMs<=0d ||
                elapsedMs>float.MaxValue || (float)elapsedMs<=0f)
            { Exclude(FrameExcluded.InvalidDuration);return false; }
            durations[retained++]=(float)elapsedMs;
            durationSum+=elapsedMs;
            if (elapsedMs>BudgetMs) overBudget++;
            if (elapsedMs>=50d) hitch50++;
            if (elapsedMs>=100d) hitch100++;
            if (allocatedBytes.HasValue && allocatedBytes.Value>=0)
            {
                gcFrames++;
                gcSum+=allocatedBytes.Value;
                gcPeak=Math.Max(gcPeak,allocatedBytes.Value);
            }
            return true;
        }

        // Nearest-rank percentile: rank ceil(p*N), 1-based. No interpolation that hides an actual hitch.
        private double? Percentile(double p)
        {
            if (retained==0) return null;
            int index=Math.Max(0,(int)Math.Ceiling(retained*p)-1);
            return durations[index];
        }
        private static string Number(double? value)
        {
            if (!value.HasValue || double.IsNaN(value.Value) || double.IsInfinity(value.Value)) return "null";
            return value.Value.ToString("0.###",CultureInfo.InvariantCulture);
        }
        private static string Integer(long value)=>value.ToString(CultureInfo.InvariantCulture);

        // Called after sampling has stopped, or during an excluded background checkpoint.
        // Sorting in place is safe even for a checkpoint: new durations append; final sort spans all.
        internal string Report(CaptureEnd reason, double elapsedSeconds, bool editor)
        {
            Array.Sort(durations,0,retained);
            var b=new StringBuilder(2100);
            long skipped=0;for(int i=1;i<excluded.Length;i++)skipped+=excluded[i];
            string ending=reason switch
            {
                CaptureEnd.Target=>"100-accepted-commands",
                CaptureEnd.Manual=>"manual-stop",
                CaptureEnd.Timeout=>"wall-time-limit",
                CaptureEnd.FrameLimit=>"frame-sample-limit",
                CaptureEnd.Quit=>"app-quit-or-editor-stop",
                CaptureEnd.Disabled=>"capture-object-disabled",
                CaptureEnd.ClockUnavailable=>"wall-clock-unavailable",
                _=>"background-checkpoint-still-in-progress"
            };
            bool complete=ReachedTarget && reason!=CaptureEnd.BackgroundCheckpoint;
            string allocation=gcFrames==0?"unavailable":gcFrames==retained?"all-kept-frames":"partial";
            b.Append("{\n  \"schema\": 1,\n  \"captureKind\": \"").Append(editor?"Unity Editor":"Unity development player");
            b.Append("\",\n  \"scope\": \"Focused, unsuspended, unpaused campaign gameplay only; accepted voluntary commands include later falls; undo, rejected commands, forced rolls do not add commands.\",\n");
            b.Append("  \"frameMetric\": \"Unity unscaled frame interval (not GPU time); scene/menu/result and first-return intervals are excluded. Exclusions count observed frame callbacks only. Percentiles are nearest-rank.\",\n");
            b.Append("  \"allocationMetric\": \"Whole-frame GC Allocated In Frame profiler marker, when valid. Not script-only or heap size.\",\n");
            b.Append("  \"result\": \"").Append(complete?"complete":"partial").Append("\",\n");
            b.Append("  \"reason\": \"").Append(ending).Append("\",\n");
            b.Append("  \"wallSeconds\": ").Append(Number(Math.Max(0d,elapsedSeconds))).Append(",\n");
            b.Append("  \"commandTarget\": ").Append(Integer(CommandTarget)).Append(",\n");
            b.Append("  \"acceptedCommands\": ").Append(Integer(accepted)).Append(",\n");
            b.Append("  \"sceneChanges\": ").Append(Integer(sceneChanges)).Append(",\n");
            b.Append("  \"samplingLimitFrames\": ").Append(Integer(durations.Length)).Append(",\n");
            b.Append("  \"wallLimitSeconds\": ").Append(Number(WallTimeoutSeconds)).Append(",\n");
            b.Append("  \"frames\": {\n    \"kept\": ").Append(Integer(retained));
            b.Append(",\n    \"excludedTotal\": ").Append(Integer(skipped));
            b.Append(",\n    \"excludedNotCampaign\": ").Append(Integer(excluded[(int)FrameExcluded.NotCampaign]));
            b.Append(",\n    \"excludedTransitionOrResult\": ").Append(Integer(excluded[(int)FrameExcluded.TransitionOrResult]));
            b.Append(",\n    \"excludedPaused\": ").Append(Integer(excluded[(int)FrameExcluded.Paused]));
            b.Append(",\n    \"excludedUnfocusedOrSuspended\": ").Append(Integer(excluded[(int)FrameExcluded.UnfocusedOrSuspended]));
            b.Append(",\n    \"excludedFirstReturnOrSceneBoundary\": ").Append(Integer(excluded[(int)FrameExcluded.Boundary]));
            b.Append(",\n    \"excludedInvalidDuration\": ").Append(Integer(excluded[(int)FrameExcluded.InvalidDuration]));
            b.Append(",\n    \"sumMs\": ").Append(Number(retained>0?durationSum:(double?)null));
            b.Append(",\n    \"meanMs\": ").Append(Number(retained>0?durationSum/retained:(double?)null));
            b.Append(",\n    \"p50Ms\": ").Append(Number(Percentile(.50)));
            b.Append(",\n    \"p95Ms\": ").Append(Number(Percentile(.95)));
            b.Append(",\n    \"p99Ms\": ").Append(Number(Percentile(.99)));
            b.Append(",\n    \"maxMs\": ").Append(Number(retained>0?durations[retained-1]:(double?)null));
            b.Append(",\n    \"over33_333ms\": ").Append(Integer(overBudget));
            b.Append(",\n    \"hitchesAtLeast50ms\": ").Append(Integer(hitch50));
            b.Append(",\n    \"hitchesAtLeast100ms\": ").Append(Integer(hitch100)).Append("\n  },\n");
            b.Append("  \"gcAllocatedInFrame\": {\n    \"availability\": \"").Append(allocation);
            b.Append("\",\n    \"sampledFrames\": ").Append(Integer(gcFrames));
            b.Append(",\n    \"missingFrames\": ").Append(Integer(retained-gcFrames));
            b.Append(",\n    \"totalBytesOnSampledFrames\": ").Append(Number(gcFrames>0?gcSum:(double?)null));
            b.Append(",\n    \"meanBytesOnSampledFrames\": ").Append(Number(gcFrames>0?gcSum/gcFrames:(double?)null));
            b.Append(",\n    \"maxBytesOnSampledFrames\": ").Append(gcFrames>0?Integer(gcPeak):"null").Append("\n  }\n}\n");
            return b.ToString();
        }
    }
}
#endif

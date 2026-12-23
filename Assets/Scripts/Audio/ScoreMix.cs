using System;

namespace CubeShift.Audio
{
    /// <summary>Finite setting/transition policy shared by the Unity driver and the plain CLR tests.</summary>
    internal static class AudioValues
    {
        internal const float MusicDefault = .72f;
        internal const float SfxDefault = .86f;
        internal const float FadeDefault = 1.25f;

        internal static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        internal static float Level(float value, float fallback = 0f)
        {
            if (!Finite(value)) value = Finite(fallback) ? fallback : 0f;
            return Math.Max(0f, Math.Min(1f,value));
        }

        internal static float ReadVolume(float saved, float authored, float productDefault) =>
            Level(saved,Level(authored,productDefault));
        internal static bool ReadToggle(int value, bool fallback = false) =>
            value == 1 || (value != 0 && fallback);

        internal static float Delta(float value) => Finite(value) && value > 0f ? value : 0f;

        internal static float FadeWeight(float deltaSeconds, float configuredSeconds)
        {
            float duration = Math.Max(.05f, Math.Min(60f,Finite(configuredSeconds) ? configuredSeconds : FadeDefault));
            return (float)(1d - Math.Exp(-3d*Delta(deltaSeconds)/duration));
        }
    }

    internal enum ScoreSection { Opening, Body, Rest, Return }

    /// <summary>One DSP-anchored score clock for all stems and the 32-bar arrangement. Stays
    /// monotonic across device restarts, independent of game time and actual rendered frame rate.</summary>
    internal struct ScoreArc
    {
        internal const int SamplesPerBar = 57600; // 24 kHz, four quarter notes, 100 BPM.
        internal const int Bars = 32;
        private long frame, anchorFrame, chapterBar;
        private double dspAnchor;
        private bool activeChapter;
        private int chapter;

        internal long Frame => frame;
        internal long Bar => frame / SamplesPerBar;
        internal int LoopFrame => (int)(frame % ClockworkBank.StemSamples);
        internal ScoreSection Section => AtBar(activeChapter ? Bar - chapterBar : 0);

        internal static ScoreSection AtBar(long bar)
        {
            int step=(int)(Math.Max(0L,bar)%Bars);
            return step<4 ? ScoreSection.Opening : step<16 ? ScoreSection.Body
                : step<20 ? ScoreSection.Rest : ScoreSection.Return;
        }

        internal void SetSceneState(MusicState state,int nextChapter)
        {
            if(state!=MusicState.Gameplay) { activeChapter=false;return; }
            if(!activeChapter || chapter!=nextChapter)
            {
                chapter=nextChapter;chapterBar=Bar;activeChapter=true;
            }
        }

        // Called whenever all three sources are scheduled together, including device recovery.
        // Their starting sample is LoopFrame, while the arrangement clock keeps its elapsed bars.
        internal void Schedule(double startTime)
        {
            dspAnchor=startTime;anchorFrame=frame;
        }

        internal void Observe(double dspTime)
        {
            if(double.IsNaN(dspTime) || double.IsInfinity(dspTime) ||
                double.IsNaN(dspAnchor) || double.IsInfinity(dspAnchor)) return;
            double elapsed=(dspTime-dspAnchor)*ClockworkBank.Rate;
            if(elapsed<=0) return;
            if(elapsed>=long.MaxValue-anchorFrame) {frame=long.MaxValue;return;}
            // Floating-point DSP timestamps at a scored boundary can round just shy of an integer.
            // Snap only sub-micro-sample noise, never any meaningful portion of a bar.
            frame=Math.Max(frame,anchorFrame+(long)Math.Floor(elapsed+1e-6d));
        }
    }

    /// <summary>Pure mix rules, tested outside the editor too. Sum of every target is at most one.</summary>
    internal readonly struct ScoreMix
    {
        internal const int VoiceCount = 3;
        internal const float MusicGain = .55f;
        internal const float SfxBusGain = .42f;
        internal static float Pan(int stem) => stem == 1 ? -.16f : stem == 2 ? .16f : 0f;
        internal readonly float Room, Clock, Beacon;
        private ScoreMix(float room, float clock, float beacon)
        { Room = room; Clock = clock; Beacon = beacon; }

        // Cue sheets follow the five atlas chapters. Only the musical arrangement changes: one DSP
        // clock, no pitch jumps, duplicated tracks or runtime clip generation. Keep this order with UI.
        private static readonly ScoreMix[] Openings =
        {
            new ScoreMix(.57f,.31f,.10f), // Relay Yard: felt and a regular contact pulse.
            new ScoreMix(.46f,.44f,.08f), // Switchworks: the busy escapement comes forward.
            new ScoreMix(.47f,.28f,.23f), // Prism Exchange: call and response above the mechanism.
            new ScoreMix(.49f,.14f,.35f), // The Glassway: airy mallets, sparse clock.
            new ScoreMix(.64f,.27f,.07f)  // Last Light: low, warm and initially restrained.
        };
        private static readonly ScoreMix[] Resolves =
        {
            new ScoreMix(.51f,.24f,.24f), new ScoreMix(.41f,.36f,.22f),
            new ScoreMix(.45f,.19f,.35f), new ScoreMix(.44f,.08f,.47f),
            new ScoreMix(.46f,.19f,.34f)
        };

        // Shared written motif; chapter-specific orchestration across four sections, not
        // independent recordings. No synthetic cue masquerades as a game event.
        private static readonly ScoreMix[] Bodies =
        {
            new ScoreMix(.48f,.38f,.12f), new ScoreMix(.38f,.51f,.09f), new ScoreMix(.43f,.24f,.31f),
            new ScoreMix(.44f,.12f,.42f), new ScoreMix(.59f,.32f,.07f)
        };
        private static readonly ScoreMix[] Rests =
        {
            new ScoreMix(.43f,.08f,.10f), new ScoreMix(.40f,.13f,.09f), new ScoreMix(.37f,.08f,.20f),
            new ScoreMix(.37f,.04f,.24f), new ScoreMix(.52f,.07f,.08f)
        };
        private static readonly ScoreMix[] Returns =
        {
            new ScoreMix(.47f,.22f,.30f), new ScoreMix(.38f,.35f,.26f), new ScoreMix(.39f,.17f,.42f),
            new ScoreMix(.39f,.06f,.53f), new ScoreMix(.47f,.18f,.33f)
        };

        internal static ScoreMix For(MusicState state, int required, int done, int moves, bool paused, bool cleared,
            int chapter=0, ScoreSection section=ScoreSection.Opening)
        {
            if (state == MusicState.MainMenu || (uint)state > (uint)MusicState.Gameplay) return new ScoreMix(.59f, .045f, .34f);
            chapter = Math.Min(Openings.Length-1, Math.Max(0,chapter));
            if (state == MusicState.LevelSelect)
                return Blend(new ScoreMix(.57f,.20f,.22f),Openings[chapter],.33f);
            if (paused) return new ScoreMix(.63f, .025f, .08f);
            if (cleared) return new ScoreMix(.55f, .085f, .32f);
            int total = Bits((uint)required);
            float progress = total == 0 ? Math.Min(12, Math.Max(0, moves)) / 24f
                : (float)Bits((uint)(required & done)) / total;
            ScoreMix baseMix=Blend(Openings[chapter],Resolves[chapter],progress);
            return section switch
            {
                ScoreSection.Body => Blend(baseMix,Bodies[chapter],.38f),
                ScoreSection.Rest => Blend(baseMix,Rests[chapter],.65f),
                ScoreSection.Return => Blend(baseMix,Returns[chapter],.38f),
                _ => baseMix
            };
        }

        private static ScoreMix Blend(ScoreMix a, ScoreMix b, float t) => new ScoreMix(
            a.Room + (b.Room-a.Room)*t, a.Clock + (b.Clock-a.Clock)*t, a.Beacon + (b.Beacon-a.Beacon)*t);

        // Every lane uses the same coefficient, including a custom Inspector replacement.
        // A rapid return to a room starts from the exact in-flight weights, not a reinitialized fade.
        internal void Advance(float[] stems, float[] replacements, int selectedReplacement, float t)
        {
            t=AudioValues.Level(t);
            if ((uint)selectedReplacement >= (uint)replacements.Length) selectedReplacement = -1;
            // A corrupt in-flight weight is silence, not NaN. Repair any invalid aggregate before
            // advancing so the original convex headroom proof holds even for malformed input.
            float total=0f;
            for(int i=0;i<3;i++)
            {
                stems[i]=AudioValues.Level(stems[i]);
                replacements[i]=AudioValues.Level(replacements[i]);
                total+=stems[i]+replacements[i];
            }
            float scale=1f/Math.Max(1f,total);
            for(int i=0;i<3;i++)
            {
                stems[i]*=scale;
                replacements[i]*=scale;
                float target = selectedReplacement < 0 ? Weight(i) : 0f;
                stems[i] += (target-stems[i])*t;
                float overrideTarget = i == selectedReplacement ? 1f : 0f;
                replacements[i] += (overrideTarget-replacements[i])*t;
            }
        }

        internal float Weight(int stem) => stem == 0 ? Room : stem == 1 ? Clock : Beacon;
        private static int Bits(uint x)
        {
            int c = 0;
            while (x != 0) { x &= x - 1; c++; }
            return c;
        }
    }
    /// <summary>Deterministic admission: free seat, else oldest of the lowest interruptible priority.</summary>
    internal static class VoicePolicy
    {
        internal static float Weight(int priority) => .84f + .04f * Math.Min(4, Math.Max(0, priority));
        internal static float Scale(int mask, int[] priorities)
        {
            float total = 0f;
            for (int i=0; i<priorities.Length; i++) if ((mask & (1 << i)) != 0) total += Weight(priorities[i]);
            return 1f / Math.Max(1f, total);
        }

        internal static int Choose(int playingMask, int requested, int[] priorities, double[] startedAt)
        {
            int seat = -1;
            for (int i = 0; i < priorities.Length; i++)
            {
                if ((playingMask & (1 << i)) == 0) return i;
                if (priorities[i] <= requested && (seat < 0 || priorities[i] < priorities[seat] ||
                    (priorities[i] == priorities[seat] && startedAt[i] < startedAt[seat]))) seat = i;
            }
            return seat;
        }
    }
}

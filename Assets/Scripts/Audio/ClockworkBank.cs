using System;

namespace CubeShift.Audio
{
    // IDs are serialized in the contact-atlas bank. Keep this order in sync with Tools/Audio/clockwork.py.
    internal enum SoundId
    {
        Room, Escapement, Beacon, RollA, RollB, RollC, Click, Back, Select, Fall, Win,
        Ice, Jump, Fracture, Switch, Reject, Undo, Turntable, Count
    }

    /// <summary>Small read-only, independently seekable 4-bit differential PCM tracks.</summary>
    internal sealed class ClockworkBank
    {
        internal const int Rate = 24000;
        internal const int StemCount = 3;
        internal const int StemSamples = 460800;
        internal const int ChunkSamples = 4800;
        internal const int MaxBytes = 800000;
        private const int HeaderBytes = 12;
        private const int EntryBytes = 16;
        private static readonly int[] Step =
        {
            7,8,9,10,11,12,13,14,16,17,19,21,23,25,28,31,34,37,41,45,50,55,60,
            66,73,80,88,97,107,118,130,143,157,173,190,209,230,253,279,307,337,371,408,
            449,494,544,598,658,724,796,876,963,1060,1166,1282,1411,1552,1707,1878,2066,
            2272,2499,2749,3024,3327,3660,4026,4428,4871,5358,5894,6484,7132,7845,
            8630,9493,10442,11487,12635,13899,15289,16818,18500,20350,22385,24623,
            27086,29794,32767
        };
        private static readonly int[] Index = { -1,-1,-1,-1,2,4,6,8 };
        private readonly byte[] data;

        private ClockworkBank(byte[] value) { data = value; }

        internal static bool TryOpen(byte[] value, out ClockworkBank bank)
        {
            bank = null;
            int count = (int)SoundId.Count;
            int cursor = HeaderBytes + count * EntryBytes;
            if (value == null || value.Length < cursor || value.Length > MaxBytes ||
                value[0] != 'C' || value[1] != 'S' || value[2] != 'B' || value[3] != '1' ||
                I32(value, 4) != Rate || I32(value, 8) != count) return false;

            for (int i = 0; i < count; i++)
            {
                int at = HeaderBytes + i * EntryBytes;
                int length = I32(value, at), offset = I32(value, at + 4), size = I32(value, at + 8);
                if (length < 1 || length > StemSamples || (i < StemCount && length != StemSamples) ||
                    (i >= StemCount && length > Rate * 2) ||
                    offset != cursor || size != length / 2 || size > value.Length - cursor ||
                    U16(value, at + 14) > 88) return false;
                cursor += size;
            }
            if (cursor != value.Length) return false;
            bank = new ClockworkBank(value);
            return true;
        }

        private static int I32(byte[] b, int p) =>
            b[p] | b[p+1] << 8 | b[p+2] << 16 | b[p+3] << 24;
        private static int U16(byte[] b, int p) => b[p] | b[p+1] << 8;
        internal int SampleCount(SoundId id) => I32(data, HeaderBytes + (int)id * EntryBytes);

        internal Decoder Open(SoundId id)
        {
            int p = HeaderBytes + (int)id * EntryBytes;
            return new Decoder(data, I32(data, p + 4), (short)U16(data, p + 12), U16(data, p + 14), I32(data, p));
        }

        // A value type owned by the caller. No per-sample, per-block or per-event allocations.
        internal struct Decoder
        {
            private readonly byte[] source;
            private readonly int offset, count;
            private int sample, predictor, stepIndex;
            internal Decoder(byte[] bytes, int start, int initial, int step, int length)
            {
                source = bytes; offset = start; count = length;
                sample = 0; predictor = initial; stepIndex = step;
            }

            internal int Read(float[] output) => Read(output, 0, output.Length);

            internal int Read(float[] output, int destination, int maxCount)
            {
                if (output == null) throw new ArgumentNullException(nameof(output));
                if (destination < 0 || maxCount < 0 || destination > output.Length - maxCount)
                    throw new ArgumentOutOfRangeException(nameof(destination));
                int n = Math.Min(maxCount, count - sample);
                for (int i = 0; i < n; i++, sample++)
                {
                    if (sample != 0)
                    {
                        int nibble = sample-1;
                        int code = (source[offset + (nibble >> 1)] >> ((nibble & 1) << 2)) & 15;
                        int step = Step[stepIndex];
                        int d = (step >> 3) + ((code & 1) != 0 ? step >> 2 : 0) +
                                ((code & 2) != 0 ? step >> 1 : 0) + ((code & 4) != 0 ? step : 0);
                        predictor += (code & 8) != 0 ? -d : d;
                        if (predictor < -32768) predictor = -32768;
                        else if (predictor > 32767) predictor = 32767;
                        stepIndex += Index[code & 7];
                        if (stepIndex < 0) stepIndex = 0;
                        else if (stepIndex > 88) stepIndex = 88;
                    }
                    output[destination + i] = predictor * (1f / 32768f);
                }
                return n;
            }
        }
    }
}

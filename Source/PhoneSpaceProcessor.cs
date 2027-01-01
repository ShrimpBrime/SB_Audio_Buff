// SPDX-License-Identifier: GPL-2.0-or-later
// Managed version of SBAB's Effects_Addon/Source/SpaceProcessor.h algorithm.
// No VST SDK, native DLL or third-party audio host is used.
using System;

namespace SBAB
{
    internal sealed class PhoneSpaceProcessor
    {
        private sealed class Tap
        {
            internal int Left, Right;
            internal float Weight, Cross;
        }

        private sealed class Comb
        {
            private readonly float[] samples;
            private readonly float feedback, damping;
            private int index;
            private float lowpass;

            internal Comb(float ms, float decay, float damp, int rate)
            {
                samples = new float[Samples(ms, rate)];
                feedback = (float)Math.Pow(0.001, ms / (1000 * decay));
                damping = damp;
            }

            internal float Feed(float input)
            {
                float previous = samples[index];
                lowpass += damping * (previous - lowpass);
                samples[index] = Clean(input + feedback * lowpass);
                if (++index == samples.Length) index = 0;
                return previous * (1 - feedback);
            }
        }

        private readonly Tap[] taps;
        private readonly Comb[] combs;
        private readonly float[] inputLeft, inputRight;
        private int cursor;
        private readonly bool width;

        internal PhoneSpaceProcessor(SpaceMode mode, int rate)
        {
            rate = Math.Max(8000, Math.Min(96000, rate));
            width = mode == SpaceMode.StereoWidth;
            if (width) return;
            bool echo = mode == SpaceMode.Echo, hall = mode == SpaceMode.Hallway;
            float[] times = echo ? new[] { 250f, 500, 750, 1000 } :
                hall ? new[] { 21f, 33, 44, 58, 81, 112 } :
                new[] { 45f, 66, 86, 113, 142, 179 };
            float combScale = hall ? 1.0f : 1.64f, decay = hall ? .47f : 1.7f, damp = hall ? .24f : .17f;
            switch (mode)
            {
                case SpaceMode.ConcertHall:
                    times = new[] { 32f, 49, 72, 104, 137, 185 }; combScale = 1.26f; decay = 2.1f; damp = .20f; break;
                case SpaceMode.StudioRoom:
                    times = new[] { 6f, 11, 17, 24, 36, 49 }; combScale = .55f; decay = .22f; damp = .32f; break;
                case SpaceMode.Cathedral:
                    times = new[] { 61f, 95, 139, 191, 277, 389 }; combScale = 2.35f; decay = 3.8f; damp = .13f; break;
            }
            float[] weights = echo ? new[] { .55f, .26f, .13f, .06f } :
                new[] { .26f, .20f, .18f, .15f, .12f, .09f };
            taps = new Tap[times.Length];
            int longest = 0;
            for (int i = 0; i < times.Length; i++)
            {
                bool even = i % 2 == 0;
                var tap = new Tap
                {
                    Left = Samples(times[i], rate),
                    Right = Samples(times[i] + (echo ? 0 : even ? 5 : -3), rate),
                    Weight = weights[i],
                    Cross = echo ? (even ? .15f : .70f) : (even ? .30f : .55f)
                };
                taps[i] = tap;
                longest = Math.Max(longest, Math.Max(tap.Left, tap.Right));
            }
            inputLeft = new float[longest + 1];
            inputRight = new float[longest + 1];
            if (!echo)
            {
                float[] combTimes = { 29.7f, 37.1f, 41.1f, 47.9f };
                combs = new Comb[combTimes.Length];
                for (int i = 0; i < combs.Length; i++)
                    combs[i] = new Comb(combTimes[i] * combScale, decay, damp, rate);
            }
        }

        internal static float Mix(SpaceMode mode, int amount)
        {
            return Math.Max(0, Math.Min(100, amount)) * (mode == SpaceMode.StudioRoom ? .004f : .008f);
        }

        internal void Process(float left, float right, out float wetL, out float wetR)
        {
            float l = Clean(left), r = Clean(right);
            if (width)
            {
                float mid = .5f * l + .5f * r, side = .5f * l - .5f * r;
                wetL = .375f * mid + side;
                wetR = .375f * mid - side;
                return;
            }
            int size = inputLeft.Length;
            inputLeft[cursor] = l;
            inputRight[cursor] = r;
            wetL = wetR = 0;
            for (int i = 0; i < taps.Length; i++)
            {
                Tap point = taps[i];
                int atL = (cursor >= point.Left ? cursor : cursor + size) - point.Left;
                int atR = (cursor >= point.Right ? cursor : cursor + size) - point.Right;
                wetL += point.Weight * ((1 - point.Cross) * inputLeft[atL] + point.Cross * inputRight[atL]);
                wetR += point.Weight * ((1 - point.Cross) * inputRight[atR] + point.Cross * inputLeft[atR]);
            }
            if (++cursor == size) cursor = 0;
            if (combs != null)
            {
                float a = combs[0].Feed(.80f * l + .20f * r);
                float b = combs[1].Feed(.80f * r + .20f * l);
                float c = combs[2].Feed(.65f * l + .35f * r);
                float d = combs[3].Feed(.65f * r + .35f * l);
                wetL = .55f * wetL + .45f * (.35f * a + .15f * b + .35f * c + .15f * d);
                wetR = .55f * wetR + .45f * (.15f * a + .35f * b + .15f * c + .35f * d);
            }
        }

        private static int Samples(float ms, int rate)
        {
            return Math.Max(1, (int)(ms * rate / 1000 + .5f));
        }

        private static float Clean(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value) && Math.Abs(value) > 1e-18f ? value : 0f;
        }
    }
}

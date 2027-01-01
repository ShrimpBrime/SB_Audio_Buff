using System;
using System.Collections.Generic;

namespace SBAB
{
    // Immutable settings snapshot. Published on the UI thread, read by capture only.
    internal sealed class PhoneTuning
    {
        internal static readonly PhoneTuning Raw = new PhoneTuning(null);
        internal readonly bool Active;
        internal readonly int Preamp, Balance;
        internal readonly bool Mono, Limiter;
        internal readonly SpaceMode Space;
        internal readonly int SpaceAmount;
        internal readonly float LeftGain = 1, RightGain = 1, MonoMix, WetMix;
        internal readonly int[] Bands;

        private PhoneTuning(EqSettings settings)
        {
            Active = settings != null && !settings.Bypass;
            Bands = Active ? settings.EffectiveBands : new int[EqSettings.Frequencies.Length];
            if (Active)
            {
                Preamp = settings.Preamp;
                Balance = settings.Balance;
                Mono = settings.Mono;
                Limiter = settings.Limiter;
                SpaceAmount = settings.Space == SpaceMode.Off ? 0 : Math.Max(0, Math.Min(100, settings.SpaceAmount));
                Space = SpaceAmount > 0 ? settings.Space : SpaceMode.Off;
                LeftGain = StereoChannels.LeftPercent(Balance) / 100f;
                RightGain = StereoChannels.RightPercent(Balance) / 100f;
                MonoMix = Mono ? 1 : 0;
                WetMix = PhoneSpaceProcessor.Mix(Space, SpaceAmount);
            }
        }

        internal static PhoneTuning FromEq(EqSettings settings)
        {
            return settings == null || settings.Bypass ? Raw : new PhoneTuning(settings);
        }

        internal bool SameAs(PhoneTuning other)
        {
            if (ReferenceEquals(this, other)) return true;
            if (other == null || Active != other.Active || Preamp != other.Preamp ||
                Balance != other.Balance || Mono != other.Mono || Space != other.Space ||
                SpaceAmount != other.SpaceAmount || Limiter != other.Limiter) return false;
            return SameEq(other);
        }

        internal bool SameEq(PhoneTuning other)
        {
            if (other == null || Preamp != other.Preamp) return false;
            for (int i = 0; i < Bands.Length; i++) if (Bands[i] != other.Bands[i]) return false;
            return true;
        }
    }

    // Sender-only DSP. Each stream owns its own filter history, no shared DSP state or locks.
    internal sealed class PhoneStreamDsp
    {
        private readonly int rate;
        private readonly int fadeFrames;
        private PhoneTuning tuning, oldTuning;
        private Chain current, previous;
        private PhoneSpaceProcessor space, oldSpace;
        private bool spaceChanged;
        private int fadeRemaining;
        private readonly PhonePeakLimiter limiter;
        internal float LimiterGain { get; private set; }

        internal PhoneStreamDsp(int sampleRate)
        {
            rate = sampleRate;
            fadeFrames = Math.Max(1, rate / 25); // 40 ms transition, no abrupt coefficient changes.
            limiter = new PhonePeakLimiter(rate);
            LimiterGain = 1;
        }

        internal void SetTuning(PhoneTuning next)
        {
            next = next ?? PhoneTuning.Raw;
            if (ReferenceEquals(tuning, next) || (tuning != null && tuning.SameAs(next))) return;
            if (fadeRemaining > 0) return; // Latest snapshot wins after the short transition.
            oldTuning = tuning;
            if (current == null || !tuning.SameEq(next))
            {
                previous = current;
                current = new Chain(next, rate);
            }
            spaceChanged = tuning == null || tuning.Space != next.Space;
            if (spaceChanged)
            {
                oldSpace = space;
                space = next.Space == SpaceMode.Off ? null : new PhoneSpaceProcessor(next.Space, rate);
            }
            // EQ, balance, limiter and amount edits do not clear the active delay buffers.
            if (tuning == null || !tuning.Limiter) limiter.Reset();
            tuning = next;
            fadeRemaining = oldTuning == null ? 0 : fadeFrames;
        }

        internal void Process(ref float left, ref float right)
        {
            if (current == null) return;
            if (fadeRemaining == 0 && !tuning.Active) { LimiterGain = 1; return; }
            float t = fadeRemaining == 0 ? 1 : (fadeFrames - fadeRemaining + 1) / (float)fadeFrames;

            // 1. EQ and preamp. Only a curve change needs two filter histories.
            if (previous != null)
            {
                float oldL = left, oldR = right;
                previous.Process(ref oldL, ref oldR);
                current.Process(ref left, ref right);
                left = Blend(oldL, left, t);
                right = Blend(oldR, right, t);
            }
            else current.Process(ref left, ref right);

            // 2. Space effect. A mode transition crossfades the processors; amount
            // changes blend wet mix without resetting the current taps or combs.
            float wet = tuning.WetMix;
            float oldWet = oldTuning == null ? 0 : oldTuning.WetMix;
            if (spaceChanged && oldTuning != null)
            {
                float ol = left, oldR = right, nl = left, nr = right;
                ApplySpace(oldSpace, oldWet, ref ol, ref oldR);
                ApplySpace(space, wet, ref nl, ref nr);
                left = Blend(ol, nl, t);
                right = Blend(oldR, nr, t);
            }
            else
                ApplySpace(space, oldTuning == null ? wet : Blend(oldWet, wet, t), ref left, ref right);

            // 3. Mono and balance. Keep channel processing after ambience.
            float mono = tuning.MonoMix, lGain = tuning.LeftGain, rGain = tuning.RightGain;
            if (oldTuning != null)
            {
                mono = Blend(oldTuning.MonoMix, mono, t);
                lGain = Blend(oldTuning.LeftGain, lGain, t);
                rGain = Blend(oldTuning.RightGain, rGain, t);
            }
            if (mono > 0)
            {
                float average = left * .5f + right * .5f;
                left = Blend(left, average, mono);
                right = Blend(right, average, mono);
            }
            if (lGain != 1) left = lGain == 0 ? 0 : left * lGain;
            if (rGain != 1) right = rGain == 0 ? 0 : right * rGain;

            // 4. Stereo-linked sample limiter, after the crossfades, so enabling it
            // enforces the ceiling immediately, including during EQ/effect edits.
            LimiterGain = 1;
            if (tuning.Limiter)
            {
                limiter.Process(ref left, ref right);
                LimiterGain = limiter.Gain;
            }
            else if (oldTuning != null && oldTuning.Limiter)
            {
                float l = left, r = right;
                limiter.Process(ref l, ref r);
                left = Blend(l, left, t);
                right = Blend(r, right, t);
                LimiterGain = Blend(limiter.Gain, 1, t);
            }

            if (fadeRemaining > 0 && --fadeRemaining == 0)
            {
                previous = null;
                oldSpace = null;
                oldTuning = null;
                spaceChanged = false;
                if (!tuning.Limiter) limiter.Reset();
            }
        }

        private static float Blend(float from, float to, float amount)
        {
            if (amount <= 0) return from;
            if (amount >= 1) return to;
            return from + (to - from) * amount;
        }

        private static void ApplySpace(PhoneSpaceProcessor processor, float mix, ref float left, ref float right)
        {
            if (processor == null || mix <= 0) return;
            // Protect the recursive tail from non-finite and malformed capture samples.
            left = float.IsNaN(left) || float.IsInfinity(left) ? 0 : Math.Max(-4f, Math.Min(4f, left));
            right = float.IsNaN(right) || float.IsInfinity(right) ? 0 : Math.Max(-4f, Math.Min(4f, right));
            float wl, wr;
            processor.Process(left, right, out wl, out wr);
            left = (1 - mix) * left + mix * wl;
            right = (1 - mix) * right + mix * wr;
        }

        private sealed class Chain
        {
            private readonly Shelf[] filters;
            private readonly double level;
            private readonly bool unity;

            internal Chain(PhoneTuning tuning, int rate)
            {
                var stages = new List<Shelf>();
                // Use successive high-shelf differences, so flat/constant curves are exact
                // and equal boosts are not summed repeatedly. This is an IIR approximation
                // of the graphic EQ curve, not Equalizer APO's GraphicEQ implementation.
                int[] gains = tuning.Bands;
                for (int i = 1; i < gains.Length; i++)
                {
                    double hz = Math.Sqrt((double)EqSettings.Frequencies[i - 1] * EqSettings.Frequencies[i]);
                    if (hz >= rate * 0.47) break;
                    int difference = gains[i] - gains[i - 1];
                    if (difference != 0) stages.Add(new Shelf(rate, hz, difference));
                }
                filters = stages.ToArray();
                level = Math.Pow(10, (tuning.Preamp + gains[0]) / 20.0);
                unity = filters.Length == 0 && level == 1;
            }

            internal void Process(ref float left, ref float right)
            {
                if (unity) return;
                double l = Clean(left), r = Clean(right);
                for (int i = 0; i < filters.Length; i++) filters[i].Process(ref l, ref r);
                left = (float)(l * level);
                right = (float)(r * level);
            }

            private static double Clean(float value)
            {
                if (float.IsNaN(value) || float.IsInfinity(value)) return 0;
                return Math.Max(-4.0, Math.Min(4.0, value));
            }
        }

        // Second-order high shelf, slope 1, transposed direct form II, separate L/R state.
        private sealed class Shelf
        {
            private readonly double b0, b1, b2, a1, a2;
            private double l1, l2, r1, r2;

            internal Shelf(int rate, double hz, double db)
            {
                double a = Math.Pow(10, db / 40.0);
                double w = 2 * Math.PI * hz / rate;
                double c = Math.Cos(w), beta = Math.Sqrt(2 * a) * Math.Sin(w);
                double a0 = (a + 1) - (a - 1) * c + beta;
                b0 = a * ((a + 1) + (a - 1) * c + beta) / a0;
                b1 = -2 * a * ((a - 1) + (a + 1) * c) / a0;
                b2 = a * ((a + 1) + (a - 1) * c - beta) / a0;
                a1 = 2 * ((a - 1) - (a + 1) * c) / a0;
                a2 = ((a + 1) - (a - 1) * c - beta) / a0;
            }

            internal void Process(ref double left, ref double right)
            {
                left = Sample(left, ref l1, ref l2);
                right = Sample(right, ref r1, ref r2);
            }

            private double Sample(double input, ref double z1, ref double z2)
            {
                double result = b0 * input + z1;
                z1 = b1 * input - a1 * result + z2;
                z2 = b2 * input - a2 * result;
                // Prevent denormal tails in idle audio, and recover from malformed state.
                if (Math.Abs(z1) < 1e-20) z1 = 0;
                if (Math.Abs(z2) < 1e-20) z2 = 0;
                if (double.IsNaN(result) || double.IsInfinity(result)) { z1 = z2 = 0; return 0; }
                return result;
            }
        }
    }
}

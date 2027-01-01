// SPDX-License-Identifier: GPL-2.0-or-later
// Managed counterpart of SBAB's Limiter_Addon/Source/SampleLimiter.h.
// A single gain for both channels preserves stereo balance.
using System;

namespace SBAB
{
    internal sealed class PhonePeakLimiter
    {
        internal const float Ceiling = .891250938f; // -1 dBFS sample peak, not true peak
        private readonly float release;
        private float gain = 1;

        internal PhonePeakLimiter(int rate)
        {
            release = (float)(1.0 - Math.Exp(-1.0 / (0.100 * rate)));
        }

        internal float Gain { get { return gain; } }
        internal void Reset() { gain = 1; }

        internal void Process(ref float left, ref float right)
        {
            if (float.IsNaN(left) || float.IsInfinity(left)) left = 0;
            if (float.IsNaN(right) || float.IsInfinity(right)) right = 0;
            float peak = Math.Max(Math.Abs(left), Math.Abs(right));
            gain += (1 - gain) * release;
            if (peak > Ceiling) gain = Math.Min(gain, Ceiling / peak);
            left *= gain;
            right *= gain;
        }
    }
}

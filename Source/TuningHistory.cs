using System;
using System.Collections.Generic;

namespace SBAB
{
    internal sealed class TuningHistory
    {
        private const int Capacity = 30;
        private readonly List<Entry> entries = new List<Entry>();

        private sealed class Entry
        {
            internal readonly EqSettings Before;
            internal readonly long Gesture;

            internal Entry(EqSettings before, long gesture)
            {
                Before = new EqSettings
                {
                    Device = before.Device,
                    Bypass = before.Bypass,
                    Trim = before.Trim,
                    Bands = (int[])before.Bands.Clone(),
                    Tones = (int[])before.Tones.Clone(),
                    Limiter = before.Limiter,
                    LimiterRevision = before.LimiterRevision,
                    Space = before.Space,
                    SpaceAmount = before.SpaceAmount,
                    Balance = before.Balance,
                    Mono = before.Mono
                };
                Gesture = gesture;
            }
        }

        internal void Record(EqSettings before, EqSettings after, long gesture)
        {
            if (before == null || after == null || before.Device != after.Device)
            {
                Clear();
                return;
            }
            if (before.SignalCheck != 0 || after.SignalCheck != 0 || SameTuning(before, after)) return;

            int last = entries.Count - 1;
            if (gesture != 0 && last >= 0 && entries[last].Gesture == gesture)
            {
                if (SameTuning(entries[last].Before, after)) entries.RemoveAt(last);
                return;
            }

            if (entries.Count == Capacity) entries.RemoveAt(0);
            entries.Add(new Entry(before, gesture));
        }

        internal EqSettings Peek(Guid device)
        {
            if (entries.Count == 0) return null;
            EqSettings before = entries[entries.Count - 1].Before;
            return before.Device == device ? before : null;
        }

        internal void RemoveLast() { entries.RemoveAt(entries.Count - 1); }
        internal void Clear() { entries.Clear(); }

        internal static bool SameTuning(EqSettings first, EqSettings second)
        {
            if (first == null || second == null) return first == second;
            return first.Device == second.Device && first.Bypass == second.Bypass &&
                first.Limiter == second.Limiter && first.Space == second.Space &&
                first.SpaceAmount == second.SpaceAmount && first.Balance == second.Balance &&
                first.Mono == second.Mono && OutputTuning.SameCurve(first, second);
        }
    }
}

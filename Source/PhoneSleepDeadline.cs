using System;

namespace SBAB
{
    // Monotonic, testable deadline. Caller serializes access and owns the one-shot timer.
    internal sealed class PhoneSleepDeadline
    {
        private long deadline;
        internal bool Armed { get { return deadline != 0; } }

        internal void Arm(int minutes, long now, long frequency)
        {
            if (minutes < 0 || minutes > 120 || frequency <= 0) throw new ArgumentOutOfRangeException("minutes");
            deadline = minutes == 0 ? 0 : checked(now + minutes * 60L * frequency);
        }

        internal int RemainingMilliseconds(long now, long frequency)
        {
            if (!Armed || now >= deadline) return 0;
            return Math.Max(1, (int)Math.Ceiling((deadline - now) * 1000.0 / frequency));
        }
    }
}

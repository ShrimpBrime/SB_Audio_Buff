using System;
using System.Diagnostics;
using System.Globalization;
using System.Net;

namespace SBAB
{
    internal sealed class PhoneLatencyReport
    {
        internal readonly int MinimumRttMs, MedianRttMs, MaximumRttMs;
        internal readonly int SenderQueuedMs, ReceiverBufferedMs, BaseLatencyMs, OutputLatencyMs;
        internal readonly long ReceivedAt;
        // Queue snapshots and half the measured HTTP RTT form an approximation;
        // API-reported audio processing/output delays are included only if available.
        internal double EstimateMs
        {
            get { return SenderQueuedMs + ReceiverBufferedMs + MedianRttMs / 2.0 +
                Math.Max(0, BaseLatencyMs) + Math.Max(0, OutputLatencyMs); }
        }

        internal bool OutputKnown { get { return BaseLatencyMs >= 0 && OutputLatencyMs >= 0; } }

        internal PhoneLatencyReport(int minimum, int median, int maximum, int queue,
            int receiver, int baseLatency, int outputLatency)
        {
            MinimumRttMs = minimum; MedianRttMs = median; MaximumRttMs = maximum;
            SenderQueuedMs = queue; ReceiverBufferedMs = receiver;
            BaseLatencyMs = baseLatency; OutputLatencyMs = outputLatency;
            ReceivedAt = Stopwatch.GetTimestamp();
        }
    }

    // Single receiver's scoped report. No background worker, no network discovery.
    // The enclosing server already enforces its private subnet and random URL token.
    internal sealed class PhoneLatencyState
    {
        private readonly object gate = new object();
        private IPAddress receiver;
        private int generation;
        private PhoneLatencyReport latest;

        internal int Begin(IPAddress peer)
        {
            lock (gate)
            {
                generation = generation == int.MaxValue ? 1 : generation + 1;
                receiver = peer;
                latest = null;
                return generation;
            }
        }

        internal void End(int session)
        {
            lock (gate)
            {
                if (generation != session) return;
                receiver = null;
                latest = null;
            }
        }

        internal bool TryEpoch(IPAddress peer, out int epoch)
        {
            lock (gate)
            {
                epoch = generation;
                return receiver != null && receiver.Equals(peer);
            }
        }

        // Numeric-only, tightly bounded path segments: epoch/min/median/max/buffer/base/output.
        internal bool TryReport(IPAddress peer, string payload, int senderMs)
        {
            if (payload == null || payload.Length > 64 || senderMs < 0 || senderMs > 1000) return false;
            string[] parts = payload.Split('/');
            if (parts.Length != 7) return false;
            int[] values = new int[7];
            for (int i = 0; i < values.Length; i++)
                if (!int.TryParse(parts[i], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out values[i])) return false;
            if (values[0] <= 0 || values[1] < 0 || values[1] > values[2] || values[2] > values[3] ||
                values[3] > 5000 || values[4] < 0 || values[4] > 5000 ||
                values[5] < -1 || values[5] > 5000 || values[6] < -1 || values[6] > 5000) return false;
            lock (gate)
            {
                if (receiver == null || !receiver.Equals(peer) || values[0] != generation) return false;
                latest = new PhoneLatencyReport(values[1], values[2], values[3], senderMs, values[4], values[5], values[6]);
                return true;
            }
        }

        internal PhoneLatencyReport Latest
        {
            get
            {
                lock (gate)
                {
                    // Don't present old network/buffer readings after a reconnect or long delay.
                    if (latest == null || (Stopwatch.GetTimestamp() - latest.ReceivedAt) / (double)Stopwatch.Frequency > 60)
                        return null;
                    return latest;
                }
            }
        }
    }
}

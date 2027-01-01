using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

namespace SBAB
{
    // An optional, bounded tap of PCM blocks successfully written by the sender.
    // The sender owns no FFT work. Only the existing playback-monitor worker reads the tap.
    internal sealed class PhoneSpectrumTap
    {
        internal const int Capacity = 12;
        private readonly Queue<byte[]> blocks = new Queue<byte[]>(Capacity);
        private readonly object sync = new object();
        private readonly int rate;
        private volatile bool enabled;
        private bool gap;

        internal PhoneSpectrumTap(int sampleRate)
        {
            rate = sampleRate;
        }

        internal void SetEnabled(bool value)
        {
            lock (sync)
            {
                if (enabled == value) return;
                blocks.Clear();
                gap = false;
                enabled = value;
            }
        }

        // Existing sender buffers are immutable after the write, including the idle silence block.
        internal void Publish(byte[] pcm)
        {
            if (!enabled) return;
            lock (sync)
            {
                if (!enabled) return;
                if (blocks.Count == Capacity)
                {
                    blocks.Dequeue();
                    gap = true;
                }
                blocks.Enqueue(pcm);
            }
        }

        internal byte[] Take(out bool discontinuity)
        {
            lock (sync)
            {
                discontinuity = gap;
                gap = false;
                return blocks.Count == 0 ? null : blocks.Dequeue();
            }
        }

        internal int Depth { get { lock (sync) return blocks.Count; } }

        internal static void AnalyzeBlock(SpectrumAnalyzer analyzer, byte[] pcm)
        {
            for (int offset = 0; offset + 3 < pcm.Length; offset += 4)
            {
                // Explicit little-endian PCM16 matches the actual phone wire format.
                float l = unchecked((short)(pcm[offset] | pcm[offset + 1] << 8)) / 32768f;
                float r = unchecked((short)(pcm[offset + 2] | pcm[offset + 3] << 8)) / 32768f;
                analyzer.SetSample(0, l);
                analyzer.SetSample(1, r);
                analyzer.Advance();
            }
        }

        internal void Analyze(Func<bool> running, Action<PlaybackFrame> publish)
        {
            var analyzer = new SpectrumAnalyzer(2, rate);
            var clock = Stopwatch.StartNew();
            long lastBlock = -1, lastFrame = -60;
            bool received = false, empty = false;
            while (running())
            {
                // Bound work per pass, even if the TCP sender is draining a backlog quickly.
                for (int count = 0; count < Capacity && running(); count++)
                {
                    bool discontinuity;
                    byte[] pcm = Take(out discontinuity);
                    if (discontinuity) analyzer.Clear();
                    if (pcm == null) break;
                    AnalyzeBlock(analyzer, pcm);
                    lastBlock = clock.ElapsedMilliseconds;
                    received = true;
                }

                long now = clock.ElapsedMilliseconds;
                if (now - lastFrame >= 60)
                {
                    if (lastBlock < 0 || now - lastBlock > 180)
                    {
                        if (!empty)
                        {
                            analyzer.Clear();
                            publish(new PlaybackFrame(null, SpectrumAnalyzer.PeakFloor, "Waiting for PCM"));
                            received = false;
                            empty = true;
                        }
                    }
                    else if (received)
                    {
                        float peak;
                        float[] spectrum = analyzer.Snapshot(out peak);
                        publish(new PlaybackFrame(spectrum, peak,
                            peak > SpectrumAnalyzer.PeakFloor ? null : "Silent"));
                        received = false;
                        empty = false;
                    }
                    lastFrame = now;
                }
                Thread.Sleep(15);
            }
        }
    }

    internal static class SpectrumRouting
    {
        internal static bool UsePhone(bool enabled, bool eqTargetOnly, PhoneSpectrumTap phone)
        {
            return enabled && !eqTargetOnly && phone != null;
        }

        internal static string LocalEndpoint(bool enabled, bool eqTargetOnly, string defaultId, string eqId)
        {
            if (!enabled) return null;
            return !eqTargetOnly && !string.IsNullOrEmpty(defaultId) ? defaultId : eqId;
        }

        internal static string LocalLabel(bool eqTargetOnly, string defaultId)
        {
            return !eqTargetOnly && !string.IsNullOrEmpty(defaultId) ? "Windows default" : "EQ target";
        }
    }
}

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Threading;

namespace SBAB
{
    // The shared monotonic clock is independent of Windows wall-clock changes.
    // The timestamp denotes the nominal arrival of a completed PCM block.
    internal sealed class PhoneTimedBlock
    {
        internal readonly byte[] Pcm;
        internal readonly double TimeMs;

        internal PhoneTimedBlock(byte[] pcm, double timeMs)
        { Pcm = pcm; TimeMs = timeMs; }
    }

    internal sealed class PhoneBlockTimeline
    {
        private double nextMs = double.NaN;
        private double durationMs;
        private double lastRealMs;
        private bool idle;

        internal static double NowMs
        { get { return Stopwatch.GetTimestamp() * (1000.0 / Stopwatch.Frequency); } }

        internal void Configure(int rate, double now)
        {
            durationMs = Math.Max(1, rate / 50) * 1000.0 / rate;
            nextMs = double.NaN;
            lastRealMs = now;
            idle = false;
        }

        private double Stamp(double now)
        {
            // Preserve sample spacing across burst delivery. After a genuine gap,
            // start a new segment rather than inventing a long missing PCM backlog.
            if (double.IsNaN(nextMs) || now - nextMs > 100) nextMs = now;
            double result = nextMs;
            // Small long-term discipline prevents sample-clock drift from
            // pushing a live stream arbitrarily ahead of the host clock.
            double error = now - nextMs;
            double correction = Math.Abs(error) < 35 ? 0 : Math.Max(-0.04, Math.Min(0.04, error * 0.001));
            nextMs += durationMs + correction;
            return result;
        }

        internal double Real(double now)
        {
            lastRealMs = now;
            idle = false;
            return Stamp(now);
        }

        internal bool TryIdle(double now, out double timestamp)
        {
            timestamp = 0;
            if (durationMs <= 0 || now - lastRealMs < 100) return false;
            if (!idle)
            {
                idle = true;
                if (double.IsNaN(nextMs) || nextMs < now) nextMs = now;
            }
            if (nextMs > now) return false;
            timestamp = Stamp(now);
            return true;
        }
    }

    // Receiver identity is private to its individual streaming response, not
    // the shared QR URL or IP alone. All queues hold immutable PCM references.
    internal sealed class PhoneReceiverSession
    {
        internal readonly string Token;
        internal readonly string Intent;
        internal readonly Guid Id = Guid.NewGuid();
        internal readonly long ConnectedAt = Stopwatch.GetTimestamp();
        private readonly Action closeConnection;
        private long dropped, writeStalls, sentBytes;
        internal long Dropped { get { return Interlocked.Read(ref dropped); } }
        internal long WriteStalls { get { return Interlocked.Read(ref writeStalls); } }
        internal long SentBytes { get { return Interlocked.Read(ref sentBytes); } }
        internal double ConnectedSeconds { get { return (Stopwatch.GetTimestamp() - ConnectedAt) / (double)Stopwatch.Frequency; } }
        internal void RecordWrite(int count, bool stalled)
        {
            Interlocked.Add(ref sentBytes, count);
            if (stalled) Interlocked.Increment(ref writeStalls);
        }
        internal void CloseConnection() { if (closeConnection != null) closeConnection(); }
        internal readonly IPAddress Peer;
        internal readonly PhoneDiagnosticsTap Diagnostics;
        internal readonly PhoneLatencyState Latency = new PhoneLatencyState();
        internal volatile PhoneSpectrumTap Spectrum;
        internal volatile bool Active = true, Controller;
        internal volatile bool Ready;
        private readonly Queue<PhoneTimedBlock> blocks = new Queue<PhoneTimedBlock>(PhonePcmQueue.Capacity);
        private int peak;
        internal int Epoch { get; private set; }
        internal bool CanControl { get { return Active && Ready && Controller; } }
        internal int Depth { get { lock (blocks) return blocks.Count; } }
        internal int Peak { get { lock (blocks) return peak; } }

        internal PhoneReceiverSession(IPAddress peer, string endpointId, string intent = null, Action close = null)
        {
            Peer = peer; Intent = intent; closeConnection = close;
            byte[] token = new byte[16];
            using (var rng = new RNGCryptoServiceProvider()) rng.GetBytes(token);
            Token = BitConverter.ToString(token).Replace("-", "").ToLowerInvariant();
            Diagnostics = new PhoneDiagnosticsTap(endpointId);
        }

        internal void Open(int rate)
        {
            Spectrum = new PhoneSpectrumTap(rate);
            Epoch = Latency.Begin(Peer);
            Ready = true;
        }

        // Drop only this slow client's oldest block; never block the capture
        // worker on a network write, and never mutate the shared PCM bytes.
        internal bool Enqueue(PhoneTimedBlock data)
        {
            lock (blocks)
            {
                if (!Active) return false;
                bool dropped = blocks.Count >= PhonePcmQueue.Capacity;
                if (dropped) { blocks.Dequeue(); Interlocked.Increment(ref this.dropped); }
                blocks.Enqueue(data);
                Monitor.Pulse(blocks);
                if (blocks.Count > peak) peak = blocks.Count;
                return dropped;
            }
        }

        internal PhoneTimedBlock Take()
        {
            lock (blocks) return blocks.Count == 0 ? null : blocks.Dequeue();
        }

        internal void WaitForData(int milliseconds)
        {
            lock (blocks)
                if (Active && blocks.Count == 0) Monitor.Wait(blocks, Math.Max(1, milliseconds));
        }

        internal void End()
        {
            Active = false;
            Controller = Ready = false;
            Latency.End(Epoch);
            Diagnostics.Meter.Stop();
            var spectrum = Spectrum;
            if (spectrum != null) spectrum.SetEnabled(false);
            lock (blocks) { blocks.Clear(); Monitor.PulseAll(blocks); }
        }
    }

    internal sealed class PhoneReceiverGroup
    {
        internal const int Limit = 6;
        private readonly object gate = new object();
        private readonly string endpointId;
        private readonly List<PhoneReceiverSession> receivers = new List<PhoneReceiverSession>(Limit);
        private bool revoked;
        private long drops;
        private int maxPeak;
        // Accessed only by the single capture worker; receiver joins never
        // influence timestamp generation or the pacing of another receiver.
        private readonly PhoneBlockTimeline timeline = new PhoneBlockTimeline();
        private byte[] silence;
        
        internal void Configure(int rate)
        {
            timeline.Configure(rate, PhoneBlockTimeline.NowMs);
            silence = new byte[Math.Max(1, rate / 50) * 4];
        }

        internal void PublishIdle()
        {
            double timestamp;
            if (silence != null && timeline.TryIdle(PhoneBlockTimeline.NowMs, out timestamp))
                PublishTimed(new PhoneTimedBlock(silence, timestamp));
        }

        internal PhoneReceiverGroup(string endpointId) { this.endpointId = endpointId; }
        internal int Count { get { lock (gate) return receivers.Count; } }
        internal PhoneReceiverSession Primary { get { lock (gate) return revoked || receivers.Count == 0 ? null : receivers[0]; } }
        internal long Drops { get { return Interlocked.Read(ref drops); } }
        internal int Peak { get { lock (gate) return maxPeak; } }
        internal int Depth
        {
            get
            {
                lock (gate)
                {
                    int depth = 0;
                    foreach (var receiver in receivers) depth = Math.Max(depth, receiver.Depth);
                    return depth;
                }
            }
        }

        internal PhoneReceiverSession Join(IPAddress peer, string intent = null, Action close = null)
        {
            lock (gate)
            {
                if (revoked || receivers.Count >= Limit) return null;
                var receiver = new PhoneReceiverSession(peer, endpointId, intent, close) { Controller = receivers.Count == 0 };
                receivers.Add(receiver);
                return receiver;
            }
        }

        internal PhoneReceiverSession[] Snapshot()
        {
            lock (gate) return revoked ? new PhoneReceiverSession[0] : receivers.ToArray();
        }

        internal bool HasIntent(string intent)
        {
            if (intent == null) return false;
            lock (gate)
                foreach (var receiver in receivers)
                    if (receiver.Intent == intent && receiver.Active) return true;
            return false;
        }

        internal PhoneReceiverSession Find(string token, IPAddress peer)
        {
            if (string.IsNullOrEmpty(token) || peer == null) return null;
            lock (gate)
            {
                if (revoked) return null;
                foreach (var receiver in receivers)
                    if (receiver.Active && receiver.Ready && receiver.Token == token && receiver.Peer.Equals(peer))
                        return receiver;
                return null;
            }
        }

        internal void Leave(PhoneReceiverSession receiver)
        {
            lock (gate)
            {
                if (!receivers.Remove(receiver)) return;
                receiver.End(); // revoke old controller before promoting next
                if (!revoked && receivers.Count > 0) receivers[0].Controller = true;
            }
        }

        internal void RevokeAll()
        {
            lock (gate)
            {
                revoked = true;
                foreach (var receiver in receivers) receiver.Controller = false;
            }
        }

        internal void Publish(byte[] pcm)
        {
            PublishTimed(new PhoneTimedBlock(pcm, timeline.Real(PhoneBlockTimeline.NowMs)));
        }

        private void PublishTimed(PhoneTimedBlock block)
        {
            lock (gate)
            {
                if (revoked) return;
                foreach (var receiver in receivers)
                {
                    if (receiver.Enqueue(block)) Interlocked.Increment(ref drops);
                    maxPeak = Math.Max(maxPeak, receiver.Peak);
                }
            }
        }
    }

    // Deliberate PC disconnects deny the same listening intent. Never store
    // browser identity or IP on disk; expiry/bounds prevent accumulating state.
    internal sealed class PhoneKickHistory
    {
        internal const int Limit = 64;
        private readonly Queue<string> order = new Queue<string>();
        private readonly HashSet<string> blocked = new HashSet<string>(StringComparer.Ordinal);
        internal bool Contains(string intent) { return intent != null && blocked.Contains(intent); }
        internal void Add(string intent)
        {
            if (intent == null || !blocked.Add(intent)) return;
            order.Enqueue(intent);
            if (order.Count > Limit) blocked.Remove(order.Dequeue());
        }
    }

    // One group and one capture/DSP generation, retained until the last
    // receiver leaves. A retired capture cannot publish to a new generation.
    internal sealed class PhoneCaptureSession
    {
        internal readonly PhoneReceiverGroup Receivers;
        internal readonly PhonePcmQueue Pcm;

        internal PhoneCaptureSession(string endpointId, Func<PhoneTuning> tuning)
        {
            Receivers = new PhoneReceiverGroup(endpointId);
            Pcm = new PhonePcmQueue(tuning, Receivers.Publish);
        }

        internal void Configure(WaveMixFormat format)
        {
            Pcm.Configure(format);
            Receivers.Configure(format.SampleRate);
        }
    }
}

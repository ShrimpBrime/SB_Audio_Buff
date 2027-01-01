using System;
using System.Threading;

namespace SBAB
{
    internal sealed class SignalLevelSnapshot
    {
        internal readonly double Peak, Hold;
        internal readonly long FullScaleSamples;
        internal readonly bool HasSamples;
        internal SignalLevelSnapshot(double peak, double hold, long fullScaleSamples, bool hasSamples)
        {
            Peak = peak; Hold = hold; FullScaleSamples = fullScaleSamples; HasSamples = hasSamples;
        }
        internal static string Db(double peak, IFormatProvider culture)
        {
            return peak <= 0 ? "−∞ dBFS" : (20 * Math.Log10(peak)).ToString("0.0", culture) + " dBFS";
        }
    }

    // One peak (across channels), held maximum, and count of samples at/over
    // full scale. Not a true-peak, acoustic, or historical distortion detector.
    // No sample storage, FFT, or per-sample locks. Only enabled on request.
    internal sealed class SignalLevelMeter
    {
        private readonly object gate = new object();
        private volatile bool enabled;
        private volatile int generation;
        private double peak, hold;
        private long fullScale;
        private bool received;

        internal bool Enabled { get { return enabled; } }

        internal void Start()
        {
            lock (gate)
            {
                Clear();
                enabled = true;
            }
        }

        internal void Stop()
        {
            lock (gate)
            {
                enabled = false;
                unchecked { generation++; }
            }
        }

        internal void Reset()
        {
            lock (gate) Clear();
        }

        private void Clear()
        {
            unchecked { generation++; }
            peak = hold = 0;
            fullScale = 0;
            received = false;
        }

        internal SignalLevelSnapshot ReadInterval()
        {
            lock (gate)
            {
                var result = new SignalLevelSnapshot(peak, hold, fullScale, received);
                peak = 0; received = false;
                return result;
            }
        }

        private void Publish(int epoch, double max, long clips, bool hasSamples)
        {
            if (!hasSamples) return;
            lock (gate)
            {
                if (!enabled || generation != epoch) return; // discard in-flight samples from before Reset/Stop
                peak = Math.Max(peak, max);
                hold = Math.Max(hold, max);
                fullScale += Math.Min(clips, long.MaxValue - fullScale);
                received = true;
            }
        }

        // Capture uses the native endpoint format, including the signed integer
        // positive rail and possible >0 dBFS samples on float output.
        internal void ObserveLocal(WaveMixFormat format, byte[] bytes, int frames, bool silent)
        {
            int epoch = generation;
            if (!enabled || frames <= 0) return;
            if (silent) { Publish(epoch, 0, 0, true); return; }
            double max = 0, positiveRail = format.DiagnosticPositiveRail;
            long clips = 0;
            bool valid = false;
            for (int i = 0; i < frames; i++)
            {
                int offset = i * format.FrameBytes;
                for (int channel = 0; channel < format.Channels; channel++)
                {
                    double sample = format.DiagnosticSample(bytes, offset, channel);
                    if (double.IsNaN(sample) || double.IsInfinity(sample)) continue;
                    valid = true;
                    double magnitude = Math.Abs(sample);
                    if (magnitude > max) max = magnitude;
                    if (sample >= positiveRail || sample <= -1.0) clips++;
                }
            }
            Publish(epoch, max, clips, valid);
        }

        // Analyze the immutable stereo PCM16 block only after a successful
        // socket write. Count positive and negative integer rails exactly.
        internal void ObservePhone(byte[] pcm)
        {
            int epoch = generation;
            if (!enabled) return;
            int max = 0;
            long clips = 0;
            for (int i = 0; i + 1 < pcm.Length; i += 2)
            {
                int sample = unchecked((short)(pcm[i] | pcm[i + 1] << 8));
                int magnitude = Math.Abs(sample);
                if (magnitude > max) max = magnitude;
                if (sample == short.MaxValue || sample == short.MinValue) clips++;
            }
            Publish(epoch, max / 32768.0, clips, pcm.Length >= 2);
        }
    }

    // A unique tap per connection. It is not reused on reconnect.
    internal sealed class PhoneDiagnosticsTap
    {
        internal readonly string EndpointId;
        internal readonly SignalLevelMeter Meter = new SignalLevelMeter();
        internal PhoneDiagnosticsTap(string endpointId) { EndpointId = endpointId; }
    }

    // A local, read-only loopback capture only while monitoring is requested.
    // No FFT or audio/driver settings changes; the existing capture path owns COM.
    internal sealed class LocalLevelCapture : IDisposable
    {
        private static readonly NativeWorkerSlot CaptureSlot = new NativeWorkerSlot();
        private volatile bool stopped;
        private volatile string error;
        internal readonly SignalLevelMeter Meter = new SignalLevelMeter();
        internal string Error { get { return error; } }

        internal LocalLevelCapture(string endpointId)
        {
            var lease = CaptureSlot.TryAcquire();
            if (lease == null) throw new InvalidOperationException("Previous local monitor is still closing; retry shortly.");
            try
            {
                Meter.Start();
                var worker = new Thread(() =>
                {
                    try { LoopbackAudio.StreamPcm(endpointId, () => !stopped, null, Meter.ObserveLocal); }
                    catch (Exception ex) { if (!stopped) error = ex.Message; }
                    finally { lease.Dispose(); }
                }) { IsBackground = true, Name = "SBAB diagnostic level capture" };
                worker.SetApartmentState(ApartmentState.MTA);
                worker.Start();
            }
            catch
            {
                lease.Dispose();
                Dispose();
                throw;
            }
        }

        public void Dispose()
        {
            stopped = true;
            Meter.Stop();
        }
    }
}

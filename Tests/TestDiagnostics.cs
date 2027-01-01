using System;
using System.Net;
using System.Globalization;
using System.Runtime.InteropServices;

namespace SBAB
{
    internal static class TestDiagnostics
    {
        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private static WaveMixFormat Format(int channels, int bits, bool floating, int validBits = 0, int rate = 48000)
        {
            IntPtr value = Marshal.AllocHGlobal(40);
            try
            {
                for (int i = 0; i < 40; i++) Marshal.WriteByte(value, i, 0);
                Marshal.WriteInt16(value, 0, (short)(validBits == 0 ? (floating ? 3 : 1) : unchecked((short)0xfffe)));
                Marshal.WriteInt16(value, 2, (short)channels);
                Marshal.WriteInt32(value, 4, rate);
                Marshal.WriteInt32(value, 8, rate * channels * bits / 8);
                Marshal.WriteInt16(value, 12, (short)(channels * bits / 8));
                Marshal.WriteInt16(value, 14, (short)bits);
                if (validBits != 0)
                {
                    Marshal.WriteInt16(value, 16, 22);
                    Marshal.WriteInt16(value, 18, (short)validBits);
                    byte[] subtype = new Guid(floating ? "00000003-0000-0010-8000-00AA00389B71" : "00000001-0000-0010-8000-00AA00389B71").ToByteArray();
                    Marshal.Copy(subtype, 0, IntPtr.Add(value, 24), 16);
                }
                return new WaveMixFormat(value);
            }
            finally { Marshal.FreeHGlobal(value); }
        }

        private static void CheckTone(WaveMixFormat format, SpeakerChannel channel)
        {
            byte[] samples = SpeakerTone.Build(format, channel);
            int frames = samples.Length / format.FrameBytes;
            Require(frames == 33600, "tone duration");
            for (int c = 0; c < format.Channels; c++)
            {
                bool active = channel == SpeakerChannel.Both || (channel == SpeakerChannel.Left ? c == 0 : c == 1);
                double peak = 0;
                for (int i = 0; i < frames; i++)
                {
                    float sample = format.Sample(samples, i * format.FrameBytes, c);
                    Require(!float.IsInfinity(sample) && !float.IsNaN(sample), "nonfinite tone");
                    peak = Math.Max(peak, Math.Abs(sample));
                    if (i == 0 || i == frames - 1) Require(sample == 0, "tone should fade to zero");
                }
                Require(active ? Math.Abs(peak - SpeakerTone.Amplitude) < .009 : peak == 0, "tone amplitude/channel isolation");
            }
        }

        private static void CheckFrequency()
        {
            var format = Format(2, 32, true);
            foreach (int frequency in new[] { 20, 100, 550, 1000, 10000, 20000 })
            {
                byte[] samples = SpeakerTone.Build(format, SpeakerChannel.Right, frequency);
                int start = format.SampleRate / 10, end = format.SampleRate * 6 / 10;
                int positiveCrossings = 0;
                float previous = format.Sample(samples, start * format.FrameBytes, 1);
                for (int i = start + 1; i <= end; i++)
                {
                    int offset = i * format.FrameBytes;
                    float current = format.Sample(samples, offset, 1);
                    if (previous <= 0 && current > 0) positiveCrossings++;
                    previous = current;
                    Require(format.Sample(samples, offset, 0) == 0, "adjustable tone channel isolation");
                    Require(Math.Abs(current) <= SpeakerTone.Amplitude + 1e-7, "adjustable tone level");
                }
                Require(Math.Abs(positiveCrossings - frequency / 2.0) <= 1, "adjustable frequency");
            }
            foreach (int invalid in new[] { 19, 20001, -100 })
            {
                bool rejected = false;
                try { SpeakerTone.Build(format, SpeakerChannel.Both, invalid); }
                catch (ArgumentOutOfRangeException) { rejected = true; }
                Require(rejected, "out of range tone");
            }
            bool nyquist = false;
            try { SpeakerTone.Build(Format(2, 32, true, 0, 8000), SpeakerChannel.Both, 4000); }
            catch (NotSupportedException) { nyquist = true; }
            Require(nyquist, "Nyquist check");
        }

        private static byte[] SampleBytes(Array samples, int bytesPerSample)
        {
            byte[] bytes = new byte[samples.Length * bytesPerSample];
            Buffer.BlockCopy(samples, 0, bytes, 0, bytes.Length);
            return bytes;
        }

        private static void CheckLevels()
        {
            var meter = new SignalLevelMeter();
            var floatFormat = Format(2, 32, true);
            var over = SampleBytes(new[] { .5f, -.25f, 1.25f, -1f, float.NaN, float.PositiveInfinity }, 4);
            meter.ObserveLocal(floatFormat, over, 3, false);
            Require(!meter.ReadInterval().HasSamples, "disabled local monitor");
            meter.Start();
            meter.ObserveLocal(floatFormat, over, 3, false);
            var levels = meter.ReadInterval();
            Require(levels.HasSamples && levels.Peak == 1.25 && levels.Hold == 1.25 && levels.FullScaleSamples == 2,
                "float native peak and over-range count; ignore nonfinite samples");
            meter.ObserveLocal(floatFormat, SampleBytes(new[] { .25f, -.5f }, 4), 1, false);
            levels = meter.ReadInterval();
            Require(levels.HasSamples && levels.Peak == .5 && levels.Hold == 1.25 && levels.FullScaleSamples == 2,
                "current interval changes; hold and clip count persist");
            levels = meter.ReadInterval();
            Require(!levels.HasSamples && levels.Hold == 1.25 && levels.FullScaleSamples == 2, "no packets retains hold");
            meter.ObserveLocal(floatFormat, new byte[0], 10, true);
            levels = meter.ReadInterval();
            Require(levels.HasSamples && levels.Peak == 0 && levels.Hold == 1.25, "silent native packet");
            meter.Reset();
            levels = meter.ReadInterval();
            Require(levels.Hold == 0 && levels.FullScaleSamples == 0 && !levels.HasSamples, "reset levels");
            meter.ObserveLocal(Format(2, 8, false), new byte[] { 0, 255, 1, 254 }, 2, false);
            Require(meter.ReadInterval().FullScaleSamples == 2, "8-bit PCM rails");
            meter.Reset();
            var pcm16 = SampleBytes(new short[] { short.MinValue, short.MaxValue, -32767, 32766 }, 2);
            meter.ObserveLocal(Format(2, 16, false), pcm16, 2, false);
            Require(meter.ReadInterval().FullScaleSamples == 2, "16-bit PCM rails");
            meter.Reset();
            var pcm32 = SampleBytes(new[] { int.MinValue, int.MaxValue, int.MinValue + 1, int.MaxValue - 1 }, 4);
            meter.ObserveLocal(Format(2, 32, false), pcm32, 2, false);
            Require(meter.ReadInterval().FullScaleSamples == 2, "32-bit PCM rail precision");
            meter.Reset();
            var pcm24in32 = SampleBytes(new[] { int.MinValue, 0x7fffff00, int.MinValue + 256, 0x7ffffe00 }, 4);
            meter.ObserveLocal(Format(2, 32, false, 24), pcm24in32, 2, false);
            Require(meter.ReadInterval().FullScaleSamples == 2, "24 valid bits in 32-bit PCM rails");
            meter.Reset();
            meter.ObserveLocal(Format(2, 64, true), SampleBytes(new[] { .999999999, -1.1 }, 8), 1, false);
            levels = meter.ReadInterval();
            Require(levels.FullScaleSamples == 1 && levels.Peak == 1.1, "float64 peak precision");
            meter.Reset();
            meter.ObservePhone(pcm16);
            levels = meter.ReadInterval();
            Require(levels.Peak == 1 && levels.FullScaleSamples == 2, "phone signed PCM rails");
            meter.Stop();
            meter.ObservePhone(pcm16);
            Require(!meter.ReadInterval().HasSamples && meter.ReadInterval().FullScaleSamples == 2, "stop does not collect samples");
            meter.Start();
            Require(meter.ReadInterval().FullScaleSamples == 0, "new monitoring session clears count");

            // Exercise actual emitted phone PCM from the existing stream DSP and quantizer.
            foreach (bool limited in new[] { false, true })
            {
                var tap = new PhoneDiagnosticsTap("test-endpoint");
                tap.Meter.Start();
                var tuning = limited ? PhoneTuning.FromEq(new EqSettings { Bypass = false, Limiter = true }) : PhoneTuning.Raw;
                var queue = new PhonePcmQueue(() => tuning);
                queue.Configure(floatFormat);
                int frames = floatFormat.SampleRate / 50;
                float[] input = new float[frames * 2];
                for (int i = 0; i < input.Length; i++) input[i] = i % 2 == 0 ? 1.2f : -1.2f;
                queue.Add(floatFormat, SampleBytes(input, 4), frames, false);
                byte[] wire = queue.Take();
                Require(wire != null && wire.Length == frames * 4, "actual phone output block");
                tap.Meter.ObservePhone(wire);
                levels = tap.Meter.ReadInterval();
                Require(limited ? levels.FullScaleSamples == 0 && levels.Peak < .9
                    : levels.FullScaleSamples == frames * 2 && levels.Peak == 1,
                    "phone post-DSP full-scale indicator vs limiter");
                var freshTap = new PhoneDiagnosticsTap("test-endpoint");
                Require(!freshTap.Meter.Enabled && freshTap.Meter.ReadInterval().FullScaleSamples == 0,
                    "new phone session must start clean");
            }
        }

        private static void CheckPhone()
        {
            var state = new PhoneLatencyState();
            var peer = IPAddress.Parse("192.168.1.4");
            var other = IPAddress.Parse("192.168.1.5");
            int epoch;
            Require(!state.TryEpoch(peer, out epoch), "inactive stream");
            int session = state.Begin(peer);
            Require(state.TryEpoch(peer, out epoch) && epoch == session, "active stream");
            Require(!state.TryEpoch(other, out epoch), "different peer");
            string valid = session + "/8/10/20/300/10/40";
            Require(!state.TryReport(other, valid, 20), "wrong peer");
            foreach (string invalid in new[] {"0/8/10/20/300/10/40", session + "/11/10/20/300/10/40",
                session + "/8/10/5001/300/10/40", session + "/8/10/20/-1/10/40", session + "/8/10/20/300/-2/40",
                session + "/8/10/20/300/10/40/1", "invalid"})
                Require(!state.TryReport(peer, invalid, 20), "invalid report accepted");
            Require(state.TryReport(peer, valid, 20), "valid report refused");
            var report = state.Latest;
            Require(report != null && report.OutputKnown && report.EstimateMs == 375, "estimate arithmetic");
            Require(state.TryReport(peer, session + "/8/10/20/300/-1/-1", 0), "unknown browser latencies");
            Require(!state.Latest.OutputKnown && state.Latest.EstimateMs == 305, "partial estimate");
            state.End(session);
            Require(state.Latest == null && !state.TryReport(peer, valid, 20), "disconnect invalidates report");
            int next = state.Begin(peer);
            Require(next != session && !state.TryReport(peer, valid, 20), "reconnect rejects stale epoch");
            state.End(session);
            Require(state.TryEpoch(peer, out epoch) && epoch == next, "old end cannot invalidate reconnect");
            state.End(next);
        }

        [MTAThread]
        private static int Main(string[] args)
        {
            try
            {
                foreach (var format in new[] { Format(2, 8, false), Format(2, 16, false), Format(2, 24, false),
                    Format(2, 32, false), Format(2, 32, true), Format(2, 64, true), Format(2, 32, false, 24) })
                    foreach (SpeakerChannel channel in Enum.GetValues(typeof(SpeakerChannel))) CheckTone(format, channel);
                CheckTone(Format(1, 16, false), SpeakerChannel.Both);
                bool rejected = false;
                try { SpeakerTone.Build(Format(1, 16, false), SpeakerChannel.Left); }
                catch (NotSupportedException) { rejected = true; }
                Require(rejected, "mono must reject L/R test");
                var data = new AudioDeviceDiagnostics(Format(2, 32, true), 480, 125000, 100000, 30000);
                Require(data.BufferMs == 10 && data.StreamMs == 12.5 && data.PeriodMs == 10 && data.MinimumPeriodMs == 3,
                    "WASAPI units");
                var culture = CultureInfo.InvariantCulture;
                Require(data.FormatReportedLatency(culture) == "12.5 ms", "positive latency display");
                foreach (long unavailable in new long[] { 0, -1 })
                {
                    var missing = new AudioDeviceDiagnostics(Format(2, 32, true), 1056, unavailable, 100000, 30000);
                    Require(missing.FormatReportedLatency(culture) == "Not reported by driver", "unavailable latency display");
                    Require(missing.BufferMs == 22 && missing.PeriodMs == 10 && missing.MinimumPeriodMs == 3,
                        "other device readings preserved");
                }
                var tiny = new AudioDeviceDiagnostics(Format(2, 32, true), 480, 500, 100000, 30000);
                Require(tiny.FormatReportedLatency(culture) == "< 0.1 ms", "positive sub-resolution latency");
                CheckFrequency();
                CheckLevels();
                CheckPhone();
                Console.WriteLine("PASS: actual adjustable tone encoding, native and phone PCM peaks/hold/full-scale counts, limiter output, WASAPI units and session-scoped phone reports.");
                if (args.Length == 1 && args[0] == "native")
                {
                    var native = LoopbackAudio.ReadAudioDiagnostics(AudioEndpoints.DefaultPlaybackId());
                    Console.WriteLine("Default output: {0} Hz, {1} channels, reported {2}; no tone played.",
                        native.SampleRate, native.Channels, native.FormatReportedLatency(CultureInfo.CurrentCulture));
                }
                return 0;
            }
            catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        }
    }
}

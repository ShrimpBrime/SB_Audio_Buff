using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace SBAB
{
    internal enum SpeakerChannel { Left, Right, Both }

    internal sealed class AudioDeviceDiagnostics
    {
        internal readonly int SampleRate, Channels, Bits, BufferFrames;
        internal readonly string Encoding;
        internal readonly double StreamMs, PeriodMs, MinimumPeriodMs;
        internal double BufferMs { get { return BufferFrames * 1000.0 / SampleRate; } }

        // A zero result is not proof of zero playback latency. Preserve the
        // API's raw value and format the unavailable case explicitly.
        internal string FormatReportedLatency(IFormatProvider provider)
        {
            if (StreamMs <= 0) return "Not reported by driver";
            if (StreamMs < 0.1) return "< " + 0.1.ToString("0.0", provider) + " ms";
            return StreamMs.ToString("0.0", provider) + " ms";
        }

        internal AudioDeviceDiagnostics(WaveMixFormat format, uint frames, long stream, long period, long minimum)
        {
            SampleRate = format.SampleRate;
            Channels = format.Channels;
            Bits = format.BitsPerSample;
            Encoding = format.EncodingName;
            BufferFrames = checked((int)frames);
            StreamMs = stream / 10000.0; // REFERENCE_TIME units are 100 ns.
            PeriodMs = period / 10000.0;
            MinimumPeriodMs = minimum / 10000.0;
        }
    }

    internal static class SpeakerTone
    {
        internal const int MinimumFrequency = 20, MaximumFrequency = 20000, DefaultFrequency = 550;
        internal const double DurationSeconds = .70;
        internal const double Amplitude = .06309573445; // -24 dBFS peak, before user's effects/volume.

        internal static byte[] Build(WaveMixFormat format, SpeakerChannel channel, int frequencyHz = DefaultFrequency)
        {
            if (frequencyHz < MinimumFrequency || frequencyHz > MaximumFrequency)
                throw new ArgumentOutOfRangeException("frequencyHz", "Choose a frequency from 20 to 20,000 Hz.");
            if (frequencyHz * 2 >= format.SampleRate)
                throw new NotSupportedException("Choose a frequency below " + (format.SampleRate / 2) + " Hz for this output's sample rate.");
            if (format.Channels > 2 || (format.Channels != 2 && channel != SpeakerChannel.Both))
                throw new NotSupportedException("Left/right tests require a stereo output. Both also supports mono.");
            if (format.Channels == 2 && format.ChannelMask != 0 && format.ChannelMask != 3)
                throw new NotSupportedException("Speaker tests require a standard front-left/front-right stereo layout.");
            int frames = (int)Math.Round(format.SampleRate * DurationSeconds);
            byte[] tone = new byte[checked(frames * format.FrameBytes)];
            int ramp = Math.Max(1, format.SampleRate / 50);
            for (int i = 0; i < frames; i++)
            {
                double edge = Math.Min(1.0, Math.Min(i, frames - 1 - i) / (double)ramp);
                double envelope = .5 - .5 * Math.Cos(Math.PI * edge);
                float sample = (float)(Amplitude * envelope * Math.Sin(2 * Math.PI * frequencyHz * i / format.SampleRate));
                for (int c = 0; c < format.Channels; c++)
                {
                    bool selected = channel == SpeakerChannel.Both || (channel == SpeakerChannel.Left ? c == 0 : c == 1);
                    format.WriteSample(tone, i * format.FrameBytes, c, selected ? sample : 0);
                }
            }
            return tone;
        }
    }

    internal static partial class LoopbackAudio
    {
        [ComImport, Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioRenderClient
        {
            [PreserveSig] int GetBuffer(uint frames, out IntPtr data);
            [PreserveSig] int ReleaseBuffer(uint frames, uint flags);
        }

        // On-demand only: initialize an ordinary render client, without starting it.
        internal static AudioDeviceDiagnostics ReadAudioDiagnostics(string endpointId)
        {
            return WithDiagnosticClient(endpointId, 0, (client, format) =>
            {
                long period, minimum, latency;
                uint frames;
                Check(client.GetDevicePeriod(out period, out minimum));
                Check(client.GetStreamLatency(out latency));
                Check(client.GetBufferSize(out frames));
                return new AudioDeviceDiagnostics(format, frames, latency, period, minimum);
            });
        }

        private static T WithDiagnosticClient<T>(string endpointId, long duration, Func<IAudioClient, WaveMixFormat, T> action)
        {
            AudioEndpoints.IDevice device = AudioEndpoints.Open(endpointId);
            try
            {
                Guid iid = typeof(IAudioClient).GUID;
                IntPtr clientPointer;
                CheckPointer(device.Activate(ref iid, 23, IntPtr.Zero, out clientPointer), clientPointer);
                IAudioClient client = TakeInterface<IAudioClient>(clientPointer);
                try
                {
                    IntPtr mix;
                    int result = client.GetMixFormat(out mix);
                    WaveMixFormat format;
                    try
                    {
                        Check(result);
                        if (mix == IntPtr.Zero) throw new InvalidOperationException("Windows returned an empty mix format.");
                        format = new WaveMixFormat(mix);
                        Check(client.Initialize(0, 0, duration, 0, mix, IntPtr.Zero));
                    }
                    finally { Marshal.FreeCoTaskMem(mix); }
                    return action(client, format);
                }
                finally { Marshal.ReleaseComObject(client); }
            }
            finally { Marshal.ReleaseComObject(device); }
        }

        // The worker owns all COM objects. Test stream is bounded/cancellable;
        // never change endpoint/session volume, default route, or APO settings.
        internal static void PlaySpeakerTest(string endpointId, SpeakerChannel channel, int frequencyHz, Func<bool> running)
        {
            WithDiagnosticClient(endpointId, 1000000, (client, format) =>
            {
                if (!running()) return false;
                byte[] tone = SpeakerTone.Build(format, channel, frequencyHz);
                if (!running()) return false;
                uint capacity;
                Check(client.GetBufferSize(out capacity));
                if (capacity == 0) throw new InvalidOperationException("Windows returned an empty audio buffer.");
                Guid iid = typeof(IAudioRenderClient).GUID;
                IntPtr pointer;
                CheckPointer(client.GetService(ref iid, out pointer), pointer);
                var render = TakeInterface<IAudioRenderClient>(pointer);
                try
                {
                    int frames = tone.Length / format.FrameBytes, written = 0;
                    // Pre-fill to avoid initial underrun. Only submit actual tone frames.
                    Action<uint> write = count =>
                    {
                        if (count == 0) return;
                        IntPtr data;
                        Check(render.GetBuffer(count, out data));
                        try { Marshal.Copy(tone, written * format.FrameBytes, data, checked((int)count * format.FrameBytes)); }
                        catch { render.ReleaseBuffer(count, 2); throw; } // silence if copying fails
                        Check(render.ReleaseBuffer(count, 0));
                        written += (int)count;
                    };
                    write(Math.Min(capacity, (uint)frames));
                    if (!running()) return false;
                    Check(client.Start());
                    try
                    {
                        var clock = Stopwatch.StartNew();
                        while (running() && clock.ElapsedMilliseconds < 3000)
                        {
                            uint padding;
                            Check(client.GetCurrentPadding(out padding));
                            if (padding > capacity) throw new InvalidOperationException("Invalid Windows render padding.");
                            if (written == frames && padding == 0) return true;
                            write(Math.Min(capacity - padding, (uint)(frames - written)));
                            Thread.Sleep(5);
                        }
                        if (running()) throw new TimeoutException("Speaker test timed out waiting for the output.");
                    }
                    finally { client.Stop(); }
                }
                finally { Marshal.ReleaseComObject(render); }
                return false;
            });
        }
    }
}

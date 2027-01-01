using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace SBAB
{
    internal sealed class WaveMixFormat
    {
        private static readonly Guid Pcm = new Guid("00000001-0000-0010-8000-00AA00389B71");
        private static readonly Guid IeeeFloat = new Guid("00000003-0000-0010-8000-00AA00389B71");
        internal readonly int Channels;
        internal readonly int SampleRate;
        internal readonly int FrameBytes;
        internal readonly uint ChannelMask;
        private readonly int sampleBytes, validBits;
        private readonly bool floating;
        internal int BitsPerSample { get { return sampleBytes * 8; } }
        internal string EncodingName { get { return floating ? "float" : "PCM"; } }

        [StructLayout(LayoutKind.Explicit)]
        private struct SampleBits
        {
            [FieldOffset(0)] internal float Single;
            [FieldOffset(0)] internal double Double;
            [FieldOffset(0)] internal ulong Raw;
        }

        // Diagnostic rendering only. Existing loopback/capture decoding is unchanged.
        internal void WriteSample(byte[] bytes, int frameOffset, int channel, float value)
        {
            value = float.IsNaN(value) || float.IsInfinity(value) ? 0 : Math.Max(-1f, Math.Min(1f, value));
            ulong bits;
            if (floating)
            {
                var sample = new SampleBits { Raw = 0 };
                if (sampleBytes == 4) sample.Single = value;
                else sample.Double = value;
                bits = sample.Raw;
            }
            else
            {
                // Extensible PCM stores valid bits left-aligned in the container.
                if (sampleBytes == 1)
                {
                    long midpoint = 1L << (validBits - 1);
                    bits = (ulong)((midpoint + (long)Math.Round((midpoint - 1) * (double)value)) << (8 - validBits));
                }
                else
                {
                    long maximum = (1L << (validBits - 1)) - 1;
                    bits = unchecked((ulong)((long)Math.Round(maximum * (double)value) << (sampleBytes * 8 - validBits)));
                }
            }
            int offset = frameOffset + channel * sampleBytes;
            for (int b = 0; b < sampleBytes; b++) bytes[offset + b] = (byte)(bits >> (b * 8));
        }

        internal WaveMixFormat(IntPtr format)
        {
            int tag = (ushort)Marshal.ReadInt16(format, 0);
            Channels = (ushort)Marshal.ReadInt16(format, 2);
            SampleRate = Marshal.ReadInt32(format, 4);
            FrameBytes = (ushort)Marshal.ReadInt16(format, 12);
            int sampleBits = (ushort)Marshal.ReadInt16(format, 14);
            sampleBytes = sampleBits / 8;
            int precision = tag == 0xFFFE && (ushort)Marshal.ReadInt16(format, 16) >= 22
                ? (ushort)Marshal.ReadInt16(format, 18) : sampleBits;
            validBits = precision >= 1 && precision <= sampleBits ? precision : sampleBits;
            ChannelMask = tag == 0xFFFE && (ushort)Marshal.ReadInt16(format, 16) >= 22
                ? unchecked((uint)Marshal.ReadInt32(format, 20)) : 0;
            Guid subtype = tag == 1 ? Pcm : tag == 3 ? IeeeFloat : Guid.Empty;
            if (tag == 0xFFFE && (ushort)Marshal.ReadInt16(format, 16) >= 22)
                subtype = (Guid)Marshal.PtrToStructure(IntPtr.Add(format, 24), typeof(Guid));
            floating = subtype == IeeeFloat;

            bool supportedBits = floating ? sampleBits == 32 || sampleBits == 64 :
                subtype == Pcm && (sampleBits == 8 || sampleBits == 16 || sampleBits == 24 || sampleBits == 32);
            if (!supportedBits || Channels < 1 || Channels > 32 || SampleRate < 8000 || SampleRate > 384000 ||
                FrameBytes != Channels * sampleBytes)
                throw new NotSupportedException("This output's mix format is unavailable for live monitoring.");
        }

        // Preserve the native integer rail for diagnostic clipping detection;
        // float conversion can round 32-bit PCM values up to full scale.
        internal double DiagnosticPositiveRail
        {
            get { return floating ? 1.0 : 1.0 - 1.0 / (1L << (validBits - 1)); }
        }

        internal double DiagnosticSample(byte[] bytes, int frameOffset, int channel)
        {
            int offset = frameOffset + channel * sampleBytes;
            if (floating && sampleBytes == 8) return BitConverter.ToDouble(bytes, offset);
            if (!floating && sampleBytes == 4) return BitConverter.ToInt32(bytes, offset) / 2147483648.0;
            return Sample(bytes, frameOffset, channel);
        }

        internal float Sample(byte[] bytes, int frameOffset, int channel)
        {
            int offset = frameOffset + channel * sampleBytes;
            if (floating)
                return sampleBytes == 4 ? BitConverter.ToSingle(bytes, offset) : (float)BitConverter.ToDouble(bytes, offset);
            switch (sampleBytes)
            {
                case 1: return (bytes[offset] - 128) / 128f;
                case 2: return BitConverter.ToInt16(bytes, offset) / 32768f;
                case 3:
                    int raw = bytes[offset] | (bytes[offset + 1] << 8) | (bytes[offset + 2] << 16);
                    return ((raw << 8) >> 8) / 8388608f;
                default: return BitConverter.ToInt32(bytes, offset) / 2147483648f;
            }
        }
    }

    internal sealed class PlaybackFrame
    {
        internal readonly float[] Spectrum;
        internal readonly float Peak;
        internal readonly string Status;

        internal PlaybackFrame(float[] spectrum, float peak, string status)
        {
            Spectrum = spectrum;
            Peak = peak;
            Status = status;
        }
    }

    internal static partial class LoopbackAudio
    {
        private const uint LoopbackFlag = 0x00020000;
        private const uint DiscontinuityFlag = 1;
        private const uint SilentFlag = 2;

        [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioClient
        {
            [PreserveSig] int Initialize(int shareMode, uint streamFlags, long duration, long periodicity, IntPtr format, IntPtr session);
            [PreserveSig] int GetBufferSize(out uint frames);
            [PreserveSig] int GetStreamLatency(out long latency);
            [PreserveSig] int GetCurrentPadding(out uint frames);
            [PreserveSig] int IsFormatSupported(int shareMode, IntPtr format, out IntPtr closestMatch);
            [PreserveSig] int GetMixFormat(out IntPtr format);
            [PreserveSig] int GetDevicePeriod(out long defaultPeriod, out long minimumPeriod);
            [PreserveSig] int Start();
            [PreserveSig] int Stop();
            [PreserveSig] int Reset();
            [PreserveSig] int SetEventHandle(IntPtr handle);
            [PreserveSig] int GetService(ref Guid iid, out IntPtr result);
        }

        [ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioCaptureClient
        {
            [PreserveSig] int GetBuffer(out IntPtr data, out uint frames, out uint flags, IntPtr devicePosition, IntPtr qpcPosition);
            [PreserveSig] int ReleaseBuffer(uint frames);
            [PreserveSig] int GetNextPacketSize(out uint frames);
        }

        internal static void Monitor(string endpointId, Func<bool> running, Action<PlaybackFrame> publish)
        {
            OpenCapture(endpointId, running, publish, null, null, null);
        }

        internal static void StreamPcm(string endpointId, Func<bool> running, Action<WaveMixFormat> ready, Action<WaveMixFormat, byte[], int, bool> packet, Action idle = null)
        {
            OpenCapture(endpointId, running, null, ready, packet, idle);
        }

        private static void OpenCapture(string endpointId, Func<bool> running, Action<PlaybackFrame> publish, Action<WaveMixFormat> ready, Action<WaveMixFormat, byte[], int, bool> packet, Action idle)
        {
            AudioEndpoints.IDevice device = AudioEndpoints.Open(endpointId);
            try
            {
                Guid iid = typeof(IAudioClient).GUID;
                IntPtr clientPointer;
                CheckPointer(device.Activate(ref iid, 23, IntPtr.Zero, out clientPointer), clientPointer);
                var client = TakeInterface<IAudioClient>(clientPointer);
                try { Capture(client, running, publish, ready, packet, idle); }
                finally { Marshal.ReleaseComObject(client); }
            }
            finally { Marshal.ReleaseComObject(device); }
        }

        private static void Capture(IAudioClient client, Func<bool> running, Action<PlaybackFrame> publish, Action<WaveMixFormat> ready, Action<WaveMixFormat, byte[], int, bool> packet, Action idle)
        {
            IntPtr mix;
            int result = client.GetMixFormat(out mix);
            WaveMixFormat format;
            try
            {
                Check(result);
                if (mix == IntPtr.Zero) throw new InvalidOperationException("Windows returned an empty mix format.");
                format = new WaveMixFormat(mix);
                Check(client.Initialize(0, LoopbackFlag, 1000000, 0, mix, IntPtr.Zero));
            }
            finally { Marshal.FreeCoTaskMem(mix); }

            Guid iid = typeof(IAudioCaptureClient).GUID;
            IntPtr capturePointer;
            CheckPointer(client.GetService(ref iid, out capturePointer), capturePointer);
            var capture = TakeInterface<IAudioCaptureClient>(capturePointer);
            try
            {
                if (!running()) return;
                Check(client.Start());
                try
                {
                    if (ready != null) ready(format);
                    ReadAudio(capture, format, running, publish, packet, idle);
                }
                finally { client.Stop(); }
            }
            finally { Marshal.ReleaseComObject(capture); }
        }

        private static void ReadAudio(IAudioCaptureClient capture, WaveMixFormat format, Func<bool> running, Action<PlaybackFrame> publish, Action<WaveMixFormat, byte[], int, bool> packet, Action idle)
        {
            var analyzer = publish == null ? null : new SpectrumAnalyzer(format.Channels, format.SampleRate);
            var buffer = new byte[0];
            var clock = Stopwatch.StartNew();
            long lastPacket = 0;
            long lastFrame = -60;
            bool hadPackets = false, received = false, empty = false;
            while (running())
            {
                uint size;
                Check(capture.GetNextPacketSize(out size));
                while (size > 0 && running())
                {
                    IntPtr data;
                    uint frames;
                    uint flags;
                    int result = capture.GetBuffer(out data, out frames, out flags, IntPtr.Zero, IntPtr.Zero);
                    Check(result);
                    if (frames == 0) break;
                    try
                    {
                        if (analyzer != null && (flags & DiscontinuityFlag) != 0) analyzer.Clear();
                        bool silent = (flags & SilentFlag) != 0;
                        if (!silent)
                        {
                            int count = checked((int)frames * format.FrameBytes);
                            if (buffer.Length < count) buffer = new byte[count];
                            Marshal.Copy(data, buffer, 0, count);
                        }
                        if (packet != null) packet(format, buffer, checked((int)frames), silent);
                        if (analyzer != null)
                        for (int frame = 0; frame < frames; frame++)
                        {
                            int offset = frame * format.FrameBytes;
                            for (int channel = 0; channel < format.Channels; channel++)
                                analyzer.SetSample(channel, silent ? 0 : format.Sample(buffer, offset, channel));
                            analyzer.Advance();
                        }
                    }
                    finally { Check(capture.ReleaseBuffer(frames)); }
                    lastPacket = clock.ElapsedMilliseconds;
                    hadPackets = true;
                    received = true;
                    Check(capture.GetNextPacketSize(out size));
                }

                long now = clock.ElapsedMilliseconds;
                if (analyzer != null && now - lastFrame >= 60)
                {
                    if (!hadPackets || now - lastPacket > 180)
                    {
                        if (!empty)
                        {
                            analyzer.Clear();
                            publish(new PlaybackFrame(null, SpectrumAnalyzer.PeakFloor, "No loopback packets"));
                            empty = true;
                        }
                        received = false;
                    }
                    else if (received)
                    {
                        float peak;
                        float[] spectrum = analyzer.Snapshot(out peak);
                        publish(new PlaybackFrame(spectrum, peak, peak > SpectrumAnalyzer.PeakFloor ? null : "Silent"));
                        received = false;
                        empty = false;
                    }
                    lastFrame = now;
                }
                if (idle != null && running()) idle();
                Thread.Sleep(packet == null ? 15 : 5);
            }
        }

        // COM failures should not leave a returned interface pointer alive.
        private static void CheckPointer(int result, IntPtr pointer)
        {
            if (result < 0)
            {
                if (pointer != IntPtr.Zero) Marshal.Release(pointer);
                Check(result);
            }
            if (pointer == IntPtr.Zero) throw new InvalidOperationException("Windows returned an empty audio interface.");
        }

        private static T TakeInterface<T>(IntPtr pointer) where T : class
        {
            if (pointer == IntPtr.Zero) throw new InvalidOperationException("Windows returned an empty audio interface.");
            try { return (T)Marshal.GetObjectForIUnknown(pointer); }
            finally { Marshal.Release(pointer); }
        }

        private static void Check(int result)
        {
            Marshal.ThrowExceptionForHR(result);
        }
    }

    internal sealed class PlaybackMonitor : IDisposable
    {
        private sealed class Request
        {
            internal readonly string Endpoint;
            internal readonly PhoneSpectrumTap Phone;
            internal volatile PlaybackFrame Frame = new PlaybackFrame(null, SpectrumAnalyzer.PeakFloor, "Opening monitor");

            internal Request(string endpoint, PhoneSpectrumTap phone) { Endpoint = endpoint; Phone = phone; }
        }

        private readonly object gate = new object();
        private volatile Request request;
        private volatile bool closed;
        private Thread worker;

        internal bool Select(string endpoint)
        {
            return SelectSource(endpoint, null);
        }

        internal bool SelectPhone(PhoneSpectrumTap phone)
        {
            return SelectSource(null, phone);
        }

        private bool SelectSource(string endpoint, PhoneSpectrumTap phone)
        {
            lock (gate)
            {
                if (closed) return false;
                Request previous = request;
                if (previous == null && endpoint == null && phone == null) return false;
                if (previous != null && ReferenceEquals(previous.Phone, phone) &&
                    string.Equals(previous.Endpoint, endpoint, StringComparison.OrdinalIgnoreCase)) return false;

                if (previous != null && previous.Phone != null) previous.Phone.SetEnabled(false);
                if (phone != null) phone.SetEnabled(true);
                request = endpoint == null && phone == null ? null : new Request(endpoint, phone);
                if (request != null && worker == null)
                {
                    try
                    {
                        worker = new Thread(Work) { IsBackground = true, Name = "SBAB playback monitor" };
                        worker.SetApartmentState(ApartmentState.MTA);
                        worker.Start();
                    }
                    catch (Exception error)
                    {
                        worker = null;
                        if (phone != null) phone.SetEnabled(false);
                        request.Frame = new PlaybackFrame(null, SpectrumAnalyzer.PeakFloor,
                            "Monitor could not start; toggle Live spectrum (" + error.GetType().Name + ")");
                    }
                }
                System.Threading.Monitor.PulseAll(gate);
                return true;
            }
        }

        internal PlaybackFrame Latest
        {
            get
            {
                Request current = request;
                return current == null ? null : current.Frame;
            }
        }

        private void Work()
        {
            while (!closed)
            {
                Request current;
                lock (gate)
                {
                    while (!closed && request == null) System.Threading.Monitor.Wait(gate);
                    if (closed) return;
                    current = request;
                }

                try
                {
                    current.Frame = new PlaybackFrame(null, SpectrumAnalyzer.PeakFloor, "Opening monitor");
                    Func<bool> running = () => !closed && request == current;
                    Action<PlaybackFrame> publish = frame => current.Frame = frame;
                    if (current.Phone != null) current.Phone.Analyze(running, publish);
                    else LoopbackAudio.Monitor(current.Endpoint, running, publish);
                }
                catch (Exception error)
                {
                    string message = error is NotSupportedException ? "Mix format unavailable" :
                        "Live monitor unavailable (" + error.HResult.ToString("X8") + ")";
                    current.Frame = new PlaybackFrame(null, SpectrumAnalyzer.PeakFloor, message);
                    for (int retry = 0; retry < 20 && !closed && request == current; retry++)
                        Thread.Sleep(100);
                }
            }
        }

        public void Dispose()
        {
            lock (gate)
            {
                closed = true;
                Request previous = request;
                request = null;
                if (previous != null && previous.Phone != null) previous.Phone.SetEnabled(false);
                System.Threading.Monitor.PulseAll(gate);
            }
        }
    }
}

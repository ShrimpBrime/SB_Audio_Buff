using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace SBAB
{
    internal sealed class PhoneNetwork
    {
        internal IPAddress Address, Mask;
        internal string Name;
        internal string AdapterId;
        internal bool Wifi;
        public override string ToString() { return Address + "  (" + Name + ")"; }

        internal static List<PhoneNetwork> List()
        {
            var result = new List<PhoneNetwork>();
            foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (adapter.OperationalStatus != OperationalStatus.Up ||
                    adapter.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                    adapter.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                foreach (var item in adapter.GetIPProperties().UnicastAddresses)
                {
                    if (item.Address.AddressFamily != AddressFamily.InterNetwork ||
                        item.IPv4Mask == null || !LocalAddress(item.Address)) continue;
                    result.Add(new PhoneNetwork { Address = item.Address, Mask = item.IPv4Mask,
                        Name = adapter.Name, AdapterId = adapter.Id, Wifi = adapter.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 });
                }
            }
            result.Sort((a, b) => b.Wifi.CompareTo(a.Wifi));
            return result;
        }

        private static bool LocalAddress(IPAddress ip)
        {
            byte[] b = ip.GetAddressBytes();
            return b.Length == 4 && (b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) ||
                (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254));
        }

        internal bool Allows(IPAddress peer)
        {
            if (!LocalAddress(peer)) return false;
            byte[] a = Address.GetAddressBytes(), b = peer.GetAddressBytes(), mask = Mask.GetAddressBytes();
            for (int i = 0; i < 4; i++)
                if ((a[i] & mask[i]) != (b[i] & mask[i])) return false;
            return true;
        }
    }

    // One DSP/PCM builder. Production fans out each completed immutable block; standalone tests use the original bounded queue.
    internal sealed class PhonePcmQueue
    {
        private readonly Queue<byte[]> blocks = new Queue<byte[]>();
        private byte[] building;
        private int offset;
        internal const int Capacity = 50; // 1 second of 20 ms blocks, only used during stalls
        private int peak;
        private readonly Func<PhoneTuning> tuning;
        private readonly Action<byte[]> publish;
        private PhoneStreamDsp dsp;
        private float blockMinGain = 1;
        private int peakReductionTenths;
        internal volatile int Rate;
        internal volatile string Fault;
        internal volatile bool Cancelled;
        internal long Dropped;

        internal PhonePcmQueue(Func<PhoneTuning> tuning, Action<byte[]> publish = null)
        {
            this.tuning = tuning;
            this.publish = publish;
        }

        internal void Configure(WaveMixFormat format)
        {
            if (format.SampleRate > 96000 || format.Channels > 2)
                throw new NotSupportedException("Set the Windows output to mono/stereo at 8–96 kHz (48 kHz recommended).");
            int blockFrames = Math.Max(1, format.SampleRate / 50);
            building = new byte[blockFrames * 4];
            dsp = new PhoneStreamDsp(format.SampleRate);
            dsp.SetTuning(tuning());
            Rate = format.SampleRate;
        }

        internal static short Quantize(float value)
        {
            if (float.IsNaN(value)) return 0;
            if (value >= 1f) return short.MaxValue;
            if (value <= -1f) return short.MinValue;
            return (short)Math.Min(short.MaxValue, Math.Round(value * 32768.0, MidpointRounding.AwayFromZero));
        }

        internal void Add(WaveMixFormat format, byte[] data, int frames, bool silent)
        {
            dsp.SetTuning(tuning());
            for (int i = 0; i < frames && !Cancelled; i++)
            {
                int frame = i * format.FrameBytes;
                float left = silent ? 0 : format.Sample(data, frame, 0);
                float right = silent ? 0 : format.Channels == 1 ? left : format.Sample(data, frame, 1);
                dsp.Process(ref left, ref right);
                if (dsp.LimiterGain < blockMinGain) blockMinGain = dsp.LimiterGain;
                short l = Quantize(left), r = Quantize(right);
                building[offset++] = (byte)l; building[offset++] = (byte)(l >> 8);
                building[offset++] = (byte)r; building[offset++] = (byte)(r >> 8);
                if (offset == building.Length)
                {
                    PublishReduction();
                    if (publish != null) publish(building);
                    else lock (blocks)
                    {
                        if (blocks.Count >= Capacity) { blocks.Dequeue(); Interlocked.Increment(ref Dropped); }
                        blocks.Enqueue(building);
                        if (blocks.Count > peak) peak = blocks.Count;
                    }
                    building = new byte[building.Length];
                    offset = 0;
                }
            }
        }

        private void PublishReduction()
        {
            if (blockMinGain < 1)
            {
                int reduction = (int)Math.Round(-200 * Math.Log10(Math.Max(1e-6, blockMinGain)));
                int prior;
                do
                {
                    prior = Interlocked.CompareExchange(ref peakReductionTenths, 0, 0);
                    if (reduction <= prior) break;
                } while (Interlocked.CompareExchange(ref peakReductionTenths, reduction, prior) != prior);
            }
            blockMinGain = 1;
        }

        // Highest gain reduction since the last dialog refresh (including short transients).
        internal double ReadPeakReductionDb()
        {
            return Interlocked.Exchange(ref peakReductionTenths, 0) / 10.0;
        }

        internal int Depth { get { lock (blocks) return blocks.Count; } }
        internal int Peak { get { lock (blocks) return peak; } }

        internal byte[] Take()
        {
            lock (blocks) return blocks.Count == 0 ? null : blocks.Dequeue();
        }
    }

    internal sealed class PhoneAudioServer : IDisposable
    {
        internal const int PreferredPort = 47851;
        private const int MaxClients = 24; // six streams plus bounded HTTP control/probe connections
        private static readonly NativeWorkerSlot CaptureSlot = new NativeWorkerSlot();
        private readonly PhoneNetwork network;
        private readonly string endpointId;
        private readonly string route;
        private readonly byte[] page;
        private readonly TcpListener listener;
        private readonly object sync = new object();
        private readonly HashSet<TcpClient> clients = new HashSet<TcpClient>();
        private volatile bool stopped;
        private volatile bool endpointAvailable = true;
        private readonly object sleepGate = new object();
        private readonly PhoneSleepDeadline sleepDeadline = new PhoneSleepDeadline();
        private Timer sleepTimer;
        private volatile string stopReason = "Stopped";
        private readonly object captureGate = new object();
        private volatile PhoneCaptureSession activeSession;
        private readonly PhoneKickHistory kicked = new PhoneKickHistory();
        internal readonly PhoneRemoteBroker Remote = new PhoneRemoteBroker();
        private volatile string state = "Waiting for phones";
        private long bytes, drops, stalls;
        private int lastPeak;
        private volatile PhoneTuning tuning;
        internal void SetTuning(PhoneTuning value)
        {
            if (!tuning.SameAs(value)) tuning = value;
        }
        internal string Url { get; private set; }
        internal string State
        {
            get
            {
                var session = activeSession;
                if (!stopped && endpointAvailable && session != null && session.Pcm.Fault == null &&
                    session.Pcm.Rate > 0 && session.Receivers.Count > 0)
                    return session.Receivers.Count + "/6 receivers · " + session.Pcm.Rate + " Hz stereo PCM";
                return state;
            }
        }
        internal long Bytes { get { return Interlocked.Read(ref bytes); } }
        internal long Drops { get { var session = activeSession; return session == null ? Interlocked.Read(ref drops) : session.Receivers.Drops; } }
        internal long WriteStalls { get { return Interlocked.Read(ref stalls); } }
        internal int QueueDepth { get { var session = activeSession; return session == null ? 0 : session.Receivers.Depth; } }
        internal int QueuePeak { get { var session = activeSession; return session == null ? lastPeak : session.Receivers.Peak; } }
        internal bool CaptureAvailable { get { return endpointAvailable; } }
        internal bool IsStopped { get { return stopped; } }
        internal string StopReason { get { return stopReason; } }

        internal void SetEndpointAvailable(bool available)
        {
            lock (captureGate)
            {
                if (stopped || endpointAvailable == available) return;
                endpointAvailable = available;
                var session = activeSession;
                var q = session == null ? null : session.Pcm;
                if (!available)
                {
                    if (q != null) q.Fault = "Playback output disconnected; reconnect the same device.";
                    if (session != null) session.Receivers.RevokeAll();
                    state = "Playback output disconnected · waiting for the same device";
                }
                else if (q == null || q.Fault != null)
                    state = "Playback output reconnected · tap Start listening on your phone";
            }
        }

        internal void SetSleepMinutes(int minutes)
        {
            lock (sleepGate)
            {
                if (stopped) return;
                sleepDeadline.Arm(minutes, Stopwatch.GetTimestamp(), Stopwatch.Frequency);
                if (!sleepDeadline.Armed)
                {
                    if (sleepTimer != null) sleepTimer.Change(Timeout.Infinite, Timeout.Infinite);
                    return;
                }
                if (sleepTimer == null) sleepTimer = new Timer(SleepElapsed, null, Timeout.Infinite, Timeout.Infinite);
                sleepTimer.Change(sleepDeadline.RemainingMilliseconds(Stopwatch.GetTimestamp(), Stopwatch.Frequency), Timeout.Infinite);
            }
        }

        internal int SleepRemainingSeconds
        {
            get
            {
                lock (sleepGate)
                    return sleepDeadline.Armed
                        ? (sleepDeadline.RemainingMilliseconds(Stopwatch.GetTimestamp(), Stopwatch.Frequency) + 999) / 1000 : 0;
            }
        }

        private void SleepElapsed(object ignored)
        {
            lock (sleepGate)
            {
                if (stopped || !sleepDeadline.Armed) return;
                int remaining = sleepDeadline.RemainingMilliseconds(Stopwatch.GetTimestamp(), Stopwatch.Frequency);
                if (remaining > 0)
                {
                    // A queued callback from an earlier setting cannot expire a rearmed timer.
                    sleepTimer.Change(remaining, Timeout.Infinite);
                    return;
                }
                Shutdown("Sleep timer ended · no audio shared");
            }
        }

        private PhoneReceiverSession PrimaryReceiver
        {
            get
            {
                var session = activeSession;
                if (stopped || !endpointAvailable || session == null || session.Pcm.Fault != null) return null;
                var receiver = session.Receivers.Primary;
                return receiver != null && receiver.Active && receiver.Ready ? receiver : null;
            }
        }

        internal PhoneReceiverSession[] ReceiverSnapshot()
        {
            var session = activeSession;
            return stopped || session == null ? new PhoneReceiverSession[0] : session.Receivers.Snapshot();
        }

        internal bool DisconnectReceiver(Guid id)
        {
            PhoneReceiverSession receiver = null;
            lock (captureGate)
            {
                var session = activeSession;
                if (stopped || session == null) return false;
                foreach (var candidate in session.Receivers.Snapshot())
                    if (candidate.Id == id) { receiver = candidate; break; }
                if (receiver == null) return false;
                kicked.Add(receiver.Intent);
                Leave(session, receiver);
            }
            // Socket closure outside capture/group locks unblocks a stalled write.
            receiver.CloseConnection();
            return true;
        }

        internal bool HasReceiver { get { return PrimaryReceiver != null; } }
        internal PhoneLatencyReport LatestLatency
        { get { var p = PrimaryReceiver; return p == null ? null : p.Latency.Latest; } }
        internal PhoneDiagnosticsTap ActiveDiagnostics
        { get { var p = PrimaryReceiver; return p == null ? null : p.Diagnostics; } }
        internal PhoneSpectrumTap ActiveSpectrum
        { get { var p = PrimaryReceiver; return p == null ? null : p.Spectrum; } }
        internal double ReadLimiterReductionDb()
        {
            var session = activeSession;
            return session == null ? 0 : session.Pcm.ReadPeakReductionDb();
        }

        private PhoneReceiverSession FindReceiver(PhoneHttpRequest request, IPAddress peer)
        {
            var session = activeSession;
            if (stopped || !endpointAvailable || session == null || session.Pcm.Fault != null) return null;
            return session.Receivers.Find(request.ReceiverToken(), peer);
        }

        private string ReceiverHeaders(PhoneReceiverSession receiver)
        {
            return "X-SBAB-Role: " + (receiver.CanControl ? "controller" : "listener") + "\r\n";
        }

        internal PhoneAudioServer(PhoneNetwork network, string endpointId, PhoneTuning initialTuning, int preferredPort = 0)
        {
            this.network = network;
            this.endpointId = endpointId;
            tuning = initialTuning ?? PhoneTuning.Raw;
            byte[] token = new byte[16];
            using (var rng = new RNGCryptoServiceProvider()) rng.GetBytes(token);
            route = "/" + BitConverter.ToString(token).Replace("-", "").ToLowerInvariant() + "/";
            using (var resource = typeof(PhoneAudioServer).Assembly.GetManifestResourceStream("SBAB.PhoneReceiver.html"))
            {
                if (resource == null) throw new IOException("Receiver resource missing; rebuild with Source\\Build.cmd.");
                using (var mem = new MemoryStream()) { resource.CopyTo(mem); page = mem.ToArray(); }
            }
            listener = new TcpListener(network.Address, preferredPort);
            try
            {
                listener.ExclusiveAddressUse = true;
                try { listener.Start(MaxClients); }
                catch (SocketException)
                {
                    if (preferredPort == 0) throw;
                    listener.Stop();
                    listener = new TcpListener(network.Address, 0);
                    listener.ExclusiveAddressUse = true;
                    listener.Start(MaxClients);
                }
                Url = "http://" + network.Address + ":" + ((IPEndPoint)listener.LocalEndpoint).Port + route;
                new Thread(Accept) { IsBackground = true, Name = "SBAB phone listener" }.Start();
            }
            catch
            {
                Shutdown("Could not start the phone listener.");
                throw;
            }
        }

        private void Accept()
        {
            try
            {
                while (!stopped)
                {
                    TcpClient client = listener.AcceptTcpClient();
                    bool accepted = false;
                    try
                    {
                        lock (sync)
                        {
                            var peer = client.Client.RemoteEndPoint as IPEndPoint;
                            if (!stopped && clients.Count < MaxClients && peer != null && network.Allows(peer.Address))
                            { clients.Add(client); accepted = true; }
                        }
                    }
                    catch (SocketException) { }
                    catch (ObjectDisposedException) { }
                    finally { if (!accepted) CloseClient(client); }
                    if (!accepted) continue;
                    try
                    {
                        var worker = new Thread(() => Handle(client)) { IsBackground = true, Name = "SBAB phone connection" };
                        worker.Start();
                    }
                    catch
                    {
                        lock (sync) clients.Remove(client);
                        CloseClient(client);
                        throw;
                    }
                }
            }
            catch (Exception error)
            {
                if (!stopped) Shutdown("Listener failed: " + error.Message);
            }
        }

        private static void WriteText(NetworkStream stream, string text)
        {
            byte[] data = Encoding.ASCII.GetBytes(text);
            stream.Write(data, 0, data.Length);
        }

        private const string Headers = "Connection: close\r\nCache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nX-Content-Type-Options: nosniff\r\nX-Frame-Options: DENY\r\n";
        private static void Send(NetworkStream stream, string status, string type, byte[] body, string extraHeaders = "")
        {
            WriteText(stream, "HTTP/1.1 " + status + "\r\n" + Headers + extraHeaders + "Content-Type: " + type +
                "\r\nContent-Length: " + body.Length + "\r\n\r\n");
            stream.Write(body, 0, body.Length);
        }

        private void Handle(TcpClient client)
        {
            try
            {
                client.NoDelay = true;
                client.SendBufferSize = 32768;
                client.ReceiveTimeout = 1500;
                client.SendTimeout = 3000;
                using (NetworkStream stream = client.GetStream())
                {
                    var clock = Stopwatch.StartNew();
                    var request = PhoneHttpRequest.Read(stream, clock);
                    if (stopped || request == null) return;
                    if (!request.ValidHost(new Uri(Url).Authority)) { Send(stream, "403 Forbidden", "text/plain", Encoding.ASCII.GetBytes("Invalid host")); return; }
                    string path = request.Path;
                    if (request.Method == "POST")
                    {
                        if (path == route + "remote") HandleRemote(stream, request, clock, ((IPEndPoint)client.Client.RemoteEndPoint).Address);
                        else Send(stream, "404 Not Found", "text/plain", Encoding.ASCII.GetBytes("Not found"));
                        return;
                    }
                    if (path == route.TrimEnd('/'))
                        WriteText(stream, "HTTP/1.1 302 Found\r\n" + Headers + "Location: " + route + "\r\nContent-Length: 0\r\n\r\n");
                    else if (path == route)
                        Send(stream, "200 OK", "text/html; charset=utf-8", page);
                    else if (path == route + "audio")
                    {
                        StreamAudio(stream, ((IPEndPoint)client.Client.RemoteEndPoint).Address, request.ListeningIntent(), () => CloseClient(client));
                    }
                    else if (path == route + "health")
                    {
                        var receiver = FindReceiver(request, ((IPEndPoint)client.Client.RemoteEndPoint).Address);
                        if (receiver == null)
                            Send(stream, "409 Conflict", "text/plain", Encoding.ASCII.GetBytes("Receiver not connected."));
                        else
                        {
                            string body = string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0}/{1}/{2}",
                                receiver.Depth * 20, receiver.Dropped, receiver.WriteStalls);
                            Send(stream, "200 OK", "text/plain", Encoding.ASCII.GetBytes(body), ReceiverHeaders(receiver));
                        }
                    }
                    else if (path == route + "clock")
                    {
                        // Read-only, receiver-token scoped monotonic clock sample.
                        var peer = ((IPEndPoint)client.Client.RemoteEndPoint).Address;
                        if (FindReceiver(request, peer) == null)
                            Send(stream, "409 Conflict", "text/plain", Encoding.ASCII.GetBytes("Start listening first."));
                        else
                            Send(stream, "200 OK", "text/plain", Encoding.ASCII.GetBytes(
                                PhoneBlockTimeline.NowMs.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)));
                    }
                    else if (path == route + "latency" || (path != null && path.StartsWith(route + "latency/report/", StringComparison.Ordinal)))
                    {
                        // Each receiver has its own token, queue and report. PC
                        // diagnostics read only the current primary receiver.
                        IPAddress peer = ((IPEndPoint)client.Client.RemoteEndPoint).Address;
                        var receiver = FindReceiver(request, peer);
                        int epoch;
                        if (receiver == null || !receiver.Latency.TryEpoch(peer, out epoch))
                            Send(stream, "409 Conflict", "text/plain", Encoding.ASCII.GetBytes("Start listening first."));
                        else if (path == route + "latency")
                            Send(stream, "200 OK", "text/plain", Encoding.ASCII.GetBytes(epoch.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                        else if (receiver.Latency.TryReport(peer, path.Substring((route + "latency/report/").Length), receiver.Depth * 20))
                            Send(stream, "200 OK", "text/plain", Encoding.ASCII.GetBytes("Recorded"));
                        else Send(stream, "400 Bad Request", "text/plain", Encoding.ASCII.GetBytes("Invalid or expired diagnostic result."));
                    }
                    else Send(stream, "404 Not Found", "text/plain", Encoding.ASCII.GetBytes("Not found"));
                }
            }
            catch (IOException) { }
            catch (SocketException) { }
            catch (ObjectDisposedException) { }
            catch (Exception error) { if (!stopped) state = "Connection error: " + error.Message; }
            finally { lock (sync) clients.Remove(client); CloseClient(client); }
        }

        private void HandleRemote(NetworkStream stream, PhoneHttpRequest request, Stopwatch clock, IPAddress peer)
        {
            // The accept loop already verified the same private subnet. The
            // random route, exact same origin, opt-in and fixed command parser
            // form additional boundaries. No CORS grant or GET mutations.
            int length;
            PhoneRemoteReply reply;
            var receiver = FindReceiver(request, peer);
            if (receiver == null)
                reply = new PhoneRemoteReply("403 Forbidden", "Start listening to join the receiver session.");
            else if (!receiver.CanControl)
                reply = new PhoneRemoteReply("403 Forbidden", "Listening only. The first connected receiver controls the PC.");
            else if (!Remote.Enabled) reply = PhoneRemoteReply.Forbidden();
            else if (!request.RemoteHeaders(new Uri(Url).Authority, out length))
                reply = new PhoneRemoteReply("403 Forbidden", "Invalid remote request.");
            else
            {
                var command = PhoneHttpRequest.ReadCommand(stream, length, clock);
                reply = command == null ? new PhoneRemoteReply("400 Bad Request", "Invalid audio command.")
                    : Remote.Submit(command, receiver);
            }
            try { Send(stream, reply.Status, reply.Type, Encoding.UTF8.GetBytes(reply.Body),
                receiver == null ? "" : ReceiverHeaders(receiver)); }
            finally
            {
                if (reply.StopAfterReply && receiver != null && receiver.CanControl && Remote.Enabled) Shutdown("Phone requested stop · no audio shared");
            }
        }

        private static void WriteChunk(NetworkStream stream, byte[] data, double? timestamp = null)
        {
            // One socket write per HTTP chunk, not separate tiny header/trailer writes.
            int prefix = timestamp.HasValue ? 8 : 0;
            byte[] header = Encoding.ASCII.GetBytes((data.Length + prefix).ToString("X", System.Globalization.CultureInfo.InvariantCulture) + "\r\n");
            byte[] wire = new byte[header.Length + prefix + data.Length + 2];
            Buffer.BlockCopy(header, 0, wire, 0, header.Length);
            if (timestamp.HasValue) Buffer.BlockCopy(BitConverter.GetBytes(timestamp.Value), 0, wire, header.Length, prefix);
            Buffer.BlockCopy(data, 0, wire, header.Length + prefix, data.Length);
            wire[wire.Length - 2] = 13;
            wire[wire.Length - 1] = 10;
            stream.Write(wire, 0, wire.Length);
        }

        private bool TryJoin(IPAddress peer, string intent, Action close, out PhoneCaptureSession session, out PhoneReceiverSession receiver,
            out string error, out string code)
        {
            lock (captureGate)
            {
                session = activeSession;
                receiver = null;
                error = null;
                code = "503 Service Unavailable";
                if (stopped || !endpointAvailable)
                { error = "Playback output unavailable. Reconnect it and tap Start listening."; return false; }

                if (kicked.Contains(intent))
                { code = "410 Gone"; error = "Disconnected by the PC. Tap Start listening to join again."; return false; }
                if (session != null)
                {
                    if (session.Receivers.HasIntent(intent))
                    { error = "Previous receiver is still closing. Retrying shortly."; return false; }
                    if (session.Pcm.Cancelled || session.Pcm.Fault != null)
                    { error = "Previous PC audio capture is still closing. Wait a moment and retry."; return false; }
                    receiver = session.Receivers.Join(peer, intent, close);
                    if (receiver != null) return true;
                    code = "409 Conflict";
                    error = "All six receiver slots are in use. Disconnect one and try again.";
                    return false;
                }

                var lease = CaptureSlot.TryAcquire();
                if (lease == null)
                { error = "Previous PC audio capture is still closing. Wait a moment, then tap Start listening."; return false; }
                try
                {
                    var created = new PhoneCaptureSession(endpointId, () => tuning);
                    receiver = created.Receivers.Join(peer, intent, close);
                    var pcm = created.Pcm;
                    Interlocked.Exchange(ref bytes, 0);
                    Interlocked.Exchange(ref drops, 0);
                    Interlocked.Exchange(ref stalls, 0);
                    lastPeak = 0;
                    activeSession = session = created;
                    state = "Opening shared Windows audio";
                    if (!endpointAvailable) pcm.Fault = "Playback output disconnected.";
                    var capture = new Thread(() =>
                    {
                        try
                        {
                            LoopbackAudio.StreamPcm(endpointId, () => !stopped && !pcm.Cancelled && pcm.Fault == null, created.Configure, pcm.Add, created.Receivers.PublishIdle);
                            if (!stopped && !pcm.Cancelled && pcm.Fault == null) pcm.Fault = "Windows audio capture ended.";
                        }
                        catch (Exception ex) { pcm.Fault = ex.Message; }
                        finally
                        {
                            try { if (pcm.Fault != null) created.Receivers.RevokeAll(); }
                            finally { lease.Dispose(); }
                        }
                    }) { IsBackground = true, Name = "SBAB shared phone WASAPI capture" };
                    capture.SetApartmentState(ApartmentState.MTA);
                    capture.Start();
                    return true;
                }
                catch (Exception ex)
                {
                    if (session != null && receiver != null) session.Receivers.Leave(receiver);
                    activeSession = session = null;
                    lease.Dispose();
                    error = "Could not open shared audio: " + ex.Message;
                    state = error;
                    return false;
                }
            }
        }

        private void Leave(PhoneCaptureSession session, PhoneReceiverSession receiver)
        {
            lock (captureGate)
            {
                session.Receivers.Leave(receiver);
                if (session != activeSession || session.Receivers.Count != 0) return;
                session.Pcm.Cancelled = true;
                Interlocked.Exchange(ref drops, session.Receivers.Drops);
                lastPeak = session.Receivers.Peak;
                activeSession = null;
                if (!stopped)
                    state = !endpointAvailable ? "Playback output disconnected · waiting for the same device" :
                        session.Pcm.Fault == null ? "Waiting for phones" : "Capture stopped: " + session.Pcm.Fault + " · retry";
                // The native lease is released only on the actual capture worker exit.
            }
        }

        private void StreamAudio(NetworkStream stream, IPAddress peer, string intent, Action close)
        {
            PhoneCaptureSession session;
            PhoneReceiverSession receiver;
            string error, code;
            if (!TryJoin(peer, intent, close, out session, out receiver, out error, out code))
            {
                Send(stream, code, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes(error));
                return;
            }
            var pcm = session.Pcm;
            try
            {
                var clock = Stopwatch.StartNew();
                while (!stopped && receiver.Active && pcm.Rate == 0 && pcm.Fault == null && clock.ElapsedMilliseconds < 5000) Thread.Sleep(10);
                if (stopped || !receiver.Active) return;
                if (pcm.Rate == 0 || pcm.Fault != null)
                {
                    if (pcm.Fault == null) pcm.Fault = "Timed out opening audio";
                    session.Receivers.RevokeAll();
                    state = "Capture unavailable: " + pcm.Fault;
                    Send(stream, "503 Service Unavailable", "text/plain; charset=utf-8", Encoding.UTF8.GetBytes(state));
                    return;
                }
                lock (captureGate)
                {
                    if (stopped || !receiver.Active || activeSession != session || pcm.Fault != null) return;
                    receiver.Open(pcm.Rate);
                }
                WriteText(stream, "HTTP/1.1 200 OK\r\n" + Headers + "X-SBAB-Receiver: " + receiver.Token +
                    "\r\n" + ReceiverHeaders(receiver) + "X-SBAB-Timing: 1\r\nContent-Type: application/octet-stream\r\nTransfer-Encoding: chunked\r\n\r\n");
                WriteChunk(stream, BitConverter.GetBytes(pcm.Rate));
                long lastWrite;
                while (!stopped && receiver.Active && !pcm.Cancelled && pcm.Fault == null)
                {
                    var timed = receiver.Take();
                    if (timed == null) { receiver.WaitForData(20); continue; }
                    byte[] block = timed.Pcm;
                    long writeStart = clock.ElapsedMilliseconds;
                    WriteChunk(stream, block, timed.TimeMs);
                    if (!receiver.Active) break;
                    lastWrite = clock.ElapsedMilliseconds;
                    receiver.Spectrum.Publish(block);
                    if (receiver.Diagnostics.Meter.Enabled) receiver.Diagnostics.Meter.ObservePhone(block);
                    bool stalled = lastWrite - writeStart >= 40;
                    if (stalled) Interlocked.Increment(ref stalls);
                    receiver.RecordWrite(block.Length, stalled);
                    Interlocked.Add(ref bytes, block.Length);
                }
                if (!stopped) WriteText(stream, "0\r\n\r\n");
            }
            finally { Leave(session, receiver); }
        }

        private static void CloseClient(TcpClient client)
        {
            try { client.Close(); } catch (SocketException) { } catch (ObjectDisposedException) { }
        }

        public void Dispose() { Shutdown("Stopped"); }

        private void Shutdown(string reason)
        {
            lock (sleepGate)
            {
                if (stopped) return;
                stopReason = reason;
                stopped = true;
                Remote.Close();
                sleepDeadline.Arm(0, 0, Stopwatch.Frequency);
                if (sleepTimer != null) { sleepTimer.Dispose(); sleepTimer = null; }
            }
            lock (captureGate)
            {
                var session = activeSession;
                if (session != null) { session.Pcm.Cancelled = true; session.Receivers.RevokeAll(); }
            }
            try { listener.Stop(); } catch (SocketException) { } catch (ObjectDisposedException) { }
            lock (sync)
            {
                foreach (TcpClient client in clients)
                {
                    CloseClient(client);
                }
                clients.Clear();
            }
            state = reason;
        }
    }
}

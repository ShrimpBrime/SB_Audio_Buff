using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;

namespace SBAB
{
    internal static class TestRemote
    {
        private static void Check(bool test, string message)
        { if (!test) throw new InvalidOperationException(message); }

        private static void Commands()
        {
            string[] valid = { "state", "playpause", "previous", "next", "volume 0", "volume 100",
                "mute 1", "mute 0", "preset b0", "preset cQmFzcw==", "bypass 1", "bypass 0",
                "effect 7 100", "effect 0 0", "sleep 0", "sleep 1", "sleep 15", "sleep 30",
                "sleep 60", "sleep 120", "stop" };
            string[] invalid = { "", "shell hello", "volume -1", "volume 101", "volume 20 30", "volume 1.5",
                "mute 2", "bypass true", "effect 8 0", "effect 0 101", "sleep 2", "sleep 121",
                "preset ../file", "preset b0\nstop", "preset b0&next", "stop now", "playpause ", " state",
                "volume +2", "volume 2147483648", new string('a', 513) };
            foreach (string item in valid) Check(PhoneRemoteCommand.Parse(item) != null, "Rejected: " + item);
            foreach (string item in invalid) Check(PhoneRemoteCommand.Parse(item) == null, "Accepted invalid command: " + item);
        }

        private const string Host = "192.168.1.5:50000";
        private static string Request(string method, string origin, string marker, string extra, string body, int length)
        {
            return method + " /token/remote HTTP/1.1\r\nHost: " + Host + "\r\nOrigin: " + origin +
                "\r\nX-SBAB-Remote: " + marker + "\r\nContent-Type: text/plain\r\nContent-Length: " +
                length + "\r\n" + extra + "\r\n" + body;
        }

        private static PhoneRemoteCommand ParseRequest(string raw)
        {
            using (var stream = new MemoryStream(Encoding.ASCII.GetBytes(raw)))
            {
                var clock = Stopwatch.StartNew();
                var request = PhoneHttpRequest.Read(stream, clock);
                int length;
                if (request == null || !request.RemoteHeaders(Host, out length)) return null;
                return PhoneHttpRequest.ReadCommand(stream, length, clock);
            }
        }

        private static void Headers()
        {
            string ok = Request("POST", "http://" + Host, "1", "", "volume 55", 9);
            Check(ParseRequest(ok).Value == 55, "Valid POST refused.");
            foreach (string raw in new[] {
                ok.Replace("POST ", "GET "), ok.Replace("POST ", "OPTIONS "),
                ok.Replace("Origin: http://" + Host, "Origin: http://other.local"),
                ok.Replace("Origin: http://" + Host, "Origin: null"),
                ok.Replace("Host: " + Host, "Host: other.local"),
                ok.Replace("X-SBAB-Remote: 1\r\n", ""),
                ok.Replace("X-SBAB-Remote: 1", "X-SBAB-Remote: 0"),
                ok.Replace("Content-Length: 9", "Content-Length: 999"),
                ok.Replace("Content-Length: 9", "Content-Length: 7"),
                ok.Replace("Content-Length: 9", "Content-Length: 10"),
                ok.Replace("Content-Length: 9", "Content-Length: 9\r\nContent-Length: 9"),
                ok.Replace("Content-Length: 9", "Content-Length: 9\r\nTransfer-Encoding: chunked"),
                ok.Replace("Content-Type: text/plain", "Content-Type: application/x-www-form-urlencoded"),
                ok.Replace("volume 55", "volume\n55"),
                ok.Replace("X-SBAB-Remote: 1", "X-SBAB-Remote: 1\r\n " + new string('x', 8200))
            }) Check(ParseRequest(raw) == null, "Invalid HTTP request accepted.");
        }

        private static PhoneRemoteBroker.Ticket WaitTicket(PhoneRemoteBroker broker)
        {
            var clock = Stopwatch.StartNew();
            PhoneRemoteBroker.Ticket ticket;
            do
            {
                ticket = broker.Take();
                if (ticket != null) return ticket;
                Thread.Sleep(10);
            } while (clock.ElapsedMilliseconds < 1000);
            throw new InvalidOperationException("Never received broker ticket.");
        }

        private static void Broker()
        {
            var broker = new PhoneRemoteBroker();
            var group = new PhoneReceiverGroup("test");
            var owner = group.Join(IPAddress.Loopback); owner.Open(48000);
            var command = PhoneRemoteCommand.Parse("volume 50");
            Check(!broker.Enabled && broker.Submit(command, owner).Status.StartsWith("403"), "Default remote permission not off.");
            broker.SetEnabled(true);
            PhoneRemoteReply result = null;
            var client = new Thread(() => result = broker.Submit(command, owner)) { IsBackground = true };
            client.Start();
            var ticket = WaitTicket(broker);
            Check(broker.IsCurrent(ticket) && broker.Take() == null, "Duplicate work.");
            Check(broker.Submit(command, owner).Status.StartsWith("429"), "Concurrent command not bounded.");
            broker.Complete(ticket, PhoneRemoteReply.Ok("Saved"));
            Check(client.Join(1000) && result.Body == "Saved", "Reply lost.");
            Thread.Sleep(230);
            client = new Thread(() => result = broker.Submit(command, owner)) { IsBackground = true };
            client.Start();
            ticket = WaitTicket(broker);
            broker.SetEnabled(false);
            Check(!broker.IsCurrent(ticket) && client.Join(1000) && result.Status.StartsWith("403"), "Revocation failed.");
            broker.Complete(ticket, PhoneRemoteReply.Ok("Old"));
            broker.SetEnabled(true);
            Thread.Sleep(230);
            client = new Thread(() => result = broker.Submit(command, owner)) { IsBackground = true };
            client.Start();
            Check(client.Join(3000) && result.Status.StartsWith("503") && broker.Take() == null,
                "Untaken timed-out command remained executable.");
            broker.Close();
            broker.SetEnabled(true);
            Check(!broker.Enabled && broker.Submit(command, owner).Status.StartsWith("403"), "Closed broker reopened.");
        }

        private static void Timeline()
        {
            var timeline = new PhoneBlockTimeline();
            timeline.Configure(48000, 1000);
            Check(Math.Abs(timeline.Real(1000) - 1000) < .001, "Initial host anchor");
            Check(Math.Abs(timeline.Real(1010) - 1020) < .001, "Burst has sample spacing");
            Check(Math.Abs(timeline.Real(1041) - 1040) < .001, "Jitter does not stamp packet arrival");
            double idle;
            Check(!timeline.TryIdle(1120, out idle), "No premature idle fill");
            Check(timeline.TryIdle(1142, out idle) && idle >= 1142, "Shared idle anchor");
            Check(!timeline.TryIdle(1143, out idle), "Silence not sent in bursts");
            Check(timeline.TryIdle(1162, out idle) && Math.Abs(idle - 1162) < .001, "Shared silence cadence");
            Check(timeline.Real(1172) >= 1181.99, "Resume monotonic after idle");
            Check(timeline.Real(1800) >= 1800, "Genuine capture gap re-anchors");
            timeline.Configure(44117, 2000);
            double a = timeline.Real(2000), b = timeline.Real(2020);
            Check(Math.Abs(b - a - (44117 / 50) * 1000.0 / 44117) < .001, "Actual block duration");
            var group = new PhoneReceiverGroup("clock-test"); group.Configure(48000);
            var one = group.Join(IPAddress.Loopback); var two = group.Join(IPAddress.Loopback);
            group.Publish(new byte[3840]);
            Check(object.ReferenceEquals(one.Take(), two.Take()), "Exactly the same timed packet per receiver");
            group.Leave(one); group.Leave(two);
        }

        private static void Fanout()
        {
            var group = new PhoneReceiverGroup("test");
            group.Configure(48000);
            var peer = IPAddress.Parse("192.168.1.2");
            var receivers = Enumerable.Range(0, 6).Select(i => group.Join(peer)).ToArray();
            foreach (var r in receivers) r.Open(48000);
            Check(group.Count == 6 && group.Join(peer) == null, "Receiver limit");
            Check(receivers.Select(r => r.Token).Distinct().Count() == 6, "Tokens must be unique");
            Check(receivers[0].CanControl && !receivers.Skip(1).Any(r => r.CanControl), "Exclusive controller");
            Check(group.Find(receivers[1].Token, peer) == receivers[1] &&
                group.Find(receivers[1].Token, IPAddress.Loopback) == null &&
                group.Find("wrong", peer) == null, "Receiver token and peer binding");
            var block = new byte[3840];
            for (int i = 0; i < PhonePcmQueue.Capacity + 4; i++)
            {
                group.Publish(block);
                Check(object.ReferenceEquals(receivers[0].Take().Pcm, block), "Shared PCM reference");
            }
            Check(receivers[0].Depth == 0 && receivers[1].Depth == PhonePcmQueue.Capacity &&
                group.Drops == 20 && group.Peak == PhonePcmQueue.Capacity, "Slow receiver isolation");
            Check(!object.ReferenceEquals(receivers[0].Latency, receivers[1].Latency), "Independent latency state");
            var broker = new PhoneRemoteBroker(); broker.SetEnabled(true);
            var command = PhoneRemoteCommand.Parse("stop");
            Check(broker.Submit(command, receivers[1]).Status.StartsWith("403") &&
                broker.Submit(command, null).Status.StartsWith("403"), "Listener cannot command PC");
            PhoneRemoteReply response = null;
            var thread = new Thread(() => response = broker.Submit(command, receivers[0])) { IsBackground = true };
            thread.Start();
            var ticket = WaitTicket(broker);
            group.Leave(receivers[0]);
            Check(!receivers[0].CanControl && group.Find(receivers[0].Token, peer) == null &&
                group.Primary == receivers[1] && receivers[1].CanControl, "Handoff and stale token invalidation");
            Check(!broker.IsCurrent(ticket), "Old controller ticket must be revoked");
            broker.Complete(ticket, PhoneRemoteReply.Ok("old"));
            Check(thread.Join(1000) && response.Status.StartsWith("403"), "Old ticket reply must be denied");
            Thread.Sleep(230);
            thread = new Thread(() => response = broker.Submit(command, receivers[1])) { IsBackground = true };
            thread.Start(); ticket = WaitTicket(broker);
            Check(broker.IsCurrent(ticket), "Promoted receiver authorized");
            group.RevokeAll();
            group.Leave(receivers[1]);
            Check(group.Primary == null && group.Join(peer) == null && !receivers.Any(r => r.CanControl) &&
                !broker.IsCurrent(ticket), "Revoked generation cannot promote");
            broker.Complete(ticket, PhoneRemoteReply.Ok("old"));
            Check(thread.Join(1000) && response.Status.StartsWith("403"), "Shutdown revokes outstanding work");
            string token = receivers[2].Token;
            var valid = new PhoneHttpRequest("GET", "/audio", new[] {"GET /audio HTTP/1.1", "X-SBAB-Receiver: " + token, ""});
            var duplicate = new PhoneHttpRequest("GET", "/audio", new[] {"GET /audio HTTP/1.1", "X-SBAB-Receiver: " + token, "x-sbab-receiver: " + token, ""});
            Check(valid.ReceiverToken() == token && duplicate.ReceiverToken() == null, "Token parse and duplicates");
            foreach (var r in receivers) group.Leave(r);
            broker.Close();
        }

        private static void State()
        {
            var preset = TuningPreset.CustomProfile("Quote \" <script> Ω", new EqSettings());
            var list = PhoneRemotePreset.List(new[] { preset });
            Check(list.Length == TuningPreset.BuiltIns.Length + 1 &&
                PhoneRemoteCommand.Parse("preset " + list.Last().Key) != null, "Custom preset key invalid.");
            var state = new PhoneRemoteState { EqTarget = "A\"B\\C\n", Presets = list, Reduction = 1.2,
                Master = new MixerSnapshot("id", "Default", new MixerGroup(45, true), null, 0, null) };
            string json = state.Reply().Body;
            Check(json.Contains("\\\"") && json.Contains("\\\\") && json.Contains("\\u000a") &&
                json.Contains("\"masterVolume\":45") && json.Contains("\"muted\":true") &&
                json.Contains("\"reduction\":1.2"), "Invalid JSON state escaping/readback.");
            Check(PhoneMediaKeys.NativeInputSize == (IntPtr.Size == 8 ? 40 : 28), "Windows INPUT ABI incorrect.");
        }

        private static void ReleasePolish()
        {
            var good = "GET /token/audio HTTP/1.1\r\nHost: " + Host + "\r\nX-SBAB-Intent: " + new string('a', 32) + "\r\n\r\n";
            using (var input = new MemoryStream(Encoding.ASCII.GetBytes(good)))
            {
                var request = PhoneHttpRequest.Read(input, Stopwatch.StartNew());
                Check(request.ValidHost(Host) && !request.ValidHost("other.local"), "Exact host");
                Check(request.ListeningIntent() == new string('a', 32), "Listening intent");
            }
            foreach (var raw in new[] { good.Replace("Host: " + Host + "\r\n", ""),
                good.Replace("Host: " + Host, "Host: " + Host + "\r\nhost: " + Host) })
                using (var input = new MemoryStream(Encoding.ASCII.GetBytes(raw)))
                    Check(!PhoneHttpRequest.Read(input, Stopwatch.StartNew()).ValidHost(Host), "Missing/duplicate host");
            var kicked = new PhoneKickHistory();
            var group = new PhoneReceiverGroup("test");
            var peer = IPAddress.Parse("192.168.1.2");
            int closed = 0;
            var a = group.Join(peer, new string('a', 32), () => closed++);
            var b = group.Join(peer, new string('b', 32));
            a.Open(48000); b.Open(48000);
            Check(a.Id != b.Id && group.Snapshot().Length == 2 && group.HasIntent(a.Intent), "Distinct same-IP sessions");
            for (int i = 0; i < PhonePcmQueue.Capacity + 1; i++) a.Enqueue(new PhoneTimedBlock(new byte[4], i * 20));
            a.RecordWrite(3840, true);
            Check(a.Dropped == 1 && b.Dropped == 0 && a.SentBytes == 3840 && a.WriteStalls == 1, "Independent statistics");
            kicked.Add(a.Intent); group.Leave(a); a.CloseConnection();
            Check(closed == 1 && kicked.Contains(a.Intent) && !group.HasIntent(a.Intent) && b.CanControl, "Kick and promote");
            for (int i = 0; i < PhoneKickHistory.Limit; i++) kicked.Add(i.ToString("x32"));
            Check(!kicked.Contains(a.Intent) && kicked.Contains((PhoneKickHistory.Limit - 1).ToString("x32")), "Bounded history");
            group.Leave(b);
            var adapter = Guid.NewGuid(); var profile = Guid.NewGuid();
            var network = new PhoneNetwork { AdapterId = adapter.ToString(), Address = peer, Mask = IPAddress.Parse("255.255.255.0") };
            var saved = PhoneSharingPreference.Parse(new[] { "SBAB PHONE AUTOSTART 1", "test-output", adapter.ToString(),
                peer.ToString(), network.Mask.ToString(), profile.ToString() });
            Check(saved != null && saved.Trusted(network, profile) && !saved.Trusted(network, Guid.Empty) &&
                !saved.Trusted(network, Guid.NewGuid()), "Require exact private profile");
            network.Address = IPAddress.Parse("192.168.1.3");
            Check(!saved.Trusted(network, profile), "Changed IP fails closed");
            Check(PhoneSharingPreference.Parse(new[] { "invalid" }) == null, "Malformed preference");
        }

        private static int Main()
        {
            try { Commands(); Headers(); Broker(); Timeline(); Fanout(); ReleasePolish(); State(); Console.WriteLine("PASS: remote allowlist, HTTP origin/headers/limits, opt-in/revoke/timeout, JSON, media ABI, six-receiver fanout, queue isolation, controller handoff, exact Host, bounded kick history and auto-start preferences."); return 0; }
            catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        }
    }
}

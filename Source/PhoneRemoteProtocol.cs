using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace SBAB
{
    // The same random listener path and private subnet checks protect this
    // fixed-purpose API. No arbitrary media key, file path, code or shell command.
    internal sealed class PhoneRemoteCommand
    {
        internal readonly string Kind, Key;
        internal readonly int Value, Amount;

        private PhoneRemoteCommand(string kind, int value = 0, int amount = 0, string key = null)
        { Kind = kind; Value = value; Amount = amount; Key = key; }

        private static bool Number(string text, int max, out int value)
        {
            return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value)
                && value >= 0 && value <= max;
        }

        internal static PhoneRemoteCommand Parse(string body)
        {
            if (string.IsNullOrEmpty(body) || body.Length > 512) return null;
            string[] p = body.Split(' ');
            if (p.Length == 1 && (p[0] == "state" || p[0] == "playpause" || p[0] == "previous" ||
                p[0] == "next" || p[0] == "stop")) return new PhoneRemoteCommand(p[0]);
            int n, amount;
            if (p.Length == 2)
            {
                if (p[0] == "volume" && Number(p[1], 100, out n))
                    return new PhoneRemoteCommand(p[0], n);
                if ((p[0] == "mute" || p[0] == "bypass") && Number(p[1], 1, out n))
                    return new PhoneRemoteCommand(p[0], n);
                if (p[0] == "sleep" && Number(p[1], 120, out n) &&
                    (n == 0 || n == 1 || n == 15 || n == 30 || n == 60 || n == 120))
                    return new PhoneRemoteCommand(p[0], n);
                if (p[0] == "preset" && p[1].Length >= 2 && p[1].Length <= 300)
                {
                    foreach (char ch in p[1])
                        if (!(ch >= 'A' && ch <= 'Z') && !(ch >= 'a' && ch <= 'z') &&
                            !(ch >= '0' && ch <= '9') && ch != '+' && ch != '/' && ch != '=')
                            return null;
                    return new PhoneRemoteCommand(p[0], key: p[1]);
                }
            }
            if (p.Length == 3 && p[0] == "effect" && Number(p[1], 7, out n) && Number(p[2], 100, out amount))
                return new PhoneRemoteCommand(p[0], n, amount);
            return null;
        }
    }

    internal sealed class PhoneRemoteReply
    {
        internal readonly string Status, Body, Type;
        internal readonly bool StopAfterReply;
        internal PhoneRemoteReply(string status, string body, string type = "text/plain; charset=utf-8", bool stop = false)
        { Status = status; Body = body; Type = type; StopAfterReply = stop; }
        internal static PhoneRemoteReply Ok(string message) { return new PhoneRemoteReply("200 OK", message); }
        internal static PhoneRemoteReply Unavailable(string message) { return new PhoneRemoteReply("409 Conflict", message); }
        internal static PhoneRemoteReply Forbidden()
        { return new PhoneRemoteReply("403 Forbidden", "Enable remote control on the PC Phone speaker card first."); }
    }

    // The listener workers may wait briefly for the existing 400 ms UI timer.
    // Only one request can be pending/executing. Disable/close invalidates it.
    // No Invoke from a network thread, no unbounded UI message backlog or handles.
    internal sealed class PhoneRemoteBroker
    {
        internal sealed class Ticket
        {
            internal readonly PhoneRemoteCommand Command;
            internal readonly long Deadline;
            internal readonly PhoneReceiverSession Owner;
            internal bool Authorized { get { return Owner != null && Owner.CanControl; } }
            internal bool Taken;
            internal PhoneRemoteReply Reply;
            internal Ticket(PhoneRemoteCommand command, long deadline, PhoneReceiverSession owner) { Command = command; Deadline = deadline; Owner = owner; }
        }

        private readonly object gate = new object();
        private bool enabled, closed;
        private Ticket pending;
        private long nextAllowed;
        internal bool Enabled { get { lock (gate) return enabled && !closed; } }

        internal void SetEnabled(bool value)
        {
            lock (gate)
            {
                if (closed) return;
                enabled = value;
                if (!enabled) CancelLocked();
            }
        }

        internal void Close()
        {
            lock (gate) { closed = true; enabled = false; CancelLocked(); }
        }

        private void CancelLocked()
        {
            if (pending != null) { pending.Reply = PhoneRemoteReply.Forbidden(); pending = null; }
            Monitor.PulseAll(gate);
        }

        internal PhoneRemoteReply Submit(PhoneRemoteCommand command, PhoneReceiverSession owner)
        {
            lock (gate)
            {
                if (!enabled || closed || (owner == null || !owner.CanControl)) return PhoneRemoteReply.Forbidden();
                if (pending != null && !pending.Authorized) CancelLocked();
                long now = Stopwatch.GetTimestamp();
                if (pending != null || now < nextAllowed)
                    return new PhoneRemoteReply("429 Too Many Requests", "Remote busy; try again.");
                nextAllowed = now + Stopwatch.Frequency / 5;
                var ticket = new Ticket(command, now + Stopwatch.Frequency * 2, owner);
                pending = ticket;
                while (ticket.Reply == null)
                {
                    long remaining = ticket.Deadline - Stopwatch.GetTimestamp();
                    if (remaining <= 0)
                    {
                        // Untaken work must never execute after the client times out.
                        if (!ticket.Taken && pending == ticket) pending = null;
                        return new PhoneRemoteReply("503 Service Unavailable",
                            ticket.Taken ? "PC response timed out; refresh state before retrying." : "PC busy; command not run.");
                    }
                    Monitor.Wait(gate, Math.Max(1, (int)(remaining * 1000 / Stopwatch.Frequency)));
                }
                return ticket.Reply;
            }
        }

        internal Ticket Take()
        {
            lock (gate)
            {
                if (!enabled || closed || pending == null) return null;
                if (!pending.Authorized) { CancelLocked(); return null; }
                if (pending.Taken) return null;
                if (Stopwatch.GetTimestamp() >= pending.Deadline)
                {
                    pending.Reply = new PhoneRemoteReply("503 Service Unavailable", "PC busy; command not run.");
                    pending = null;
                    Monitor.PulseAll(gate);
                    return null;
                }
                pending.Taken = true;
                return pending;
            }
        }

        internal bool IsCurrent(Ticket ticket)
        {
            lock (gate) return enabled && !closed && pending == ticket && ticket.Taken && ticket.Authorized;
        }

        internal void Complete(Ticket ticket, PhoneRemoteReply reply)
        {
            lock (gate)
            {
                if (pending != ticket) return;
                ticket.Reply = ticket.Authorized ? reply : PhoneRemoteReply.Forbidden();
                pending = null;
                Monitor.PulseAll(gate);
            }
        }
    }

    // Keep the original 8 KiB / five second header budget, with a small body
    // only for the exact POST endpoint. Browser custom header + exact Origin
    // and Host prevent ordinary cross-site form/image requests from mutating.
    internal sealed class PhoneHttpRequest
    {
        internal readonly string Method, Path;
        private readonly string[] lines;
        internal PhoneHttpRequest(string method, string path, string[] lines)
        { Method = method; Path = path; this.lines = lines; }

        internal static PhoneHttpRequest Read(Stream stream, Stopwatch clock)
        {
            var data = new List<byte>();
            while (data.Count < 8192 && clock.ElapsedMilliseconds < 5000)
            {
                int value = stream.ReadByte();
                if (value < 0) return null;
                data.Add((byte)value);
                int n = data.Count;
                if (n >= 4 && data[n - 4] == 13 && data[n - 3] == 10 && data[n - 2] == 13 && data[n - 1] == 10)
                {
                    string[] lines = Encoding.ASCII.GetString(data.ToArray()).Split(new[] { "\r\n" }, StringSplitOptions.None);
                    string[] p = lines[0].Split(' ');
                    return p.Length == 3 && (p[0] == "GET" || p[0] == "POST") &&
                        (p[2] == "HTTP/1.1" || p[2] == "HTTP/1.0")
                        ? new PhoneHttpRequest(p[0], p[1], lines) : null;
                }
            }
            return null;
        }

        internal string ReceiverToken() { return HexHeader("X-SBAB-Receiver"); }
        internal string ListeningIntent() { return HexHeader("X-SBAB-Intent"); }

        private string HexHeader(string name)
        {
            string token = null;
            for (int i = 1; i < lines.Length && lines[i].Length != 0; i++)
            {
                int colon = lines[i].IndexOf(':');
                if (colon <= 0 || !lines[i].Substring(0, colon).Equals(name, StringComparison.OrdinalIgnoreCase)) continue;
                if (token != null) return null;
                token = lines[i].Substring(colon + 1).Trim();
                if (token.Length != 32) return null;
                foreach (char ch in token) if (!(ch >= '0' && ch <= '9') && !(ch >= 'a' && ch <= 'f')) return null;
            }
            return token;
        }

        internal bool ValidHost(string expectedHost)
        {
            string host = null;
            for (int i = 1; i < lines.Length && lines[i].Length != 0; i++)
            {
                int colon = lines[i].IndexOf(':');
                if (colon <= 0 || char.IsWhiteSpace(lines[i][0])) return false;
                if (!lines[i].Substring(0, colon).Equals("Host", StringComparison.OrdinalIgnoreCase)) continue;
                if (host != null) return false;
                host = lines[i].Substring(colon + 1).Trim();
            }
            return host == expectedHost;
        }

        internal bool RemoteHeaders(string expectedHost, out int length)
        {
            length = 0;
            if (Method != "POST") return false;
            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 1; i < lines.Length && lines[i].Length != 0; i++)
            {
                int colon = lines[i].IndexOf(':');
                if (colon <= 0 || char.IsWhiteSpace(lines[i][0])) return false;
                string key = lines[i].Substring(0, colon);
                foreach (char ch in key) if (!(char.IsLetterOrDigit(ch) || ch == '-')) return false;
                if (headers.ContainsKey(key)) return false;
                headers.Add(key, lines[i].Substring(colon + 1).Trim());
            }
            string host, origin, marker, content, size;
            return !headers.ContainsKey("Transfer-Encoding") &&
                headers.TryGetValue("Host", out host) && host == expectedHost &&
                headers.TryGetValue("Origin", out origin) && origin == "http://" + expectedHost &&
                headers.TryGetValue("X-SBAB-Remote", out marker) && marker == "1" &&
                headers.TryGetValue("Content-Type", out content) &&
                (content.Equals("text/plain", StringComparison.OrdinalIgnoreCase) ||
                 content.Equals("text/plain;charset=UTF-8", StringComparison.OrdinalIgnoreCase) ||
                 content.Equals("text/plain; charset=UTF-8", StringComparison.OrdinalIgnoreCase)) &&
                headers.TryGetValue("Content-Length", out size) &&
                int.TryParse(size, NumberStyles.None, CultureInfo.InvariantCulture, out length) &&
                length > 0 && length <= 512;
        }

        internal static PhoneRemoteCommand ReadCommand(Stream stream, int length, Stopwatch clock)
        {
            if (length < 1 || length > 512) return null;
            var data = new byte[length];
            for (int i = 0; i < length; i++)
            {
                if (clock.ElapsedMilliseconds >= 5000) return null;
                int b = stream.ReadByte();
                if (b < 32 || b > 126) return null;
                data[i] = (byte)b;
            }
            return PhoneRemoteCommand.Parse(Encoding.ASCII.GetString(data));
        }
    }
}

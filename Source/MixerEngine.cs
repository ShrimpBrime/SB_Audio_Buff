using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace SBAB
{
    internal sealed class MixerEngine : IDisposable
    {
        private const int PollMillis = 750;
        private const int EditCoalesceMillis = 60;
        private static readonly NativeWorkerSlot MixerSlot = new NativeWorkerSlot();
        private static readonly NativeWorkerSlot NanoSlot = new NativeWorkerSlot();
        private static readonly NativeWorkerSlot RemoteSlot = new NativeWorkerSlot();
        private readonly object gate = new object();
        private readonly AutoResetEvent wake;
        private readonly IDisposable lease;
        private readonly Dictionary<string, MixerCommand> pending = new Dictionary<string, MixerCommand>(StringComparer.Ordinal);
        private readonly Thread worker;
        private readonly Func<MixerCommand[], long, Func<bool>, MixerSnapshot> read;
        private volatile bool closed;
        private volatile MixerSnapshot latest;
        private long number;

        internal MixerSnapshot Latest { get { return latest; } }

        internal MixerEngine() : this(new MixerNative().Read, MixerSlot) { }

        internal static MixerEngine CreateMasterOnly()
        {
            return new MixerEngine(new MixerNative().ReadMaster, NanoSlot);
        }

        internal static MixerEngine CreateRemoteMasterOnly(Func<bool> authorized)
        {
            var native = new MixerNative();
            return new MixerEngine((commands, through, running) =>
                native.ReadMaster(commands, through, () => running() && authorized()), RemoteSlot);
        }

        // Injectable fake for worker/coalescing tests; use a slot for native
        // workers, which may still be returning from COM after a window closes.
        internal MixerEngine(Func<MixerCommand[], long, Func<bool>, MixerSnapshot> read, NativeWorkerSlot slot = null)
        {
            if (read == null) throw new ArgumentNullException("read");
            this.read = read;
            lease = slot == null ? null : slot.TryAcquire();
            if (slot != null && lease == null)
                throw new InvalidOperationException("Previous mixer is still closing. Reopen this panel shortly.");
            try
            {
                wake = new AutoResetEvent(false);
                worker = new Thread(Work) { IsBackground = true, Name = "SBAB audio mixer" };
                worker.SetApartmentState(ApartmentState.MTA);
                worker.Start();
            }
            catch
            {
                if (wake != null) wake.Dispose();
                if (lease != null) lease.Dispose();
                throw;
            }
        }

        internal long Set(string endpoint, MixerGroup group, int? volume, bool? mute)
        {
            if (string.IsNullOrEmpty(endpoint) || group == null || volume.HasValue == mute.HasValue) return 0;
            lock (gate)
            {
                if (closed) return 0;
                var command = new MixerCommand(endpoint, group, volume, mute, ++number);
                // A fast slider drag doesn't build a backlog of intermediate values.
                pending[command.QueueKey] = command;
                wake.Set();
                return command.Number;
            }
        }

        internal void Refresh()
        {
            lock (gate) { if (!closed) wake.Set(); }
        }

        private void Work()
        {
            try
            {
                while (!closed)
                {
                    MixerCommand[] commands;
                    long through;
                    lock (gate)
                    {
                        if (closed) break;
                        commands = pending.Values.OrderBy(c => c.Number).ToArray();
                        pending.Clear();
                        through = number;
                    }

                    MixerSnapshot result;
                    try { result = read(commands, through, () => !closed); }
                    catch (Exception error)
                    {
                        // Audio service restart, device removal, COM failures: no stale controls.
                        result = new MixerSnapshot(null, null, null, null, through,
                            "Windows audio unavailable. Retrying… (" + error.GetType().Name + ")");
                    }
                    if (closed) break;
                    latest = result;
                    // User edits wake the worker quickly; coalesce a burst of drag events.
                    if (wake.WaitOne(PollMillis) && !closed) Thread.Sleep(EditCoalesceMillis);
                }
            }
            finally
            {
                try { lock (gate) { closed = true; pending.Clear(); wake.Dispose(); } }
                finally { if (lease != null) lease.Dispose(); }
            }
        }

        public void Dispose()
        {
            lock (gate)
            {
                if (closed) return;
                closed = true;
                pending.Clear();
                wake.Set();
            }
            // No wait on WinForms UI; the background worker releases its COM objects
            // on the same thread before exiting. A close never starts new monitoring.
        }
    }
}

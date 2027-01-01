using System;
using System.Threading;

namespace SBAB
{
    // A stopped UI may be waiting for a driver call to return on its MTA worker.
    // Keep at most one in-flight worker per native operation family, including
    // across closing/reopening windows. Never block the UI or abort a COM thread.
    internal sealed class NativeWorkerSlot
    {
        private int occupied;

        internal IDisposable TryAcquire()
        {
            // Allocate before claiming the slot so a failed allocation cannot strand it.
            var lease = new Lease(this);
            return Interlocked.CompareExchange(ref occupied, 1, 0) == 0 ? lease : null;
        }

        private sealed class Lease : IDisposable
        {
            private NativeWorkerSlot owner;
            internal Lease(NativeWorkerSlot owner) { this.owner = owner; }
            public void Dispose()
            {
                var slot = Interlocked.Exchange(ref owner, null);
                if (slot != null) Interlocked.Exchange(ref slot.occupied, 0);
            }
        }
    }
}

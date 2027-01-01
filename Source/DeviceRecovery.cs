using System;
using System.Collections.Generic;
using System.Linq;

namespace SBAB
{
    internal static class DeviceRecovery
    {
        // A missing endpoint is retained by ID until the exact device returns.
        // Never change Windows default routing or guess from a friendly name.
        internal static Endpoint Preserve(Endpoint previous, Guid savedId, IEnumerable<Endpoint> available)
        {
            Guid preferred = previous == null ? savedId : previous.Id;
            if (preferred == Guid.Empty) return null;
            var found = available.FirstOrDefault(e => e.Available && e.Id == preferred);
            if (found != null) return found;
            return new Endpoint
            {
                Id = preferred,
                EndpointId = previous == null ? null : previous.EndpointId,
                Name = previous == null ? "Saved endpoint (disconnected)" :
                    previous.Available ? previous.Name + " (disconnected)" : previous.Name,
                Available = false
            };
        }
    }
}

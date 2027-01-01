using System;
using System.Globalization;

namespace SBAB
{
    internal static class DiagnosticReport
    {
        internal static string[] Build(DateTimeOffset capturedAt, string deviceName, DateTimeOffset? readAt,
            string deviceDetails, string levelSource, bool measuring, bool observed,
            SignalLevelSnapshot levels, string phoneDetails, string phoneOutput)
        {
            var culture = CultureInfo.InvariantCulture;
            return new[]
            {
                "SB Audio Buff " + typeof(DiagnosticReport).Assembly.GetName().Version + " — Audio diagnostics",
                "Exported: " + capturedAt.ToString("O", culture),
                "",
                "WINDOWS AUDIO",
                "Selected output: " + (deviceName ?? "None"),
                "Device read: " + (readAt.HasValue ? readAt.Value.ToString("O", culture) : "Not run for this selection"),
                readAt.HasValue ? deviceDetails : "No device/latency reading.",
                "",
                "SIGNAL MONITOR",
                "Source: " + (levelSource ?? "None"),
                "State: " + (measuring ? "Monitoring" : "Stopped") + (observed ? "" : " · no samples measured since reset"),
                "Current interval: " + (measuring && levels != null && levels.HasSamples ? SignalLevelSnapshot.Db(levels.Peak, culture) : "Unavailable"),
                "Held peak: " + (observed && levels != null ? SignalLevelSnapshot.Db(levels.Hold, culture) : "Unavailable"),
                "Full-scale / possible clipping samples: " + (observed && levels != null ? levels.FullScaleSamples.ToString(culture) : "Unavailable"),
                "Digital sample peaks, not acoustic level or true-peak clipping.",
                "",
                "PHONE SPEAKER",
                "Capture output: " + (phoneOutput ?? "No active receiver"),
                phoneDetails ?? "No fresh phone latency result.",
                "",
                "Windows latency values are reported by the audio stack. Phone delay is estimated, not acoustic.",
                "No audio samples or phone connection URL, token or network address are exported. Output display names may identify devices."
            };
        }
    }
}

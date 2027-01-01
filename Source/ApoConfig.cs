using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace SBAB
{
    internal enum SpaceMode { Off, Echo, Hallway, Amphitheater, ConcertHall, StudioRoom, Cathedral, StereoWidth }

    internal static class SpaceEffects
    {
        internal const string PluginFile = "SBABSpace.dll";
        internal const string ExpandedPluginFile = "SBABSpace19.dll";
        internal static readonly string[] Names = { "Off", "Echo", "Hallway", "Amphitheater",
            "Concert Hall", "Studio Room", "Cathedral", "Stereo Width" };
        internal static bool IsExpanded(SpaceMode mode) { return (int)mode >= (int)SpaceMode.ConcertHall; }
        internal static string PluginForMode(SpaceMode mode) { return IsExpanded(mode) ? ExpandedPluginFile : PluginFile; }
        internal static string Name(SpaceMode mode) { return Names[(int)mode]; }
        internal const int DefaultAmount = 25;
    }

    internal static class StereoChannels
    {
        internal static int LeftPercent(int balance) { return 100 - Math.Max(0, Math.Min(100, balance)); }
        internal static int RightPercent(int balance) { return 100 + Math.Min(0, Math.Max(-100, balance)); }

        internal static void Append(StringBuilder output, int balance, bool mono)
        {
            if (!mono && balance == 0) return;
            // Only operate on a stereo post-mix stage. Avoid altering surround/mono layouts.
            output.Append("If: inputChannelCount == 2 && outputChannelCount == 2\r\n");
            // A single Copy command uses original inputs for both destinations.
            // Equal weighting preserves unity peak for identical stereo signals.
            if (mono) output.Append("Copy: L=0.5*L+0.5*R R=0.5*L+0.5*R\r\n");
            if (balance > 0)
                output.AppendFormat(CultureInfo.InvariantCulture, "Copy: L={0:0.00}*L\r\n", LeftPercent(balance) / 100.0);
            else if (balance < 0)
                output.AppendFormat(CultureInfo.InvariantCulture, "Copy: R={0:0.00}*R\r\n", RightPercent(balance) / 100.0);
            output.Append("EndIf:\r\n");
        }
    }

    internal sealed class EqSettings
    {
        internal static readonly int[] LegacyFrequencies = { 31, 63, 125, 250, 500, 1000, 2000, 4000, 8000, 16000 };
        public static readonly int[] Frequencies = { 31, 63, 90, 125, 180, 250, 500, 750, 1000, 2000, 3000, 4000, 8000, 12000, 16000 };
        public Guid Device;
        public bool Bypass = true;
        public int Trim;
        public int[] Bands = new int[Frequencies.Length];
        public static readonly string[] ToneNames = { "Bass", "Warmth", "Vocal Clarity", "Treble" };
        public static readonly string[] ToneDescriptions = {
            "Weight below 180 Hz",
            "Body around 250–500 Hz",
            "Presence around 2–4 kHz",
            "Brightness above 6 kHz"
        };
        private static readonly int[][] ToneWeights = {
            new[] {100,100,95,80,45,18,0,0,0,0,0,0,0,0,0},
            new[] {0,0,0,12,50,90,100,52,17,0,0,0,0,0,0},
            new[] {0,0,0,0,0,0,0,0,12,78,100,80,18,0,0},
            new[] {0,0,0,0,0,0,0,0,0,0,0,15,70,95,100}
        };
        public int[] Tones = new int[ToneNames.Length];
        public int SignalCheck;
        public bool Limiter;
        public int LimiterRevision = 1;
        public SpaceMode Space;
        public int SpaceAmount = SpaceEffects.DefaultAmount;
        // Negative favors left, positive favors right; no channel gain exceeds unity.
        public int Balance;
        public bool Mono;

        // A saved snapshot must not share mutable band arrays or diagnostic
        // flags with a caller preparing the next write.
        internal EqSettings Copy()
        {
            var copy = (EqSettings)MemberwiseClone();
            copy.Bands = (int[])Bands.Clone();
            copy.Tones = (int[])Tones.Clone();
            return copy;
        }

        internal bool HasChannelSettings { get { return Balance != 0 || Mono; } }

        internal bool HasSpaceSettings { get { return Space != SpaceMode.Off || SpaceAmount != SpaceEffects.DefaultAmount; } }

        public int[] EffectiveBands
        {
            get
            {
                return Bands.Select((baseGain, band) =>
                {
                    int toneOffset = Tones.Select((tone, index) => tone * ToneWeights[index][band]).Sum();
                    int gain = baseGain + (int)Math.Round(toneOffset / 100.0, MidpointRounding.AwayFromZero);
                    return Math.Max(-18, Math.Min(18, gain));
                }).ToArray();
            }
        }

        public int Preamp
        {
            get { return Trim - Math.Max(0, EffectiveBands.Max()); }
        }

        internal static int[] ExpandLegacyCurve(int[] gains)
        {
            return Frequencies.Select(hz =>
            {
                int index = Array.BinarySearch(LegacyFrequencies, hz);
                if (index >= 0)
                    return gains[index];

                int upper = ~index;
                int lower = upper - 1;
                double fraction = Math.Log((double)hz / LegacyFrequencies[lower])
                    / Math.Log((double)LegacyFrequencies[upper] / LegacyFrequencies[lower]);
                double gain = gains[lower] + fraction * (gains[upper] - gains[lower]);
                return (int)Math.Round(gain, MidpointRounding.AwayFromZero);
            }).ToArray();
        }
    }

    internal sealed class ApoConfig
    {
        private const string MarkerRoot = "# SBAB preview v";
        private static readonly string[] Markers = {
            "\r\n\r\n" + MarkerRoot + "1 ",
            "\r\n\r\n" + MarkerRoot + "2 ",
            "\r\n\r\n" + MarkerRoot + "3 ",
            "\r\n\r\n" + MarkerRoot + "4 ",
            "\r\n\r\n" + MarkerRoot + "5 ",
            "\r\n\r\n" + MarkerRoot + "6 ",
            "\r\n\r\n" + MarkerRoot + "7 "
        };
        private readonly byte[] original;
        private readonly byte[] file;

        public EqSettings Settings { get; private set; }

        private ApoConfig(byte[] file, byte[] original, EqSettings settings)
        {
            this.file = file;
            this.original = original;
            Settings = settings == null ? null : settings.Copy();
        }

        public static ApoConfig Read(string path)
        {
            byte[] bytes = File.ReadAllBytes(path);
            if (bytes.Contains((byte)0))
                throw new IOException("The config uses an unsupported text encoding. Save it as UTF-8 using Equalizer APO's editor.");
            string contents = Encoding.UTF8.GetString(bytes);

            int version = Markers.Length;
            int start = -1;
            for (; version > 0; version--)
            {
                start = contents.LastIndexOf(Markers[version - 1], StringComparison.Ordinal);
                if (start >= 0) break;
            }
            if (start < 0)
            {
                if (contents.Contains(MarkerRoot))
                    throw new IOException("The SBAB block was edited. Remove that block in Equalizer APO's editor before continuing.");
                return new ApoConfig(bytes, bytes, null);
            }

            string marker = Markers[version - 1];
            string block = contents.Substring(start);
            int lineEnd = block.IndexOf("\r\n", marker.Length, StringComparison.Ordinal);
            if (lineEnd < 0)
                throw new IOException("The SBAB block is incomplete.");
            string[] state = block.Substring(marker.Length, lineEnd - marker.Length).Split(' ');
            int[] frequencies = version == 1 ? EqSettings.LegacyFrequencies : EqSettings.Frequencies;
            Guid device;
            int bypass;
            int trim;
            int toneStart = frequencies.Length + 3;
            int expectedLength = version >= 3 ? toneStart + EqSettings.ToneNames.Length + 1 : toneStart;
            if (version >= 4) expectedLength++;
            int limiterIndex = expectedLength - 1;
            if (version >= 6) expectedLength += 3;
            if (version >= 7) expectedLength += 2;
            if (state.Length != expectedLength || !Guid.TryParseExact(state[0], "B", out device) ||
                !TryInt(state[1], 0, 1, out bypass) || !TryInt(state[2], -18, 0, out trim))
                throw new IOException("The SBAB block contains invalid settings.");
            var settings = new EqSettings { Device = device, Bypass = bypass == 1, Trim = trim, Bands = new int[frequencies.Length] };
            for (int index = 0; index < settings.Bands.Length; index++)
            {
                if (!TryInt(state[index + 3], -12, 12, out settings.Bands[index]))
                    throw new IOException("The SBAB block contains an invalid EQ gain.");
            }
            if (version >= 3)
            {
                for (int index = 0; index < settings.Tones.Length; index++)
                {
                    if (!TryInt(state[toneStart + index], -6, 6, out settings.Tones[index]))
                        throw new IOException("The SBAB block contains an invalid tone gain.");
                }
                if (!TryInt(state[toneStart + settings.Tones.Length], 0, version >= 5 ? 3 : 2, out settings.SignalCheck))
                    throw new IOException("The SBAB block contains an invalid signal check setting.");
            }
            if (version >= 4)
            {
                int limiter;
                if (!TryInt(state[limiterIndex], 0, 1, out limiter))
                    throw new IOException("The SBAB block contains an invalid limiter setting.");
                settings.Limiter = limiter == 1;
                settings.LimiterRevision = version >= 5 ? 2 : 1;
            }
            if (version >= 6)
            {
                int space;
                if (!TryInt(state[limiterIndex + 1], 0, (int)SpaceMode.StereoWidth, out space) ||
                    !TryInt(state[limiterIndex + 2], 0, 100, out settings.SpaceAmount) ||
                    !TryInt(state[limiterIndex + 3], 1, 2, out settings.LimiterRevision))
                    throw new IOException("The SBAB block contains invalid effect settings.");
                settings.Space = (SpaceMode)space;
            }
            if (version >= 7)
            {
                int mono;
                if (!TryInt(state[limiterIndex + 4], -100, 100, out settings.Balance) ||
                    !TryInt(state[limiterIndex + 5], 0, 1, out mono))
                    throw new IOException("The SBAB block contains invalid stereo channel settings.");
                settings.Mono = mono == 1;
            }
            byte[] suffix = Encoding.ASCII.GetBytes(Format(settings, version, frequencies));
            int prefixSize = bytes.Length - suffix.Length;
            if (prefixSize < 0 || !bytes.Skip(prefixSize).SequenceEqual(suffix) || contents.Substring(0, start).Contains(MarkerRoot))
                throw new IOException("The SBAB block was edited or moved. Remove it in Equalizer APO's editor before continuing.");

            if (version == 1)
                settings.Bands = EqSettings.ExpandLegacyCurve(settings.Bands);
            return new ApoConfig(bytes, bytes.Take(prefixSize).ToArray(), settings);
        }

        internal static bool TryInt(string value, int lower, int upper, out int parsed)
        {
            return int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out parsed)
                && parsed >= lower && parsed <= upper;
        }

        private static string Format(EqSettings settings, int version, int[] frequencies)
        {
            string guid = settings.Device.ToString("B").ToUpperInvariant();
            string gains = string.Join(" ", settings.Bands.Select(gain => gain.ToString(CultureInfo.InvariantCulture)));
            if (version >= 3)
                gains += " " + string.Join(" ", settings.Tones.Select(gain => gain.ToString(CultureInfo.InvariantCulture)))
                    + " " + settings.SignalCheck.ToString(CultureInfo.InvariantCulture);
            if (version >= 4) gains += settings.Limiter ? " 1" : " 0";
            if (version >= 6)
                gains += string.Format(CultureInfo.InvariantCulture, " {0} {1} {2}",
                    (int)settings.Space, settings.SpaceAmount, settings.LimiterRevision);
            if (version >= 7)
                gains += string.Format(CultureInfo.InvariantCulture, " {0} {1}", settings.Balance, settings.Mono ? 1 : 0);
            var output = new StringBuilder();
            output.AppendFormat(CultureInfo.InvariantCulture, "{0}{1} {2} {3} {4}\r\n", Markers[version - 1], guid,
                settings.Bypass ? 1 : 0, settings.Trim, gains);
            if (!settings.Bypass || settings.SignalCheck > 0)
            {
                output.AppendFormat(CultureInfo.InvariantCulture, "Device: {0}\r\nStage: post-mix\r\nChannel: all\r\n", guid);
                int[] effective = version >= 3 ? settings.EffectiveBands : settings.Bands;
                int preamp = settings.SignalCheck > 0
                    ? (settings.SignalCheck == 1 ? -12 : 0)
                    : settings.Trim - Math.Max(0, effective.Max());
                if (preamp != 0)
                    output.AppendFormat(CultureInfo.InvariantCulture, "Preamp: {0} dB\r\n", preamp);
                if (settings.SignalCheck == 0 && effective.Any(gain => gain != 0))
                {
                    string[] points = frequencies.Zip(effective, (frequency, gain) =>
                        string.Format(CultureInfo.InvariantCulture, "{0} {1}", frequency, gain)).ToArray();
                    output.Append("GraphicEQ: ").Append(string.Join("; ", points)).Append("\r\n");
                }
                if (version >= 6 && settings.SignalCheck == 0 && settings.Space != SpaceMode.Off && settings.SpaceAmount > 0)
                    output.Append("VSTPlugin: Library ").Append(SpaceEffects.PluginForMode(settings.Space)).Append(" ChunkData ")
                        .Append(Convert.ToBase64String(new[] { (byte)settings.Space, (byte)settings.SpaceAmount })).Append("\r\n");

                if (version >= 7 && settings.SignalCheck == 0)
                    StereoChannels.Append(output, settings.Balance, settings.Mono);

                bool test = settings.SignalCheck == 3;
                if (version >= 4 && (test || (settings.Limiter && settings.SignalCheck == 0)))
                {
                    byte[] chunk = settings.Device.ToByteArray();
                    bool updatedLimiter = version == 5 || (version >= 6 && (test || settings.LimiterRevision >= 2));
                    if (updatedLimiter)
                        chunk = chunk.Concat(new[] { (byte)(test ? 24 : 1) }).ToArray();
                    output.Append("VSTPlugin: Library ")
                        .Append(updatedLimiter ? LimiterTelemetry.UpdatedPluginFile : LimiterTelemetry.PluginFile)
                        .Append(" ChunkData ").Append(Convert.ToBase64String(chunk)).Append("\r\n");
                }
            }
            return output.Append("# End SBAB preview\r\n").ToString();
        }

        public ApoConfig Write(string path, EqSettings settings)
        {
            byte[] payload = settings == null ? original :
                original.Concat(Encoding.ASCII.GetBytes(Format(settings, settings.HasChannelSettings ? 7 : settings.HasSpaceSettings ? 6 : settings.SignalCheck == 3 ? 5 :
                    settings.Limiter ? (settings.LimiterRevision >= 2 ? 5 : 4) : 3, EqSettings.Frequencies))).ToArray();
            if (file.SequenceEqual(payload))
            {
                CheckForOtherEdits(path);
                return this;
            }

            string directory = Path.GetDirectoryName(Path.GetFullPath(path));
            string parent = Path.GetDirectoryName(directory);
            string name = "SBAB-" + Guid.NewGuid().ToString("N") + ".tmp";
            string temp = Path.Combine(parent ?? directory, name);
            FileStream stream;
            try { stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None); }
            catch (UnauthorizedAccessException)
            {
                if (parent == null) throw;
                temp = Path.Combine(directory, name);
                stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            }
            try
            {
                using (stream)
                {
                    stream.Write(payload, 0, payload.Length);
                    stream.Flush(true);
                }
                Replace(path, temp);
                return new ApoConfig(payload, original, settings);
            }
            finally
            {
                if (File.Exists(temp))
                    File.Delete(temp);
            }
        }

        private void Replace(string path, string temp)
        {
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    CheckForOtherEdits(path);
                    File.Replace(temp, path, null);
                    return;
                }
                catch (IOException error)
                {
                    if (error.HResult != unchecked((int)0x80070020) || attempt >= 3) throw;
                    // The audio engine keeps a short-lived read handle while reloading.
                    Thread.Sleep(20);
                }
            }
        }

        private void CheckForOtherEdits(string path)
        {
            if (!File.ReadAllBytes(path).SequenceEqual(file))
                throw new IOException("Another program edited the config. Close and reopen SBAB before applying changes.");
        }
    }
}

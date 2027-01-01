using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace SBAB
{
    internal sealed class OutputTuning
    {
        internal readonly string Name;
        internal readonly EqSettings Settings;

        internal OutputTuning(string name, EqSettings settings)
        {
            Name = name;
            Settings = settings;
        }

        internal static bool SameCurve(EqSettings first, EqSettings second)
        {
            return first.Trim == second.Trim && first.Bands.SequenceEqual(second.Bands) && first.Tones.SequenceEqual(second.Tones);
        }
    }

    internal sealed class OutputTunings
    {
        private const string LegacyHeader = "SBAB output tunings v1";
        private const string Header = "SBAB output tunings v2";
        private const string EffectsHeader = "SBAB output tunings v3";
        private const string ChannelsHeader = "SBAB output tunings v4";
        private readonly string path;

        internal OutputTunings(string path) { this.path = path; }

        internal Dictionary<Guid, OutputTuning> Read()
        {
            var tunings = new Dictionary<Guid, OutputTuning>();
            if (!File.Exists(path)) return tunings;

            string[] rows = File.ReadAllLines(path, Encoding.UTF8);
            if (rows.Length == 0 || (rows[0] != Header && rows[0] != LegacyHeader && rows[0] != EffectsHeader && rows[0] != ChannelsHeader))
                throw new IOException("The remembered outputs file has an unknown format.");
            bool hasChannels = rows[0] == ChannelsHeader;
            bool hasEffects = hasChannels || rows[0] == EffectsHeader;
            bool hasLimiter = hasEffects || rows[0] == Header;

            foreach (string row in rows.Skip(1))
            {
                var parts = row.Split('\t');
                Guid device;
                int bypass;
                int trim;
                int limiter = 0;
                int space = 0;
                int amount = SpaceEffects.DefaultAmount;
                int balance = 0, mono = 0;
                if (parts.Length != (hasChannels ? 11 : hasEffects ? 9 : hasLimiter ? 7 : 6) || !Guid.TryParseExact(parts[0], "D", out device) || device == Guid.Empty ||
                    tunings.ContainsKey(device) || string.IsNullOrWhiteSpace(parts[1]) || parts[1].Length > 64 ||
                    parts[1].Any(char.IsControl) || !ApoConfig.TryInt(parts[2], 0, 1, out bypass) ||
                    !ApoConfig.TryInt(parts[3], -18, 0, out trim) ||
                    (hasLimiter && !ApoConfig.TryInt(parts[6], 0, 1, out limiter)) ||
                    (hasEffects && (!ApoConfig.TryInt(parts[7], 0, (int)SpaceMode.StereoWidth, out space) ||
                        !ApoConfig.TryInt(parts[8], 0, 100, out amount))) ||
                    (hasChannels && (!ApoConfig.TryInt(parts[9], -100, 100, out balance) ||
                        !ApoConfig.TryInt(parts[10], 0, 1, out mono))))
                    throw new IOException("A remembered output contains invalid data.");

                var settings = new EqSettings
                {
                    Device = device,
                    Bypass = bypass == 1,
                    Limiter = limiter == 1,
                    Space = (SpaceMode)space,
                    SpaceAmount = amount,
                    Balance = balance,
                    Mono = mono == 1,
                    Trim = trim,
                    Bands = Profiles.ReadGains(parts[4], EqSettings.Frequencies.Length, 12),
                    Tones = Profiles.ReadGains(parts[5], EqSettings.ToneNames.Length, 6)
                };
                string name = parts[1];
                if (Profiles.SameName(name, TuningPreset.LegacySoundbarPreset))
                    name = TuningPreset.SoundbarPresence;
                tunings.Add(device, new OutputTuning(name, settings));
            }
            return tunings;
        }

        internal Dictionary<Guid, OutputTuning> Remember(OutputTuning tuning)
        {
            var tunings = Read();
            tunings[tuning.Settings.Device] = tuning;
            Write(tunings);
            return tunings;
        }

        internal Dictionary<Guid, OutputTuning> Forget(Guid device)
        {
            var tunings = Read();
            if (tunings.Remove(device)) Write(tunings);
            return tunings;
        }

        private void Write(Dictionary<Guid, OutputTuning> tunings)
        {
            bool hasChannels = tunings.Values.Any(item => item.Settings.HasChannelSettings);
            bool hasEffects = hasChannels || tunings.Values.Any(item => item.Settings.HasSpaceSettings);
            bool hasLimiter = hasEffects || tunings.Values.Any(item => item.Settings.Limiter);
            var rows = tunings.OrderBy(item => item.Key).Select(item =>
            {
                EqSettings settings = item.Value.Settings;
                string baseline = string.Join("\t", item.Key.ToString("D"), item.Value.Name,
                    settings.Bypass ? "1" : "0", settings.Trim.ToString(CultureInfo.InvariantCulture),
                    Profiles.FormatGains(settings.Bands), Profiles.FormatGains(settings.Tones));
                if (hasLimiter) baseline += settings.Limiter ? "\t1" : "\t0";
                if (hasEffects)
                    baseline += string.Format(CultureInfo.InvariantCulture, "\t{0}\t{1}", (int)settings.Space, settings.SpaceAmount);
                if (hasChannels)
                    baseline += string.Format(CultureInfo.InvariantCulture, "\t{0}\t{1}", settings.Balance, settings.Mono ? 1 : 0);
                return baseline;
            });
            Profiles.WriteFile(path, new[] { hasChannels ? ChannelsHeader : hasEffects ? EffectsHeader : hasLimiter ? Header : LegacyHeader }.Concat(rows));
        }
    }

    internal sealed class OutputRecall
    {
        internal string DefaultId { get; private set; }
        internal string PendingId { get; private set; }

        internal bool Observe(string endpointId, bool departed)
        {
            bool changed = departed || !SameEndpoint(DefaultId, endpointId);
            DefaultId = endpointId;
            if (changed) PendingId = endpointId;
            return changed;
        }

        internal void Complete() { PendingId = null; }

        internal static bool SameEndpoint(string first, string second)
        {
            return string.Equals(first, second, StringComparison.OrdinalIgnoreCase);
        }
    }
}

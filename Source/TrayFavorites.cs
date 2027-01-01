using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace SBAB
{
    internal sealed class TrayFavorites
    {
        private readonly string path;
        private const string Header = "SBAB tray favorites v1";
        private readonly HashSet<string> favorites;

        private TrayFavorites(string path, IEnumerable<string> values)
        {
            this.path = path;
            favorites = new HashSet<string>(values, StringComparer.OrdinalIgnoreCase);
        }

        internal static TrayFavorites Load(string path)
        {
            if (!File.Exists(path))
                return new TrayFavorites(path, new[] { "builtin\tMusic", "builtin\tMovie", "builtin\tGaming" });

            string[] rows = File.ReadAllLines(path, Encoding.UTF8);
            if (rows.Length == 0 || rows[0] != Header)
                throw new IOException("The tray favorites file could not be read.");
            return new TrayFavorites(path, rows.Skip(1).Select(row =>
                string.Equals(row, "builtin\t" + TuningPreset.LegacySoundbarPreset, StringComparison.OrdinalIgnoreCase)
                    ? "builtin\t" + TuningPreset.SoundbarPresence : row));
        }

        internal bool Contains(TuningPreset preset) { return favorites.Contains(Key(preset)); }

        internal void Toggle(TuningPreset preset)
        {
            string key = Key(preset);
            var next = new HashSet<string>(favorites, StringComparer.OrdinalIgnoreCase);
            if (!next.Add(key)) next.Remove(key);
            Profiles.WriteFile(path, new[] { Header }.Concat(next.OrderBy(value => value, StringComparer.OrdinalIgnoreCase)));
            favorites.Clear();
            favorites.UnionWith(next);
        }

        private static string Key(TuningPreset preset)
        {
            return (preset.Custom ? "custom\t" : "builtin\t") + preset.Name;
        }
    }

    internal static class TrayAudioState
    {
        internal static bool CanControl(Endpoint selected, EqSettings applied, bool windowEnabled)
        {
            return windowEnabled && selected != null && selected.Available && applied != null &&
                applied.Device == selected.Id && applied.SignalCheck == 0;
        }

        internal static string Tooltip(string name, EqSettings applied, bool phoneRunning = false)
        {
            if (name == null) return phoneRunning ? "SB Audio Buff · Phone on" : "SB Audio Buff";
            const string prefix = "SBAB · ";
            string suffix = applied == null ? string.Empty : applied.Bypass ? " · Bypassed" : " · EQ on";
            if (phoneRunning) suffix += " · Phone on";
            string device = name.Replace('\r', ' ').Replace('\n', ' ');
            int room = 63 - prefix.Length - suffix.Length;
            if (device.Length > room)
            {
                int cut = room - 1;
                if (char.IsHighSurrogate(device[cut - 1])) cut--;
                device = device.Substring(0, cut) + "…";
            }
            return prefix + device + suffix;
        }
    }
}

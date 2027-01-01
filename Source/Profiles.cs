using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace SBAB
{
    internal enum PresetCategory { All, Music, MoviesVoice, Gaming, Soundbar, Custom }

    internal sealed class TuningPreset
    {
        internal const string SoundbarPresence = "Soundbar Presence";
        internal const string LegacySoundbarPreset = "iLive audition";
        internal static readonly TuningPreset[] BuiltIns = {
            new TuningPreset("Flat", PresetCategory.All, "Resets the EQ and extra trim.", new EqSettings()),
            TonePreset("Music", PresetCategory.Music, "Adds a little bass and brings out vocals and treble.", 2, 0, 1, 1),
            TonePreset("Softer Treble", PresetCategory.Music, "Reduces upper treble to take the edge off sibilance and cymbals.", 0, 0, 0, -4),
            TonePreset("Movie", PresetCategory.MoviesVoice, "Adds bass weight and lifts dialogue presence.", 3, 1, 3, 0),
            TonePreset("Clear Dialogue", PresetCategory.MoviesVoice, "Cuts some bass and low mids and boosts the vocal presence range.", -2, -2, 4, 0),
            TonePreset("Late Night", PresetCategory.MoviesVoice, "Reduces low-end weight and bright treble while lifting dialogue.", -4, -1, 3, -1),
            TonePreset("Gaming", PresetCategory.Gaming, "Reduces low-end rumble and lifts presence and treble a little.", -2, -1, 3, 1),
            new TuningPreset("Game Clarity", PresetCategory.Gaming, "Cuts more rumble and lifts presence and upper-mid cues.",
                new EqSettings {
                    Tones = new[] { -3, -2, 4, 1 },
                    Bands = new[] { 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 0, 0 }
                }),
            new TuningPreset(SoundbarPresence, PresetCategory.Soundbar, "Adds upper-bass weight and presence while trimming the low mids.", new EqSettings {
                Bands = EqSettings.ExpandLegacyCurve(new[] { 0, 1, 4, 3, -3, -3, 1, 3, 2, 0 })
            }),
            new TuningPreset("Fuller Soundbar", PresetCategory.Soundbar, "Adds body around 125–250 Hz without boosting the deepest bass.",
                new EqSettings { Bands = new[] { 0, 0, 1, 3, 4, 3, 1, 0, 0, 0, 0, 0, 0, 0, 0 } }),
            TonePreset("Less Boom", PresetCategory.Soundbar, "Cuts bass and low-mid buildup that can mask speech.", -4, -2, 0, 0)
        };

        internal readonly string Name;
        internal readonly EqSettings Settings;
        internal readonly PresetCategory Category;
        internal readonly string Description;
        internal bool Custom { get { return Category == PresetCategory.Custom; } }

        internal TuningPreset(string name, PresetCategory category, string description, EqSettings settings)
        {
            Name = name;
            Category = category;
            Description = description;
            Settings = settings;
        }

        internal static TuningPreset CustomProfile(string name, EqSettings settings)
        {
            return new TuningPreset(name, PresetCategory.Custom, "Your saved EQ bands, tone controls, and trim.", settings);
        }

        private static TuningPreset TonePreset(string name, PresetCategory category, string description, params int[] tones)
        {
            return new TuningPreset(name, category, description, new EqSettings { Tones = tones });
        }

        public override string ToString()
        {
            return Custom ? Name + " (Custom)" : Name;
        }
    }

    internal sealed class Profiles
    {
        private const string Header = "SBAB profiles v1";
        private readonly string path;

        public Profiles(string path)
        {
            this.path = path;
        }

        public List<TuningPreset> Read()
        {
            var presets = new List<TuningPreset>();
            if (!File.Exists(path)) return presets;

            return Parse(File.ReadAllLines(path, Encoding.UTF8));
        }

        private static List<TuningPreset> Parse(string[] rows)
        {
            var presets = new List<TuningPreset>();
            if (rows.Length == 0 || rows[0] != Header)
                throw new IOException("The saved profiles file has an unknown format.");
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string row in rows.Skip(1))
            {
                string[] parts = row.Split('\t');
                if (parts.Length != 4)
                    throw new IOException("A saved profile contains invalid data.");
                ValidateName(parts[0]);
                if (!names.Add(parts[0]))
                    throw new IOException("The saved profiles file contains duplicate names.");
                int trim;
                if (!ApoConfig.TryInt(parts[1], -18, 0, out trim))
                    throw new IOException("A saved profile contains an invalid preamp trim.");
                presets.Add(TuningPreset.CustomProfile(parts[0], new EqSettings
                {
                    Trim = trim,
                    Bands = ReadGains(parts[2], EqSettings.Frequencies.Length, 12),
                    Tones = ReadGains(parts[3], EqSettings.ToneNames.Length, 6)
                }));
            }
            return presets;
        }

        internal static int[] ReadGains(string row, int count, int max)
        {
            string[] parts = row.Split(' ');
            if (parts.Length != count)
                throw new IOException("A saved profile has the wrong number of gains.");
            var values = new int[count];
            for (int index = 0; index < count; index++)
            {
                if (!ApoConfig.TryInt(parts[index], -max, max, out values[index]))
                    throw new IOException("A saved profile contains an invalid gain.");
            }
            return values;
        }

        internal static bool SameName(string first, string second)
        {
            return string.Equals(first, second, StringComparison.OrdinalIgnoreCase);
        }

        internal static void ValidateName(string name)
        {
            if (name.Length == 0 || name.Length > 40 || name.Any(char.IsControl) || name.Trim() != name)
                throw new IOException("Enter a profile name between 1 and 40 characters.");
        }

        public void Save(string name, EqSettings settings)
        {
            ValidateName(name);
            var presets = Read();
            presets.RemoveAll(preset => SameName(preset.Name, name));
            presets.Add(TuningPreset.CustomProfile(name, settings));
            Write(presets);
        }

        public void Delete(string name)
        {
            var presets = Read();
            if (presets.RemoveAll(preset => SameName(preset.Name, name)) > 0)
                Write(presets);
        }

        // Use the existing portable EQ-only format. Import validates the entire
        // file before writing, merges atomically, and preserves every existing name.
        internal void Export(string target)
        {
            var presets = Read();
            var rows = Serialize(presets).ToArray();
            if (presets.Count > 4096 || rows.Sum(row => Encoding.UTF8.GetByteCount(row) + 2L) > 1024 * 1024)
                throw new IOException("Profile backup exceeds the supported import limit.");
            WriteFile(target, rows);
        }

        internal ProfileImportResult Import(string source)
        {
            var rows = new List<string>();
            using (var stream = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (stream.Length > 1024 * 1024) throw new IOException("Profile backup exceeds 1 MiB.");
                using (var reader = new StreamReader(stream, new UTF8Encoding(false, true), true))
                {
                    string row;
                    while ((row = reader.ReadLine()) != null)
                    {
                        if (rows.Count >= 4097 || row.Length > 512) throw new IOException("Profile backup is too large or invalid.");
                        rows.Add(row);
                    }
                }
            }
            var incoming = Parse(rows.ToArray());
            var existing = Read();
            var names = new HashSet<string>(existing.Select(preset => preset.Name), StringComparer.OrdinalIgnoreCase);
            int added = 0, skipped = 0;
            string first = null;
            foreach (var preset in incoming)
            {
                if (!names.Add(preset.Name)) { skipped++; continue; }
                existing.Add(preset);
                if (first == null) first = preset.Name;
                added++;
            }
            if (added > 0) Write(existing);
            return new ProfileImportResult(added, skipped, first);
        }

        private void Write(List<TuningPreset> presets) { WriteTo(path, presets); }

        private static void WriteTo(string target, List<TuningPreset> presets)
        {
            WriteFile(target, Serialize(presets));
        }

        private static IEnumerable<string> Serialize(List<TuningPreset> presets)
        {
            return new[] { Header }.Concat(presets.OrderBy(preset => preset.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(preset => string.Join("\t", preset.Name, preset.Settings.Trim.ToString(CultureInfo.InvariantCulture),
                    FormatGains(preset.Settings.Bands), FormatGains(preset.Settings.Tones))));
        }

        internal static void WriteFile(string target, IEnumerable<string> rows)
        {
            target = Path.GetFullPath(target);
            string directory = Path.GetDirectoryName(target);
            Directory.CreateDirectory(directory);
            string temp = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                File.WriteAllLines(temp, rows, new UTF8Encoding(false));
                if (File.Exists(target))
                    File.Replace(temp, target, null);
                else
                    File.Move(temp, target);
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
        }

        internal static string FormatGains(int[] gains)
        {
            return string.Join(" ", gains.Select(gain => gain.ToString(CultureInfo.InvariantCulture)));
        }
    }

    internal sealed class ProfileImportResult
    {
        internal readonly int Added, Skipped;
        internal readonly string FirstAdded;
        internal ProfileImportResult(int added, int skipped, string firstAdded)
        {
            Added = added; Skipped = skipped; FirstAdded = firstAdded;
        }
    }

}

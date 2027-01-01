using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace SBAB
{
    internal static class TestStereo
    {
        private static void Check(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        private static string Commands(int balance, bool mono)
        {
            var output = new StringBuilder();
            StereoChannels.Append(output, balance, mono);
            return output.ToString();
        }

        private static void Main()
        {
            var oldCulture = Thread.CurrentThread.CurrentCulture;
            string temp = Path.Combine(Path.GetTempPath(), "SBAB_StereoTest_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temp);
            try
            {
                Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
                Check(Commands(0, false) == "", "Neutral settings must not add DSP.");
                for (int i = -100; i <= 100; i++)
                {
                    int left = StereoChannels.LeftPercent(i), right = StereoChannels.RightPercent(i);
                    Check(left >= 0 && right >= 0 && Math.Max(left, right) == 100, "Attenuation bounds.");
                    Check(left - right == -i, "Correct balance.");
                }
                Check(Commands(-50, false).Contains("Copy: R=0.50*R"), "Left focus.");
                Check(Commands(75, false).Contains("Copy: L=0.25*L"), "Right focus.");
                Check(Commands(-100, false).Contains("Copy: R=0.00*R"), "Full left.");
                Check(Commands(100, false).Contains("Copy: L=0.00*L"), "Full right.");
                string mono = "Copy: L=0.5*L+0.5*R R=0.5*L+0.5*R";
                Check(Commands(0, true) == "If: inputChannelCount == 2 && outputChannelCount == 2\r\n" +
                    mono + "\r\nEndIf:\r\n", "Stereo-only mono routing.");
                Check(Commands(50, true).IndexOf(mono, StringComparison.Ordinal) <
                    Commands(50, true).IndexOf("Copy: L=0.50*L", StringComparison.Ordinal), "Mono before balance.");

                string path = Path.Combine(temp, "config.txt");
                byte[] original = Encoding.UTF8.GetBytes("# unrelated config\r\nPreamp: -4 dB\r\n");
                File.WriteAllBytes(path, original);
                Guid device = Guid.NewGuid();
                var settings = new EqSettings { Device = device, Bypass = false };
                // Verify legacy format round-trips and defaults in upgraded reader.
                for (int version = 3; version <= 6; version++)
                {
                    settings.Limiter = version >= 4;
                    settings.LimiterRevision = version >= 5 ? 2 : 1;
                    settings.Space = version == 6 ? SpaceMode.Echo : SpaceMode.Off;
                    ApoConfig.Read(path).Write(path, settings);
                    Check(File.ReadAllText(path).Contains("# SBAB preview v" + version + " "), "Legacy version " + version);
                    EqSettings loaded = ApoConfig.Read(path).Settings;
                    Check(loaded.Balance == 0 && !loaded.Mono, "Legacy stereo defaults.");
                }

                settings.Balance = -40;
                settings.Mono = true;
                ApoConfig.Read(path).Write(path, settings);
                string active = File.ReadAllText(path);
                EqSettings restored = ApoConfig.Read(path).Settings;
                Check(active.Contains("# SBAB preview v7 "), "New marker.");
                Check(restored.Balance == -40 && restored.Mono && restored.Space == SpaceMode.Echo &&
                    restored.Limiter && restored.LimiterRevision == 2, "Active settings round trip.");
                int effectIndex = active.IndexOf("VSTPlugin: Library " + SpaceEffects.PluginFile, StringComparison.Ordinal);
                int channelIndex = active.IndexOf(mono, StringComparison.Ordinal);
                int limiterIndex = active.IndexOf("VSTPlugin: Library " + LimiterTelemetry.UpdatedPluginFile, StringComparison.Ordinal);
                Check(effectIndex >= 0 && channelIndex > effectIndex && limiterIndex > channelIndex, "Processing order.");
                // New IDs must round-trip, and must not be passed to the legacy DLL.
                foreach (SpaceMode mode in new[] { SpaceMode.ConcertHall, SpaceMode.StudioRoom, SpaceMode.Cathedral, SpaceMode.StereoWidth })
                {
                    settings.Space = mode;
                    settings.SpaceAmount = 67;
                    ApoConfig.Read(path).Write(path, settings);
                    var loaded = ApoConfig.Read(path).Settings;
                    Check(loaded.Space == mode && loaded.SpaceAmount == 67, "Expanded active config round trip.");
                    string chunk = Convert.ToBase64String(new[] { (byte)mode, (byte)67 });
                    Check(File.ReadAllText(path).Contains("VSTPlugin: Library " + SpaceEffects.ExpandedPluginFile + " ChunkData " + chunk),
                        "Expanded plug-in and exact mode/amount chunk.");
                    Check(!File.ReadAllText(path).Contains("VSTPlugin: Library " + SpaceEffects.PluginFile + " "), "Legacy DLL does not receive expanded IDs.");
                }
                settings.Space = SpaceMode.Echo;
                settings.SpaceAmount = SpaceEffects.DefaultAmount;
                settings.Bypass = true;
                ApoConfig.Read(path).Write(path, settings);
                restored = ApoConfig.Read(path).Settings;
                Check(restored.Mono && restored.Balance == -40 && !File.ReadAllText(path).Contains("Copy:"), "Bypass stores settings without applying them.");
                settings.Bypass = false;
                for (int signal = 1; signal <= 3; signal++)
                {
                    settings.SignalCheck = signal;
                    ApoConfig.Read(path).Write(path, settings);
                    Check(ApoConfig.Read(path).Settings.SignalCheck == signal && !File.ReadAllText(path).Contains("Copy:"), "Signal checks exclude channel processing.");
                }
                settings.SignalCheck = 0;
                settings.Balance = 0;
                settings.Mono = false;
                ApoConfig.Read(path).Write(path, settings);
                Check(File.ReadAllText(path).Contains("# SBAB preview v6 ") && !File.ReadAllText(path).Contains("Copy:"), "Reset strips channel processing.");
                ApoConfig.Read(path).Write(path, null);
                Check(File.ReadAllBytes(path).SequenceEqual(original), "Disconnect preserves unrelated configuration.");

                var outputTunings = new OutputTunings(Path.Combine(temp, "output-tunings.txt"));
                Guid neutral = Guid.NewGuid();
                var neutralSettings = new EqSettings { Device = neutral, Bypass = false };
                for (int version = 1; version <= 3; version++)
                {
                    neutralSettings.Limiter = version >= 2;
                    neutralSettings.Space = version == 3 ? SpaceMode.Hallway : SpaceMode.Off;
                    outputTunings.Remember(new OutputTuning("Neutral", neutralSettings));
                    var prior = outputTunings.Read()[neutral].Settings;
                    Check(prior.Balance == 0 && !prior.Mono, "Remembered legacy defaults.");
                    Check(File.ReadLines(Path.Combine(temp, "output-tunings.txt")).First() == "SBAB output tunings v" + version, "Legacy output version.");
                }
                settings.Balance = 63;
                settings.Mono = true;
                outputTunings.Remember(new OutputTuning("Channels", settings));
                var remembered = outputTunings.Read();
                Check(remembered[device].Settings.Balance == 63 && remembered[device].Settings.Mono, "Remembered channels.");
                Check(!remembered[neutral].Settings.Mono && remembered[neutral].Settings.Balance == 0, "Neutral output unchanged.");
                Check(File.ReadLines(Path.Combine(temp, "output-tunings.txt")).First() == "SBAB output tunings v4", "New output version.");
                outputTunings.Forget(device);
                Check(File.ReadLines(Path.Combine(temp, "output-tunings.txt")).First() == "SBAB output tunings v3", "Legacy-compatible remembered output reset.");

                foreach (SpaceMode mode in new[] { SpaceMode.ConcertHall, SpaceMode.StudioRoom, SpaceMode.Cathedral, SpaceMode.StereoWidth })
                {
                    settings.Space = mode;
                    settings.SpaceAmount = 81;
                    outputTunings.Remember(new OutputTuning("Expanded", settings));
                    EqSettings saved = outputTunings.Read()[device].Settings;
                    Check(saved.Space == mode && saved.SpaceAmount == 81 && saved.Mono, "Expanded remembered effects round trip.");
                }
                outputTunings.Forget(device);

                var history = new TuningHistory();
                var before = new EqSettings { Device = device, Bypass = false, Balance = 20, Mono = true };
                var after = new EqSettings { Device = device, Bypass = false, Balance = -30, Mono = false };
                history.Record(before, after, 0);
                before.Balance = 10;
                Check(history.Peek(device).Balance == 20 && history.Peek(device).Mono, "Undo keeps an independent channel state.");
                Check(OutputTuning.SameCurve(before, after) && !TuningHistory.SameTuning(before, after), "Separate curve and channel state.");

                var profiles = new Profiles(Path.Combine(temp, "profiles.txt"));
                profiles.Save("Test EQ", settings);
                var profile = profiles.Read()[0].Settings;
                Check(profile.Balance == 0 && !profile.Mono, "Custom profiles remain curve-only.");
                Console.WriteLine("PASS: stereo commands, config round trips, legacy compatibility, output recall and undo.");
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = oldCulture;
                Directory.Delete(temp, true);
            }
        }
    }
}

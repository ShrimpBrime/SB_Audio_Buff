using System;
using System.Linq;

namespace SBAB
{
    internal static class TestNanoFeatures
    {
        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private static void Reject(Action operation)
        {
            bool rejected = false;
            try { operation(); } catch (ArgumentException) { rejected = true; }
            Check(rejected, "Expected invalid value rejection.");
        }

        private static void VerifyComparison()
        {
            var device = Guid.NewGuid();
            var tuning = new EqSettings { Device = device, Bypass = false, Trim = -4, Limiter = true,
                LimiterRevision = 2, Balance = -22, Mono = true, Space = (SpaceMode)1, SpaceAmount = 42 };
            tuning.Bands[0] = 4; tuning.Tones[2] = 2;
            var ab = new TuningComparison();
            Check(!ab.Has(false, tuning) && ab.Apply(false, tuning) == null, "A should start empty.");
            ab.Capture(false, tuning);
            tuning.Bands[0] = -3; tuning.Tones[2] = -2; tuning.Trim = -6;
            ab.Capture(true, tuning);
            Check(ab.Matches(true, tuning) && !ab.Matches(false, tuning), "B matching failed.");
            // Non-curve fields are deliberately current, not copied from A.
            tuning.SpaceAmount = 25; tuning.Bypass = true;
            var a = ab.Apply(false, tuning);
            Check(a.Bands[0] == 4 && a.Tones[2] == 2 && a.Trim == -4, "A snapshot not independent.");
            Check(a.Bypass && a.Limiter && a.LimiterRevision == 2 && a.Space == tuning.Space &&
                a.SpaceAmount == 25 && a.Balance == -22 && a.Mono && a.Device == device, "EQ comparison changed processing flags.");
            a.Bands[0] = 12;
            Check(ab.Apply(false, tuning).Bands[0] == 4, "Applying A exposed stored array.");
            var b = ab.Apply(true, a);
            Check(b.Bands[0] == -3 && b.Tones[2] == -2 && b.Trim == -6, "B restore.");
            var other = new EqSettings { Device = Guid.NewGuid() };
            Check(!ab.Has(false, other) && ab.Apply(true, other) == null, "Slot used on a different device.");
            ab.Capture(false, other);
            Check(ab.Has(false, other) && !ab.Has(true, other) && !ab.Has(false, tuning), "Capture on new target did not clear pair.");
            tuning.SignalCheck = 1;
            Reject(() => ab.Capture(false, tuning));
            Reject(() => TuningComparison.Defaults(tuning));
        }

        private static void VerifyDefaults()
        {
            var current = new EqSettings { Device = Guid.NewGuid(), Bypass = false, Trim = -7, Limiter = true,
                LimiterRevision = 2, Space = (SpaceMode)1, SpaceAmount = 90, Balance = 50, Mono = true };
            current.Bands[0] = 6; current.Tones[0] = 4;
            var flat = TuningComparison.Defaults(current);
            Check(flat.Device == current.Device && flat.LimiterRevision == 2 && flat.Bypass && !flat.Limiter &&
                flat.Trim == 0 && flat.Bands.All(x => x == 0) && flat.Tones.All(x => x == 0) && flat.Space == SpaceMode.Off &&
                flat.SpaceAmount == SpaceEffects.DefaultAmount && flat.Balance == 0 && !flat.Mono, "Reset not neutral.");
            Check(current.Bands[0] == 6 && current.Limiter && !current.Bypass, "Reset mutated live state before commit.");
            var history = new TuningHistory();
            history.Record(current, flat, 0);
            Check(TuningHistory.SameTuning(history.Peek(current.Device), current), "Reset cannot be undone.");
        }

        private static void VerifyStartup()
        {
            const string exe = @"C:\Users\User\Audio Buff\SBAB.exe";
            string cmd = StartupPreference.Command(exe);
            Check(cmd == "\"" + exe + "\" --tray", "Startup path not quoted.");
            Check(StartupPreference.State(null, exe) == StartupState.Disabled, "Startup defaults off.");
            Check(StartupPreference.State(cmd.ToUpperInvariant(), exe) == StartupState.Current, "Current path not recognized.");
            Check(StartupPreference.State("\"C:\\Old\\SBAB.exe\" --tray", exe) == StartupState.OtherPath, "Old path not recognized.");
            Check(StartupPreference.StartsInTray(new[] { "--tray" }) && !StartupPreference.StartsInTray(new string[0]) &&
                !StartupPreference.StartsInTray(new[] { "--tray", "--unexpected" }), "Unexpected command line behavior.");
            Reject(() => StartupPreference.Command("SBAB.exe"));
            Reject(() => StartupPreference.Command("C:\\malicious\"quoted.exe"));
            Reject(() => StartupPreference.Command("C:\\" + new string('a', 260) + ".exe"));
        }

        private static int Main()
        {
            try
            {
                VerifyComparison(); VerifyDefaults(); VerifyStartup();
                Console.WriteLine("PASS: A/B deep copies, endpoint scope, neutral defaults/undo, startup command and preference state (no registry writes).");
                return 0;
            }
            catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        }
    }
}

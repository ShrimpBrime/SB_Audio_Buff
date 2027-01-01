using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SBAB;

namespace SBAB
{
    internal static class TestReleaseFeatures
    {
        private static void Check(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        private static void Reject(Action operation)
        {
            bool rejected = false;
            try { operation(); }
            catch (IOException) { rejected = true; }
            catch (ArgumentException) { rejected = true; }
            Check(rejected, "Expected rejection.");
        }

        private static void TestProfiles()
        {
            string folder = Path.Combine(Path.GetTempPath(), "SBAB_Test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                string path = Path.Combine(folder, "local.txt"), archive = Path.Combine(folder, "backup.sbabprofiles");
                var local = new Profiles(path);
                var incoming = new Profiles(Path.Combine(folder, "source.txt"));
                local.Save("Saved", new EqSettings { Trim = -2 });
                incoming.Save("saved", new EqSettings { Trim = -8 });
                var studio = new EqSettings { Trim = -4 };
                studio.Bands[2] = 5; studio.Tones[0] = -3;
                incoming.Save("Studio", studio);
                incoming.Export(archive);
                var result = local.Import(archive);
                Check(result.Added == 1 && result.Skipped == 1 && result.FirstAdded == "Studio", "Unexpected merge.");
                var profiles = local.Read();
                Check(profiles.Count == 2 && profiles.Single(p => p.Name == "Saved").Settings.Trim == -2, "Existing profile overwritten.");
                var imported = profiles.Single(p => p.Name == "Studio").Settings;
                Check(imported.Trim == -4 && imported.Bands[2] == 5 && imported.Tones[0] == -3, "Imported EQ changed.");
                byte[] before = File.ReadAllBytes(path);
                result = local.Import(archive);
                Check(result.Added == 0 && result.Skipped == 2 && before.SequenceEqual(File.ReadAllBytes(path)), "Repeated import changed data.");
                incoming.Save("New", new EqSettings());
                incoming.Export(archive);
                File.AppendAllText(archive, "invalid row\n");
                Reject(() => local.Import(archive));
                Check(before.SequenceEqual(File.ReadAllBytes(path)), "Malformed file altered profiles.");
                incoming.Export(archive);
                File.AppendAllText(archive, File.ReadAllLines(archive)[1] + Environment.NewLine);
                Reject(() => local.Import(archive));
                Check(before.SequenceEqual(File.ReadAllBytes(path)), "Duplicate file altered profiles.");
                File.WriteAllBytes(archive, new byte[1024 * 1024 + 1]);
                Reject(() => local.Import(archive));
                local.Export(archive);
                Check(new Profiles(archive).Read().Count == 2, "Export round trip.");
            }
            finally { Directory.Delete(folder, true); }
        }

        private static void TestEndpoints()
        {
            var old = new Endpoint { Id = Guid.NewGuid(), Name = "USB audio", EndpointId = "old" };
            var other = new Endpoint { Id = Guid.NewGuid(), Name = old.Name, EndpointId = "other" };
            var gone = DeviceRecovery.Preserve(old, Guid.Empty, new[] { other });
            Check(!gone.Available && gone.Id == old.Id && gone.EndpointId == old.EndpointId, "Wrong endpoint.");
            Check(DeviceRecovery.Preserve(gone, Guid.Empty, new[] { other }).Name == gone.Name, "Repeated offline suffix.");
            Check(DeviceRecovery.Preserve(gone, Guid.Empty, new[] { other, old }) == old, "Recovery did not match original.");
            Check(!DeviceRecovery.Preserve(null, old.Id, new[] { other }).Available, "Lost saved selection.");
            Check(DeviceRecovery.Preserve(null, Guid.Empty, new[] { other }) == null, "Guessed new selection.");
        }

        private static void TestHotkeys()
        {
            var registered = new Dictionary<int, uint>();
            bool conflict = true;
            var keys = new GlobalHotkeys((hwnd, id, modifiers, key) =>
            {
                Check(modifiers == 0x4007, "Wrong chord.");
                if (conflict && id == GlobalHotkeys.Mute) return false;
                registered.Add(id, key); return true;
            }, (hwnd, id) => registered.Remove(id));
            string error;
            Check(!keys.TryEnable(new IntPtr(1), out error) && registered.Count == 0 && !keys.Enabled, "Partial hotkey rollback failed.");
            conflict = false;
            Check(keys.TryEnable(new IntPtr(1), out error) && registered.Count == 4, "Registration failed.");
            foreach (var item in registered)
                Check(keys.Accepts(item.Key, ((int)item.Value << 16) | 7), "Expected chord rejected.");
            Check(!keys.Accepts(GlobalHotkeys.Mute, (0x4d << 16) | 3), "Wrong modifiers accepted.");
            Check(keys.TryEnable(new IntPtr(1), out error) && registered.Count == 4, "Duplicate registration.");
            Check(keys.TryEnable(new IntPtr(2), out error) && registered.Count == 4, "Handle change failed.");
            keys.Disable();
            Check(!keys.Enabled && registered.Count == 0 && !keys.Accepts(GlobalHotkeys.Mute, (0x4d << 16) | 7), "Disable failed.");
        }

        private static void TestSleep()
        {
            var deadline = new PhoneSleepDeadline();
            Check(!deadline.Armed && deadline.RemainingMilliseconds(100, 1000) == 0, "Timer default.");
            deadline.Arm(1, 10000, 1000);
            Check(deadline.Armed && deadline.RemainingMilliseconds(10000, 1000) == 60000, "Timer duration.");
            Check(deadline.RemainingMilliseconds(69999, 1000) == 1 && deadline.RemainingMilliseconds(70000, 1000) == 0, "Timer boundary.");
            deadline.Arm(15, 69000, 1000);
            Check(deadline.RemainingMilliseconds(70000, 1000) == 899000, "Stale callback would expire new deadline.");
            deadline.Arm(0, 70000, 1000);
            Check(!deadline.Armed && deadline.RemainingMilliseconds(70001, 1000) == 0, "Disarm.");
            deadline.Arm(120, 70000, 1000);
            Check(deadline.RemainingMilliseconds(70000, 1000) == 7200000, "Maximum duration.");
            Reject(() => deadline.Arm(121, 70000, 1000));
        }

        private static void TestReport()
        {
            var time = DateTimeOffset.Now;
            string unmeasured = string.Join("\n", DiagnosticReport.Build(time, "Speakers", null, "", null, false, false,
                null, null, null));
            Check(unmeasured.Contains("No device/latency reading.") && unmeasured.Contains("Held peak: Unavailable") &&
                unmeasured.Contains("No fresh phone latency result."), "Missing measurements misrepresented.");
            string measured = string.Join("\n", DiagnosticReport.Build(time, "Speakers", time, "48000 Hz", "Phone", true, true,
                new SignalLevelSnapshot(0.5, 1.0, 3, true), "HTTP RTT 14 ms", "Capture"));
            Check(measured.Contains("48000 Hz") && measured.Contains("Full-scale / possible clipping samples: 3") &&
                measured.Contains("HTTP RTT 14 ms") && !measured.Contains("Held peak: Unavailable"), "Measured report incomplete.");
        }

        private static int Main()
        {
            try
            {
                TestProfiles(); TestEndpoints(); TestHotkeys(); TestSleep(); TestReport();
                Console.WriteLine("PASS: profile merge/rollback, endpoint identity, hotkey registration/rollback, deadline and report.");
                return 0;
            }
            catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        }
    }
}

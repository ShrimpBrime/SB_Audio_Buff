using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Diagnostics;
using System.Text;

namespace SBAB
{
    internal static class TestStability
    {
        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private static void CheckSnapshotAndExternalEdit()
        {
            string folder = Path.Combine(Path.GetTempPath(), "SBAB_Stability_" + Guid.NewGuid().ToString("N"));
            string configFolder = Path.Combine(folder, "config");
            Directory.CreateDirectory(configFolder);
            string path = Path.Combine(configFolder, "config.txt");
            byte[] original = Encoding.UTF8.GetBytes("# existing configuration\r\nPreamp: -2 dB\r\n");
            try
            {
                File.WriteAllBytes(path, original);
                var settings = new EqSettings { Device = Guid.NewGuid(), Bypass = false, SignalCheck = 1, Trim = -3 };
                settings.Bands[0] = 2;
                settings.Tones[0] = 1;
                var saved = ApoConfig.Read(path).Write(path, settings);
                byte[] checkBytes = File.ReadAllBytes(path);
                settings.SignalCheck = 2; settings.Bands[0] = -6; settings.Tones[0] = 4;
                Check(saved.Settings.SignalCheck == 1 && saved.Settings.Bands[0] == 2 && saved.Settings.Tones[0] == 1,
                    "Committed settings aliased caller state.");
                var restore = saved.Settings.Copy();
                restore.SignalCheck = 0;
                restore.Bands[0] = 5;
                Check(saved.Settings.SignalCheck == 1 && saved.Settings.Bands[0] == 2, "Restore mutated original.");
                File.AppendAllText(path, "# external change\r\n");
                byte[] external = File.ReadAllBytes(path);
                bool rejected = false;
                try { saved.Write(path, restore); } catch (IOException) { rejected = true; }
                Check(rejected && File.ReadAllBytes(path).SequenceEqual(external), "External config edit overwritten.");
                Check(saved.Settings.SignalCheck == 1, "Failed restoration misreported saved state.");
                File.WriteAllBytes(path, checkBytes);
                var restored = saved.Write(path, restore);
                Check(ApoConfig.Read(path).Settings.SignalCheck == 0 && restored.Settings.Bands[0] == 5, "Valid restore failed.");
                restored.Write(path, null);
                Check(File.ReadAllBytes(path).SequenceEqual(original), "Detach did not preserve original config bytes.");
                Check(!Directory.GetFiles(folder, "*.tmp", SearchOption.AllDirectories).Any(), "Orphan config temp file.");
            }
            finally { Directory.Delete(folder, true); }
        }

        private static void CheckWorkerLease()
        {
            var slot = new NativeWorkerSlot();
            var first = slot.TryAcquire();
            Check(first != null && slot.TryAcquire() == null, "Concurrent slot acquired.");
            first.Dispose();
            var second = slot.TryAcquire();
            Check(second != null, "Slot not released.");
            first.Dispose(); // an old/double dispose cannot release a new worker's lease
            Check(slot.TryAcquire() == null, "Old lease released new holder.");
            second.Dispose();
            using (var last = slot.TryAcquire()) Check(last != null, "Slot not reusable.");
        }

        private static void CheckClosingMixer()
        {
            var slot = new NativeWorkerSlot();
            using (var entered = new ManualResetEvent(false))
            using (var release = new ManualResetEvent(false))
            {
                MixerEngine engine = null;
                try
                {
                    engine = new MixerEngine((commands, through, running) =>
                    {
                        entered.Set();
                        release.WaitOne(); // Simulate a native call which has not yet returned.
                        return new MixerSnapshot("test", "test", new MixerGroup(20, false), null, through, null);
                    }, slot);
                    Check(entered.WaitOne(2000), "Fake native worker never started.");
                    engine.Dispose();
                    Check(slot.TryAcquire() == null, "Close released a still-running worker lease.");
                    bool refused = false;
                    try
                    {
                        using (var duplicate = new MixerEngine((commands, through, running) => null, slot)) { }
                    }
                    catch (InvalidOperationException) { refused = true; }
                    Check(refused, "Closing mixer allowed a second worker.");
                }
                finally
                {
                    if (engine != null) engine.Dispose();
                    release.Set();
                    var clock = Stopwatch.StartNew();
                    IDisposable available = null;
                    while (clock.ElapsedMilliseconds < 3000 && (available = slot.TryAcquire()) == null) Thread.Sleep(10);
                    Check(available != null, "Worker lease did not return after driver released.");
                    available.Dispose();
                }
            }
        }

        private static void CheckNotificationFlood()
        {
            var events = new AudioEndpoints.Notifications();
            for (int i = 0; i < 50000; i++) events.OnDeviceRemoved("unrelated-" + i);
            Check(events.PendingCount == 128 && events.TakeChanges(), "Device event queue is not bounded.");
            Check(!events.DrainDeparted("current") && events.PendingCount == 0, "Unrelated flood inferred a default departure.");
            events.OnDefaultDeviceChanged(0, 1, "new-output");
            Check(events.TakeChanges() && events.DrainDeparted("current"), "Real default change ignored.");
            events.OnDeviceStateChanged("CURRENT", 2);
            Check(events.DrainDeparted("current"), "Case-insensitive inactive default missed.");
            events.OnDefaultDeviceChanged(1, 1, "input");
            Check(events.PendingCount == 0 && !events.DrainDeparted("current"), "Capture notification entered render queue.");
        }

        private static void CheckSpectrumLifecycle()
        {
            var tap = new PhoneSpectrumTap(48000);
            using (var monitor = new PlaybackMonitor())
            {
                Check(monitor.SelectPhone(tap), "Phone spectrum did not select.");
                tap.Publish(new byte[3840]);
                Check(monitor.Select(null) && monitor.Latest == null, "Monitor disable retained source.");
                tap.Publish(new byte[3840]);
                Check(tap.Depth == 0, "Disabled tap retained PCM.");
                Check(monitor.SelectPhone(tap), "Monitor re-enable failed.");
                monitor.Dispose();
                tap.Publish(new byte[3840]);
                Check(tap.Depth == 0 && !monitor.SelectPhone(tap), "Disposed monitor retained PCM or restarted.");
            }
        }

        private static int Main()
        {
            try
            {
                CheckSnapshotAndExternalEdit();
                CheckWorkerLease();
                CheckClosingMixer();
                CheckNotificationFlood();
                CheckSpectrumLifecycle();
                Console.WriteLine("PASS: config snapshot isolation, external edit/recovery, worker lifetime, bounded endpoint events and spectrum disposal.");
                return 0;
            }
            catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        }
    }
}

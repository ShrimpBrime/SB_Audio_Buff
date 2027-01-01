using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;

namespace SBAB
{
    internal static class TestMixer
    {
        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        private static MixerSession Session(string instance, string group, string name, int level, bool muted, bool active)
        {
            return new MixerSession { InstanceId = instance, GroupKey = group, Name = name,
                Volume = level, Muted = muted, Active = active };
        }

        private static void WaitUntil(Func<bool> condition, string message)
        {
            var watch = Stopwatch.StartNew();
            while (!condition() && watch.ElapsedMilliseconds < 5000) Thread.Sleep(20);
            Assert(condition(), message);
        }

        private static MixerGroup TestGroupsAndRouting()
        {
            MixerGroup[] groups = MixerGroup.Group(new[]
            {
                Session("chrome-1", @"exe:C:\chrome.exe", "Google Chrome", 20, false, true),
                Session("chrome-2", @"exe:c:\CHROME.EXE", "Google Chrome", 80, true, false),
                Session("other-3", @"exe:D:\chrome.exe", "Google Chrome", 100, false, false),
                Session("system-1", "system", "System sounds", 10, true, false)
            });
            Assert(groups.Length == 3 && groups[2].Key == "system", "App grouping or System sounds ordering");
            MixerGroup chrome = groups.First(g => g.Count == 2);
            Assert(chrome.Volume == 50 && chrome.MinVolume == 20 && chrome.MaxVolume == 80, "Mixed volume range");
            Assert(chrome.AnyMuted && !chrome.AllMuted && chrome.Active, "Mixed mute/activity");
            Assert(chrome.Instances.Length == 2 && chrome.Instances.Contains("chrome-1"), "Exact session identifiers");
            Assert(groups.Single(g => g.Key == "system").AllMuted, "System mute");

            var setVolume = new MixerCommand("A", chrome, 35, null, 1);
            var setMute = new MixerCommand("A", chrome, null, true, 2);
            var master = new MixerCommand("A", new MixerGroup(100, false), 25, null, 3);
            Assert(setVolume.AppliesTo("A", "chrome-1") && setVolume.AppliesTo("A","chrome-2"), "Group members");
            Assert(!setVolume.AppliesTo("B", "chrome-1") && !setVolume.AppliesTo("A","other-3"), "Stale endpoint / unrelated session protection");
            Assert(!setVolume.AppliesTo("A", null) && master.AppliesTo("A", null) &&
                   !master.AppliesTo("A", "chrome-1"), "Master isolation");
            Assert(setVolume.QueueKey != setMute.QueueKey, "Mute and volume independently coalesced");
            setVolume.Applied = 1;
            Assert(!setVolume.Complete, "Partial write must report failure");
            setVolume.Applied = 2;
            Assert(setVolume.Complete, "Complete write");
            setVolume.Failed = true;
            Assert(!setVolume.Complete, "Explicit write failure");
            Assert(MixerNumbers.Percent(0.556f) == 56 && MixerNumbers.Percent(float.NaN) == 0 &&
                   MixerNumbers.Percent(-1f) == 0 && MixerNumbers.Percent(3f) == 100, "Readback rounding/clamping");
            Assert(MixerNumbers.Scalar(150) == 1f && MixerNumbers.Scalar(-10) == 0f &&
                   Math.Abs(MixerNumbers.Scalar(35) - 0.35f) < 0.00001f, "Scalar clamping");
            Console.WriteLine("PASS: grouping, mixed values, exact instance and endpoint targeting, master isolation, clamping.");
            return chrome;
        }

        private static void TestWorker(MixerGroup group)
        {
            // Block the initial read to deterministically enqueue a burst before a worker drains it.
            using (var entered = new ManualResetEvent(false))
            using (var release = new ManualResetEvent(false))
            {
                var batches = new List<MixerCommand[]>();
                int calls = 0;
                MixerEngine engine = new MixerEngine((commands, through, running) =>
                {
                    if (Interlocked.Increment(ref calls) == 1)
                    {
                        entered.Set();
                        if (!release.WaitOne(4000)) throw new Exception("Test timed out.");
                    }
                    lock (batches) batches.Add(commands);
                    return new MixerSnapshot("A", "Test device", new MixerGroup(50, false),
                        new[] { group }, through, null);
                });
                try
                {
                    Assert(entered.WaitOne(4000), "Worker never initialized");
                    long first = engine.Set("A", group, 10, null);
                    long second = engine.Set("A", group, 30, null);
                    long third = engine.Set("A", group, 80, null);
                    long fourth = engine.Set("A", group, null, true);
                    Assert(first < second && second < third && third < fourth, "Sequence order");
                    release.Set();
                    WaitUntil(() => engine.Latest != null && engine.Latest.Through >= fourth, "Commands not acknowledged");
                    lock (batches)
                    {
                        MixerCommand[] writes = batches.SelectMany(b => b).ToArray();
                        Assert(writes.Length == 2 && writes[0].Volume == 80 && writes[1].Mute == true,
                            "Coalescing retains latest volume plus independent mute");
                    }
                    engine.Dispose();
                    Assert(engine.Set("A", group, 50, null) == 0, "Closed worker accepted a write.");
                }
                finally { release.Set(); engine.Dispose(); }
            }
            Console.WriteLine("PASS: worker coalescing, sequence readback and close guard.");
        }

        private static void ReadNative()
        {
            // Explicit optional read-only diagnostic on Windows; no levels are modified.
            using (var engine = new MixerEngine())
            {
                WaitUntil(() => engine.Latest != null, "Native mixer returned no snapshot.");
                MixerSnapshot s = engine.Latest;
                Assert(s.EndpointId != null && s.Master != null, s.Message ?? "No default playback endpoint.");
                Console.WriteLine("Default output: " + s.EndpointName + " | master " + s.Master.VolumeText);
                foreach (MixerGroup app in s.Apps)
                    Console.WriteLine("  " + app.Name + ": " + app.VolumeText + " | " + app.Detail);
                if (s.Message != null) Console.WriteLine(s.Message);
                Console.WriteLine("PASS: native Windows read-only master/session snapshot.");
            }
        }

        private static int Main(string[] args)
        {
            try
            {
                MixerGroup group = TestGroupsAndRouting();
                TestWorker(group);
                if (args.Length > 0 && args[0] == "native") ReadNative();
                return 0;
            }
            catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        }
    }
}

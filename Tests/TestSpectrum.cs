using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;

namespace SBAB
{
    internal static class TestSpectrum
    {
        private static void Check(bool result, string message)
        {
            if (!result) throw new Exception(message);
        }

        private static byte[] ToneBlock(int rate, int index, double frequency, double amplitude, bool rightOnly)
        {
            int frames = rate / 50;
            var block = new byte[frames * 4];
            for (int frame = 0; frame < frames; frame++)
            {
                short value = (short)Math.Round(32767 * amplitude * Math.Sin(
                    2 * Math.PI * frequency * (index * frames + frame) / rate));
                int offset = 4 * frame + (rightOnly ? 2 : 0);
                block[offset] = (byte)value;
                block[offset + 1] = (byte)(value >> 8);
            }
            return block;
        }

        private static void CheckTone(PlaybackFrame frame, double hz, double peakDb)
        {
            Check(frame != null && frame.Spectrum != null, "Spectrum available");
            Check(Math.Abs(frame.Peak - peakDb) < .3, "Correct PCM sample peak: " + frame.Peak);
            int largest = 0;
            for (int i = 1; i < frame.Spectrum.Length; i++)
                if (frame.Spectrum[i] > frame.Spectrum[largest]) largest = i;
            double center = SpectrumAnalyzer.Frequency(largest);
            Check(Math.Abs(Math.Log(center / hz)) < .20, "Expected FFT tone frequency, got " + center);
            Check(frame.Spectrum[largest] > peakDb - 3, "FFT tone energy follows gain");
        }

        private static void CheckPcm(int rate)
        {
            const double hz = 1000;
            foreach (bool right in new[] { false, true })
            {
                var analyzer = new SpectrumAnalyzer(2, rate);
                int blocks = Math.Max(6, (int)Math.Ceiling(4096.0 / (rate / 50)) + 1);
                for (int i = 0; i < blocks; i++)
                    PhoneSpectrumTap.AnalyzeBlock(analyzer, ToneBlock(rate, i, hz, .5, right));
                float peak;
                var frame = new PlaybackFrame(analyzer.Snapshot(out peak), peak, null);
                CheckTone(frame, hz, 20 * Math.Log10(.5));
                analyzer.Clear();
                float[] values = analyzer.Snapshot(out peak);
                Check(values == null && peak == SpectrumAnalyzer.PeakFloor, "Clear resets FFT and peak");
            }
        }

        private static void CheckBoundedTap()
        {
            var tap = new PhoneSpectrumTap(48000);
            tap.Publish(new byte[4]);
            Check(tap.Depth == 0, "Disabled tap does not gather PCM.");
            tap.SetEnabled(true);
            for (int i = 0; i < PhoneSpectrumTap.Capacity + 3; i++)
                tap.Publish(new byte[] { (byte)i, 0, 0, 0 });
            Check(tap.Depth == PhoneSpectrumTap.Capacity, "Bounded tap");
            bool gap;
            byte[] block = tap.Take(out gap);
            Check(gap && block[0] == 3, "Discard oldest visualization blocks, mark discontinuity");
            block = tap.Take(out gap);
            Check(!gap && block[0] == 4, "Remaining sequence intact");
            tap.SetEnabled(false);
            Check(tap.Depth == 0, "Stop releases all visualization blocks.");
            tap.Publish(new byte[4]);
            Check(tap.Depth == 0, "No PCM retained when disabled");
        }

        private static void WaitFor(Func<bool> condition, string message)
        {
            var clock = Stopwatch.StartNew();
            while (clock.ElapsedMilliseconds < 4000)
            {
                if (condition()) return;
                Thread.Sleep(10);
            }
            throw new Exception(message);
        }

        private static void CheckMonitor()
        {
            using (var monitor = new PlaybackMonitor())
            {
                var first = new PhoneSpectrumTap(48000);
                Check(monitor.SelectPhone(first), "First phone connected");
                Check(!monitor.SelectPhone(first), "Same tap does not restart analysis");
                for (int i = 0; i < 8; i++) first.Publish(ToneBlock(48000, i, 1000, .5, true));
                PlaybackFrame firstFrame = null;
                WaitFor(() => {
                    var frame = monitor.Latest;
                    if (frame == null || frame.Spectrum == null || frame.Peak <= -10 || frame.Spectrum.Max() <= -9) return false;
                    firstFrame = frame;
                    return true;
                }, "First phone PCM was not analyzed");
                CheckTone(firstFrame, 1000, 20 * Math.Log10(.5));
                WaitFor(() => {
                    var frame = monitor.Latest;
                    return frame != null && frame.Spectrum == null && frame.Status == "Waiting for PCM";
                }, "Stale visualization not cleared when PCM stops");

                var second = new PhoneSpectrumTap(48000);
                Check(monitor.SelectPhone(second), "Reconnect selects new tap");
                first.Publish(new byte[4]);
                Check(first.Depth == 0, "Old tap no longer retaining blocks");
                for (int i = 0; i < 8; i++) second.Publish(ToneBlock(48000, i, 2000, .25, false));
                PlaybackFrame secondFrame = null;
                WaitFor(() => {
                    var frame = monitor.Latest;
                    if (frame == null || frame.Spectrum == null || frame.Peak <= -16 || frame.Spectrum.Max() <= -15) return false;
                    secondFrame = frame;
                    return true;
                }, "New phone PCM was not analyzed");
                CheckTone(secondFrame, 2000, 20 * Math.Log10(.25));
                Check(monitor.Select(null) && monitor.Latest == null, "Monitoring off clears current source");
                second.Publish(new byte[4]);
                Check(second.Depth == 0, "Monitoring off disables PCM tap");
            }
        }

        private static void Main()
        {
            foreach (int rate in new[] { 8000, 44100, 48000, 96000 })
                CheckPcm(rate);
            CheckBoundedTap();
            var phone = new PhoneSpectrumTap(48000);
            Check(SpectrumRouting.UsePhone(true, false, phone), "Auto uses connected phone");
            Check(!SpectrumRouting.UsePhone(true, true, phone), "Manual EQ target overrides phone");
            Check(!SpectrumRouting.UsePhone(false, false, phone), "Monitor disabled");
            Check(SpectrumRouting.LocalEndpoint(true, false, "default", "eq") == "default", "Auto uses Windows default");
            Check(SpectrumRouting.LocalEndpoint(true, false, null, "eq") == "eq", "Auto falls back to selected EQ endpoint");
            Check(SpectrumRouting.LocalEndpoint(true, true, "default", "eq") == "eq", "Manual uses EQ target");
            Check(SpectrumRouting.LocalEndpoint(false, false, "default", "eq") == null, "Disabled local monitor");
            CheckMonitor();
            Console.WriteLine("PASS: stereo PCM FFT, peak, bounded tap, source routing, phone reconnect and idle cleanup.");
        }
    }
}

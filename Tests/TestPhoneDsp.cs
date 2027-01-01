using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace SBAB
{
    internal static class TestPhoneDsp
    {
        private static void Check(bool result, string message)
        {
            if (!result) throw new Exception(message);
        }

        private static void Close(double actual, double expected, double tolerance, string message)
        {
            Check(Math.Abs(actual - expected) <= tolerance, message + ": got " + actual + ", expected " + expected);
        }

        private static EqSettings Settings()
        {
            return new EqSettings { Bypass = false };
        }

        private static PhoneStreamDsp Create(EqSettings tuning, int rate)
        {
            var dsp = new PhoneStreamDsp(rate);
            dsp.SetTuning(PhoneTuning.FromEq(tuning));
            return dsp;
        }

        private static void Sample(PhoneStreamDsp dsp, float inputLeft, float inputRight, double leftExpected, double rightExpected)
        {
            dsp.Process(ref inputLeft, ref inputRight);
            Close(inputLeft, leftExpected, 1e-6, "Left");
            Close(inputRight, rightExpected, 1e-6, "Right");
        }

        private static double Tone(EqSettings tuning, int rate, double hz)
        {
            var dsp = Create(tuning, rate);
            double power = 0;
            int count = rate * 2;
            for (int i = 0; i < count; i++)
            {
                float l = (float)(0.1 * Math.Sin(i * hz * 2 * Math.PI / rate)), r = 0;
                dsp.Process(ref l, ref r);
                Check(!float.IsNaN(l) && !float.IsInfinity(l) && r == 0, "Stable independent channels");
                if (i >= rate) power += l * l;
            }
            return 20 * Math.Log10(Math.Sqrt(power / rate) / (0.1 / Math.Sqrt(2)));
        }

        private static WaveMixFormat MakeFormat(int channels, int rate)
        {
            IntPtr format = Marshal.AllocHGlobal(18);
            try
            {
                Marshal.WriteInt16(format, 0, 3); // IEEE float
                Marshal.WriteInt16(format, 2, (short)channels);
                Marshal.WriteInt32(format, 4, rate);
                Marshal.WriteInt32(format, 8, channels * rate * 4);
                Marshal.WriteInt16(format, 12, (short)(channels * 4));
                Marshal.WriteInt16(format, 14, 32);
                Marshal.WriteInt16(format, 16, 0);
                return new WaveMixFormat(format);
            }
            finally { Marshal.FreeHGlobal(format); }
        }

        private static void CheckPcm(PhoneTuning tuning, int channels, float left, float right, short expectedL, short expectedR)
        {
            const int rate = 48000;
            var format = MakeFormat(channels, rate);
            var queue = new PhonePcmQueue(() => tuning);
            queue.Configure(format);
            int frames = rate / 50;
            byte[] input = new byte[frames * channels * 4];
            byte[] l = BitConverter.GetBytes(left), r = BitConverter.GetBytes(right);
            for (int i = 0; i < frames; i++)
            {
                Buffer.BlockCopy(l, 0, input, i * channels * 4, 4);
                if (channels == 2) Buffer.BlockCopy(r, 0, input, i * channels * 4 + 4, 4);
            }
            queue.Add(format, input, frames, false);
            byte[] pcm = queue.Take();
            Check(pcm.Length == frames * 4 && queue.Depth == 0, "20 ms block size");
            for (int i = 0; i < frames; i++)
                Check(BitConverter.ToInt16(pcm, i * 4) == expectedL && BitConverter.ToInt16(pcm, i * 4 + 2) == expectedR,
                    "PCM contains the processed stereo samples");
            queue.Add(format, new byte[0], frames, true);
            pcm = queue.Take();
            foreach (byte value in pcm) Check(value == 0, "Silence for routing-only settings.");
        }

        private static void EffectsAndLimiter()
        {
            const int rate = 48000;
            var settings = Settings();
            settings.Space = SpaceMode.Echo;
            settings.SpaceAmount = 100;
            var dsp = Create(settings, rate);
            Sample(dsp, 1, 0, 0.2, 0);
            for (int i = 1; i < rate / 4; i++) Sample(dsp, 0, 0, 0, 0);
            Sample(dsp, 0, 0, .374, .066); // 250 ms first echo, same taps as desktop.
            for (int i = rate / 4 + 1; i < rate / 2; i++) Sample(dsp, 0, 0, 0, 0);
            Sample(dsp, 0, 0, .0624, .1456); // 500 ms reflection with crossfeed.

            // Changes to amount, EQ or balance must not erase an ongoing echo.
            settings.SpaceAmount = 25;
            dsp = Create(settings, rate);
            Sample(dsp, 1, 0, .8, 0);
            for (int i = 1; i < rate / 10; i++) Sample(dsp, 0, 0, 0, 0);
            settings.SpaceAmount = 100;
            settings.Balance = 50;
            dsp.SetTuning(PhoneTuning.FromEq(settings));
            for (int i = rate / 10; i < rate / 4; i++) Sample(dsp, 0, 0, 0, 0);
            Sample(dsp, 0, 0, .187, .066);

            settings = Settings();
            settings.SpaceAmount = 100;
            foreach (var mode in new[] { SpaceMode.Hallway, SpaceMode.Amphitheater })
            {
                settings.Space = mode;
                int first = (mode == SpaceMode.Hallway ? 21 : 45) * rate / 1000;
                dsp = Create(settings, rate);
                Sample(dsp, 1, 0, .2, 0);
                for (int i = 1; i < first; i++) Sample(dsp, 0, 0, 0, 0);
                Sample(dsp, 0, 0, .8 * .55 * .26 * .7, 0);
                // Feed both channels and exercise the recursive tails for every supported test rate.
                foreach (int nativeRate in new[] { 8000, 44100, 48000, 96000 })
                {
                    dsp = Create(settings, nativeRate);
                    double tailPower = 0;
                    for (int i = 0; i < nativeRate * 3; i++)
                    {
                        float l = i == 0 ? 1 : 0, r = 0;
                        dsp.Process(ref l, ref r);
                        Check(!float.IsNaN(l) && !float.IsInfinity(l) && Math.Abs(l) <= 1.001f &&
                            !float.IsNaN(r) && !float.IsInfinity(r) && Math.Abs(r) <= 1.001f, "Stable effect tail");
                        if (i > 0) tailPower += Math.Abs(l) + Math.Abs(r);
                    }
                    Check(tailPower > 0.2, "Effect generated a measurable tail");
                }
            }

            // Stereo-linked limiter and smooth release independent of the desktop add-on.
            settings = Settings();
            settings.Limiter = true;
            dsp = Create(settings, rate);
            Sample(dsp, 1, .5f, PhonePeakLimiter.Ceiling, PhonePeakLimiter.Ceiling / 2);
            Close(dsp.LimiterGain, PhonePeakLimiter.Ceiling, 1e-6, "Limiter gain");
            for (int i = 0; i < rate / 10; i++)
            {
                float l = .1f, r = -.1f;
                dsp.Process(ref l, ref r);
            }
            Check(dsp.LimiterGain > PhonePeakLimiter.Ceiling && dsp.LimiterGain < 1, "Limiter 100 ms recovery");
            settings.Space = SpaceMode.Echo;
            settings.SpaceAmount = 25;
            settings.Mono = true;
            dsp.SetTuning(PhoneTuning.FromEq(settings));
            for (int i = 0; i < rate / 8; i++)
            {
                float l = 2, r = 1;
                dsp.Process(ref l, ref r);
                Check(Math.Abs(l) <= PhonePeakLimiter.Ceiling + 1e-6 && Math.Abs(r) <= PhonePeakLimiter.Ceiling + 1e-6,
                    "Limiter stays last even during edits");
            }

            // Check emitted PCM and the independent sender reduction meter.
            settings = Settings();
            settings.Limiter = true;
            var format = MakeFormat(2, rate);
            var queue = new PhonePcmQueue(() => PhoneTuning.FromEq(settings));
            queue.Configure(format);
            byte[] samples = new byte[rate / 50 * 8];
            for (int i = 0; i < rate / 50; i++)
            {
                Buffer.BlockCopy(BitConverter.GetBytes(1f), 0, samples, i * 8, 4);
                Buffer.BlockCopy(BitConverter.GetBytes(.5f), 0, samples, i * 8 + 4, 4);
            }
            queue.Add(format, samples, rate / 50, false);
            byte[] pcm = queue.Take();
            short expectedL = PhonePcmQueue.Quantize(PhonePeakLimiter.Ceiling);
            short expectedR = PhonePcmQueue.Quantize(PhonePeakLimiter.Ceiling / 2);
            for (int i = 0; i < pcm.Length; i += 4)
                Check(BitConverter.ToInt16(pcm, i) == expectedL && BitConverter.ToInt16(pcm, i+2) == expectedR, "Limited wire PCM");
            Close(queue.ReadPeakReductionDb(), 1, .1, "Stream reduction meter");
            Close(queue.ReadPeakReductionDb(), 0, .001, "Reduction meter resets between reads");

            settings.Space = SpaceMode.Hallway;
            settings.SpaceAmount = 100;
            settings.Bypass = true;
            CheckPcm(PhoneTuning.FromEq(settings), 2, .5f, -.25f, 16384, -8192);
            Console.WriteLine("PASS: phone FX timings, preserved tails, linked limiter/ceiling, PCM, independent reduction meter and bypass.");
        }

        private static void ExpandedEffects()
        {
            var modes = new[] { SpaceMode.ConcertHall, SpaceMode.StudioRoom, SpaceMode.Cathedral };
            int[] firstMs = { 32, 6, 61 };
            float[] mixes = { .8f, .4f, .8f };
            foreach (int rate in new[] { 8000, 44100, 48000, 96000 })
            {
                for (int mode = 0; mode < modes.Length; mode++)
                {
                    var settings = Settings();
                    settings.Space = modes[mode];
                    settings.SpaceAmount = 100;
                    var dsp = Create(settings, rate);
                    float mix = mixes[mode];
                    int first = (int)(firstMs[mode] * rate / 1000f + .5f);
                    Sample(dsp, 1, 0, 1 - mix, 0);
                    for (int i = 1; i < first; i++) Sample(dsp, 0, 0, 0, 0);
                    Sample(dsp, 0, 0, mix * .55 * .26 * .7, 0);
                    double late = 0;
                    for (int i = first + 1; i < rate * 5; i++)
                    {
                        float l = 0, r = 0;
                        dsp.Process(ref l, ref r);
                        Check(Math.Abs(l) <= 1.001f && Math.Abs(r) <= 1.001f, "Finite, bounded expanded effect");
                        if (i >= rate / 2) late += Math.Abs(l) + Math.Abs(r);
                    }
                    if (modes[mode] == SpaceMode.StudioRoom) Check(late < .001, "Studio tail is short");
                    else if (modes[mode] == SpaceMode.Cathedral) Check(late > .01, "Cathedral tail is long");

                    // Verify the actual PCM queue emits the immediate and reflected samples.
                    var tuning = PhoneTuning.FromEq(settings);
                    var format = MakeFormat(2, rate);
                    var queue = new PhonePcmQueue(() => tuning);
                    queue.Configure(format);
                    int frames = rate / 50;
                    for (int offset = 0; offset <= first; offset += frames)
                    {
                        byte[] source = new byte[frames * 8];
                        if (offset == 0) Buffer.BlockCopy(BitConverter.GetBytes(1f), 0, source, 0, 4);
                        queue.Add(format, source, frames, false);
                        byte[] pcm = queue.Take();
                        Check(pcm != null && pcm.Length == frames * 4, "Expanded PCM frame count");
                        if (offset == 0)
                            Check(Math.Abs(BitConverter.ToInt16(pcm, 0) - PhonePcmQueue.Quantize(1 - mix)) <= 1, "Dry sample on wire");
                        if (first >= offset && first < offset + frames)
                            Check(Math.Abs(BitConverter.ToInt16(pcm, (first - offset) * 4) -
                                PhonePcmQueue.Quantize(mix * .55f * .26f * .7f)) <= 1, "Reflection on wire");
                    }

                    settings.Bypass = true;
                    Sample(Create(settings, rate), .5f, -.25f, .5, -.25);
                }

                var width = Settings();
                width.Space = SpaceMode.StereoWidth;
                foreach (int amount in new[] { 0, 25, 100 })
                {
                    width.SpaceAmount = amount;
                    float midScale = 1 - .005f * amount;
                    var dsp = Create(width, rate);
                    Sample(dsp, .5f, .5f, .5 * midScale, .5 * midScale);
                    Sample(dsp, .8f, -.8f, .8, -.8);
                    Sample(dsp, 1, 0, .5 * (midScale + 1), .5 * (midScale - 1));
                }
                width.SpaceAmount = 100;
                width.Mono = true;
                Sample(Create(width, rate), 1, 0, .25, .25);
                width.Mono = false;
                width.Limiter = true;
                Sample(Create(width, rate), 1, -1, PhonePeakLimiter.Ceiling, -PhonePeakLimiter.Ceiling);
            }

            var selected = Settings();
            selected.Space = SpaceMode.StereoWidth;
            selected.SpaceAmount = 100;
            CheckPcm(PhoneTuning.FromEq(selected), 2, .5f, 0, 12288, -4096);
            selected.SpaceAmount = 0;
            CheckPcm(PhoneTuning.FromEq(selected), 2, .5f, 0, 16384, 0);
            selected.SpaceAmount = 100;
            var transition = Create(selected, 48000);
            selected.Space = SpaceMode.ConcertHall;
            transition.SetTuning(PhoneTuning.FromEq(selected));
            for (int i = 0; i < 48000 / 10; i++)
            {
                float l = .5f, r = -.5f;
                transition.Process(ref l, ref r);
                Check(Math.Abs(l) <= 1 && Math.Abs(r) <= 1, "Expanded mode crossfade remains bounded");
            }
            Console.WriteLine("PASS: expanded phone reflection timings, distinct tails, mid/side width, transport PCM, bypass, mono, limiter and transitions.");
        }

        private static void Main()
        {
            const int rate = 48000;
            var settings = Settings();
            Sample(Create(settings, rate), 0.5f, 0.25f, 0.5, 0.25);
            CheckPcm(PhoneTuning.Raw, 2, 0.5f, -0.25f, 16384, -8192);
            settings.Balance = -100;
            Sample(Create(settings, rate), 0.5f, 0.25f, 0.5, 0);
            CheckPcm(PhoneTuning.FromEq(settings), 2, 0.5f, -0.25f, 16384, 0);
            settings.Balance = 100;
            CheckPcm(PhoneTuning.FromEq(settings), 2, 0.5f, -0.25f, 0, -8192);
            CheckPcm(PhoneTuning.FromEq(settings), 1, 0.5f, 0, 0, 16384);
            settings.Balance = 0;
            settings.Mono = true;
            CheckPcm(PhoneTuning.FromEq(settings), 2, 0.5f, 0, 8192, 8192);
            Sample(Create(settings, rate), 0.5f, -0.5f, 0, 0);
            settings.Balance = -50;
            Sample(Create(settings, rate), 0.5f, 0, 0.25, 0.125);
            settings.Bypass = true;
            CheckPcm(PhoneTuning.FromEq(settings), 2, 0.5f, -0.25f, 16384, -8192);
            settings = Settings();
            settings.Trim = -12;
            Sample(Create(settings, rate), 0.5f, 0.25f, 0.5 * Math.Pow(10, -12 / 20.0), 0.25 * Math.Pow(10, -12 / 20.0));

            // Flat gains must be uniform, not cumulative; existing negative preamp makes positive flat unity.
            settings = Settings();
            for (int i = 0; i < settings.Bands.Length; i++) settings.Bands[i] = 12;
            Sample(Create(settings, rate), 0.5f, -0.25f, 0.5, -0.25);
            settings = Settings();
            settings.Tones[0] = 6;
            foreach (int nativeRate in new[] { 8000, 44100, 48000, 96000 })
            {
                double bass = Tone(settings, nativeRate, 45);
                double treble = Tone(settings, nativeRate, 2500);
                Check(bass - treble > 4, "Highly audible bass tone difference at " + nativeRate);
            }
            settings = Settings();
            settings.Tones[3] = 6;
            Check(Tone(settings, rate, 14000) - Tone(settings, rate, 250) > 4, "Treble tone difference.");

            // Stress every filter, including Nyquist truncation and coefficient stability.
            settings = Settings();
            for (int i = 0; i < settings.Bands.Length; i++) settings.Bands[i] = i % 2 == 0 ? 12 : -12;
            for (int i = 0; i < settings.Tones.Length; i++) settings.Tones[i] = 6;
            foreach (int nativeRate in new[] { 8000, 44100, 48000, 96000 })
            {
                var dsp = Create(settings, nativeRate);
                var clock = Stopwatch.StartNew();
                Random random = new Random(140);
                for (int i = 0; i < nativeRate * 2; i++)
                {
                    float l = (float)(random.NextDouble() * 2 - 1), r = -l;
                    dsp.Process(ref l, ref r);
                    Check(!float.IsNaN(l) && !float.IsInfinity(l) && Math.Abs(l) < 10 && Math.Abs(l + r) < 1e-5, "Stress: finite independent filters.");
                }
                Console.WriteLine(nativeRate + " Hz two-second stress input: " + clock.ElapsedMilliseconds + " ms processing/test time");
            }

            settings = Settings();
            var transition = Create(settings, rate);
            settings.Balance = 100;
            transition.SetTuning(PhoneTuning.FromEq(settings));
            float first = 0.5f, second = 0.5f;
            transition.Process(ref first, ref second);
            Check(first > 0.49f && first < 0.5f && second == 0.5f, "No abrupt balance change.");
            for (int i = 1; i < rate / 25; i++)
            {
                first = second = 0.5f;
                transition.Process(ref first, ref second);
            }
            Sample(transition, 0.5f, 0.5f, 0, 0.5);
            transition.SetTuning(PhoneTuning.Raw);
            for (int i = 0; i < rate / 25; i++)
            {
                first = second = 0.5f;
                transition.Process(ref first, ref second);
            }
            Sample(transition, 0.5f, 0.5f, 0.5, 0.5);
            Console.WriteLine("PASS: sender PCM, raw and mono capture, stereo balance and mono, gain, EQ response, stability, live transition.");
            EffectsAndLimiter();
            ExpandedEffects();
        }
    }
}

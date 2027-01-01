using System;

namespace SBAB
{
    internal sealed class SpectrumAnalyzer
    {
        internal const int Points = 56;
        internal const float PeakFloor = -96f;
        internal const float SpectrumFloor = -84f;
        private const int Size = 4096;

        private readonly float[][] history;
        private readonly int[] firstBin = new int[Points];
        private readonly int[] lastBin = new int[Points];
        private readonly double[] window = new double[Size];
        private readonly double[] real = new double[Size];
        private readonly double[] imaginary = new double[Size];
        private readonly double[] cosines = new double[Size / 2];
        private readonly double[] sines = new double[Size / 2];
        private readonly int[] bitReverse = new int[Size];
        private readonly double amplitudeScale;
        private int cursor;
        private int accumulated;
        private float peak;

        public SpectrumAnalyzer(int channels, int sampleRate)
        {
            history = new float[channels][];
            for (int channel = 0; channel < channels; channel++)
                history[channel] = new float[Size];

            double sum = 0;
            for (int index = 0; index < Size; index++)
            {
                window[index] = 0.5 - 0.5 * Math.Cos(2 * Math.PI * index / (Size - 1));
                sum += window[index];
                bitReverse[index] = (bitReverse[index >> 1] >> 1) | ((index & 1) * (Size >> 1));
            }
            amplitudeScale = 2 / sum;
            for (int index = 0; index < cosines.Length; index++)
            {
                double phase = -2 * Math.PI * index / Size;
                cosines[index] = Math.Cos(phase);
                sines[index] = Math.Sin(phase);
            }

            double hzPerBin = (double)sampleRate / Size;
            for (int index = 0; index < Points; index++)
            {
                double center = Frequency(index);
                double low = Frequency(Math.Max(0, index - 0.5));
                double high = Frequency(Math.Min(Points - 1, index + 0.5));
                if (center >= sampleRate / 2.0)
                {
                    firstBin[index] = 1;
                    lastBin[index] = 0;
                    continue;
                }
                firstBin[index] = Math.Max(1, (int)Math.Ceiling(low / hzPerBin));
                lastBin[index] = Math.Min(Size / 2 - 1, (int)Math.Floor(high / hzPerBin));
                if (firstBin[index] > lastBin[index])
                    firstBin[index] = lastBin[index] = Math.Min(Size / 2 - 1, Math.Max(1, (int)Math.Round(center / hzPerBin)));
            }
        }

        internal static double Frequency(double index)
        {
            int[] frequencies = EqSettings.Frequencies;
            return frequencies[0] * Math.Pow((double)frequencies[frequencies.Length - 1] / frequencies[0], index / (Points - 1));
        }

        internal void SetSample(int channel, float sample)
        {
            if (float.IsNaN(sample) || float.IsInfinity(sample)) sample = 0;
            history[channel][cursor] = sample;
            peak = Math.Max(peak, Math.Abs(sample));
        }

        internal void Advance()
        {
            cursor = (cursor + 1) & (Size - 1);
            accumulated = Math.Min(Size, accumulated + 1);
        }

        internal void Clear()
        {
            foreach (float[] samples in history) Array.Clear(samples, 0, samples.Length);
            cursor = accumulated = 0;
            peak = 0;
        }

        internal float[] Snapshot(out float peakDb)
        {
            peakDb = peak > 0 ? Math.Max(PeakFloor, 20f * (float)Math.Log10(peak)) : PeakFloor;
            peak = 0;
            if (accumulated == 0) return null;

            var power = new double[Points];
            foreach (float[] samples in history)
            {
                for (int index = 0; index < Size; index++)
                {
                    real[bitReverse[index]] = samples[(cursor + index) & (Size - 1)] * window[index];
                    imaginary[bitReverse[index]] = 0;
                }
                Transform();
                for (int band = 0; band < Points; band++)
                {
                    for (int bin = firstBin[band]; bin <= lastBin[band]; bin++)
                    {
                        double binPower = real[bin] * real[bin] + imaginary[bin] * imaginary[bin];
                        power[band] = Math.Max(power[band], binPower);
                    }
                }
            }

            var result = new float[Points];
            double scale = amplitudeScale * amplitudeScale;
            for (int band = 0; band < Points; band++)
                result[band] = power[band] > 0
                    ? Math.Max(SpectrumFloor, (float)(10 * Math.Log10(power[band] * scale)))
                    : SpectrumFloor;
            return result;
        }

        private void Transform()
        {
            for (int length = 2; length <= Size; length *= 2)
            {
                int half = length / 2;
                int stride = Size / length;
                for (int block = 0; block < Size; block += length)
                {
                    for (int index = 0; index < half; index++)
                    {
                        int a = block + index;
                        int b = a + half;
                        int angle = index * stride;
                        double re = real[b] * cosines[angle] - imaginary[b] * sines[angle];
                        double im = real[b] * sines[angle] + imaginary[b] * cosines[angle];
                        real[b] = real[a] - re;
                        imaginary[b] = imaginary[a] - im;
                        real[a] += re;
                        imaginary[a] += im;
                    }
                }
            }
        }
    }
}

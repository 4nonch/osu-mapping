// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Threading.Tasks;

namespace osu.Game.Audio.BeatDetection
{
    /// <summary>
    /// The Beat This! model input (port of Beat This! LogMelSpect): torchaudio MelSpectrogram (power 1, normalized "frame_length", centred with reflect padding,
    /// periodic Hann window) of 22050 Hz mono audio, then log(1 + 1000 x).
    /// </summary>
    public class LogMelSpectrogram
    {
        public const int SAMPLE_RATE = 22050;
        public const int HOP_LENGTH = 441;
        public const int FFT_SIZE = 1024;
        public const int FREQUENCY_BINS = FFT_SIZE / 2 + 1;
        public const int MEL_BANDS = 128;

        private readonly float[] filterbank;

        /// <param name="filterbank">Mel filterbank, <see cref="FREQUENCY_BINS"/> x <see cref="MEL_BANDS"/>, row-major.</param>
        public LogMelSpectrogram(float[] filterbank)
        {
            if (filterbank.Length != FREQUENCY_BINS * MEL_BANDS)
                throw new ArgumentException($"The mel filterbank must have {FREQUENCY_BINS} x {MEL_BANDS} values.", nameof(filterbank));

            this.filterbank = filterbank;
        }

        /// <param name="samples">Mono audio at <see cref="SAMPLE_RATE"/>.</param>
        /// <param name="frames">The number of frames.</param>
        /// <returns>Frames x <see cref="MEL_BANDS"/>, row-major, at <see cref="BeatPrediction.FPS"/> frames per second.</returns>
        public float[] Compute(float[] samples, out int frames)
        {
            int length = samples.Length;
            int count = frames = 1 + length / HOP_LENGTH;
            float[] output = new float[count * MEL_BANDS];

            if (length == 0)
                return output;

            double[] window = new double[FFT_SIZE];
            for (int i = 0; i < FFT_SIZE; i++)
                window[i] = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / FFT_SIZE);

            double norm = 1.0 / Math.Sqrt(FFT_SIZE);

            Parallel.For(0, count, () => new FrameBuffers(), (f, _, buffers) =>
            {
                int start = f * HOP_LENGTH - FFT_SIZE / 2;

                for (int i = 0; i < FFT_SIZE; i++)
                {
                    buffers.Real[i] = sampleAt(samples, start + i) * window[i];
                    buffers.Imaginary[i] = 0;
                }

                fft(buffers.Real, buffers.Imaginary);

                Array.Clear(buffers.Mel);

                for (int k = 0; k < FREQUENCY_BINS; k++)
                {
                    double magnitude = Math.Sqrt(buffers.Real[k] * buffers.Real[k] + buffers.Imaginary[k] * buffers.Imaginary[k]) * norm;
                    int row = k * MEL_BANDS;
                    for (int m = 0; m < MEL_BANDS; m++)
                        buffers.Mel[m] += magnitude * filterbank[row + m];
                }

                for (int m = 0; m < MEL_BANDS; m++)
                    output[f * MEL_BANDS + m] = (float)Math.Log(1 + 1000.0 * buffers.Mel[m]);

                return buffers;
            }, _ => { });

            return output;
        }

        /// <summary>
        /// The sample at <paramref name="i"/>, with reflect padding outside the signal.
        /// </summary>
        private static double sampleAt(float[] x, int i)
        {
            int length = x.Length;
            if (i < 0) i = -i;
            if (i >= length) i = 2 * (length - 1) - i;
            return x[Math.Clamp(i, 0, length - 1)];
        }

        /// <summary>
        /// In-place iterative radix-2 FFT.
        /// </summary>
        private static void fft(double[] re, double[] im)
        {
            int n = re.Length;

            for (int i = 1, j = 0; i < n; i++)
            {
                int bit = n >> 1;
                for (; (j & bit) != 0; bit >>= 1)
                    j ^= bit;
                j ^= bit;

                if (i < j)
                {
                    (re[i], re[j]) = (re[j], re[i]);
                    (im[i], im[j]) = (im[j], im[i]);
                }
            }

            for (int len = 2; len <= n; len <<= 1)
            {
                double angle = -2 * Math.PI / len;
                double stepRe = Math.Cos(angle), stepIm = Math.Sin(angle);

                for (int i = 0; i < n; i += len)
                {
                    double wRe = 1, wIm = 0;

                    for (int k = 0; k < len / 2; k++)
                    {
                        int a = i + k, b = i + k + len / 2;
                        double vRe = re[b] * wRe - im[b] * wIm;
                        double vIm = re[b] * wIm + im[b] * wRe;
                        re[b] = re[a] - vRe;
                        im[b] = im[a] - vIm;
                        re[a] += vRe;
                        im[a] += vIm;

                        double nextRe = wRe * stepRe - wIm * stepIm;
                        wIm = wRe * stepIm + wIm * stepRe;
                        wRe = nextRe;
                    }
                }
            }
        }

        private class FrameBuffers
        {
            public readonly double[] Real = new double[FFT_SIZE];
            public readonly double[] Imaginary = new double[FFT_SIZE];
            public readonly double[] Mel = new double[MEL_BANDS];
        }
    }
}

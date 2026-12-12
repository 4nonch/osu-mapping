// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Threading.Tasks;

namespace osu.Game.Audio.BeatDetection.Decoding
{
    public static class Resampler
    {
        /// <summary>
        /// The filter's -6 dB point as a share of the lower Nyquist frequency (10550 Hz for 22050 Hz output).
        /// Together with the filter length and window this matches Beat This!'s (soxr) resampling closely enough for identical red lines.
        /// </summary>
        private const double cutoff_share = 10550.0 / 11025;

        /// <summary>
        /// Filter half-length in samples of the lower rate's period (±128 input samples when halving the rate).
        /// </summary>
        private const int half_length = 64;

        private const double kaiser_beta = 10;

        /// <summary>
        /// Kernel table resolution, in steps per input sample.
        /// </summary>
        private const int table_resolution = 512;

        /// <summary>
        /// Band-limited, zero-phase resampling with a Kaiser-windowed sinc filter: output sample n is at time n / <paramref name="outputRate"/> exactly.
        /// Samples outside the input are taken as 0.
        /// </summary>
        public static float[] Resample(float[] input, int inputRate, int outputRate)
        {
            if (inputRate == outputRate)
                return input;

            double scale = Math.Min(1, (double)outputRate / inputRate);
            double cutoff = 0.5 * scale * cutoff_share; // in cycles per input sample
            int halfWidth = (int)Math.Ceiling(half_length / scale); // in input samples

            double[] kernel = new double[halfWidth * table_resolution + 2];
            double i0Beta = besselI0(kaiser_beta);

            for (int i = 0; i < kernel.Length; i++)
            {
                double t = (double)i / table_resolution;
                double x = t / halfWidth;
                double window = x < 1 ? besselI0(kaiser_beta * Math.Sqrt(1 - x * x)) / i0Beta : 0;
                double sinc = t == 0 ? 1 : Math.Sin(2 * Math.PI * cutoff * t) / (2 * Math.PI * cutoff * t);
                kernel[i] = 2 * cutoff * sinc * window;
            }

            float[] output = new float[(int)((long)input.Length * outputRate / inputRate)];

            Parallel.For(0, (output.Length + 4095) / 4096, block =>
            {
                for (int j = block * 4096; j < Math.Min(output.Length, (block + 1) * 4096); j++)
                {
                    double centre = (double)((long)j * inputRate) / outputRate;
                    int first = Math.Max(0, (int)Math.Ceiling(centre - halfWidth));
                    int last = Math.Min(input.Length - 1, (int)Math.Floor(centre + halfWidth));
                    double sum = 0;

                    for (int i = first; i <= last; i++)
                    {
                        double position = Math.Abs(i - centre) * table_resolution;
                        int index = (int)position;
                        double fraction = position - index;
                        sum += input[i] * (kernel[index] + fraction * (kernel[index + 1] - kernel[index]));
                    }

                    output[j] = (float)sum;
                }
            });

            return output;
        }

        /// <summary>
        /// Modified Bessel function of the first kind, order 0.
        /// </summary>
        private static double besselI0(double x)
        {
            double sum = 1, term = 1;

            for (int k = 1; k < 50; k++)
            {
                term *= x * x / (4.0 * k * k);
                sum += term;
                if (term < sum * 1e-17)
                    break;
            }

            return sum;
        }
    }
}

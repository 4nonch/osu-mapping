// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Globalization;
using System.IO;
using NUnit.Framework;
using osu.Game.Audio.BeatDetection;
using osu.Game.Tests.Resources;

namespace osu.Game.Tests.Audio.BeatDetection
{
    [TestFixture]
    public class LogMelSpectrogramTest
    {
        /// <summary>
        /// One second of two sines and four clicks, through a synthetic filterbank of linearly spaced triangles.
        /// Expected values are given for the frames at the edges, where reflect padding matters, and around the clicks.
        /// </summary>
        [Test]
        public void TestSyntheticSignal()
        {
            float[] samples = new float[LogMelSpectrogram.SAMPLE_RATE];

            for (int i = 0; i < samples.Length; i++)
            {
                double t = i / (double)LogMelSpectrogram.SAMPLE_RATE;
                samples[i] = (float)(0.5 * Math.Sin(2 * Math.PI * 440 * t) + 0.3 * Math.Sin(2 * Math.PI * 3000 * t) + (i % 5512 == 100 ? 1.0 : 0.0));
            }

            float[] filterbank = new float[LogMelSpectrogram.FREQUENCY_BINS * LogMelSpectrogram.MEL_BANDS];

            for (int k = 0; k < LogMelSpectrogram.FREQUENCY_BINS; k++)
            {
                for (int m = 0; m < LogMelSpectrogram.MEL_BANDS; m++)
                    filterbank[k * LogMelSpectrogram.MEL_BANDS + m] = (float)Math.Max(0, 1 - Math.Abs(k - (2 + 4.0 * m)) / 4);
            }

            float[] spect = new LogMelSpectrogram(filterbank).Compute(samples, out int frames);

            Assert.That(frames, Is.EqualTo(51));

            using var stream = TestResources.OpenResource("BeatDetection/spectrogram.tsv");
            using var reader = new StreamReader(stream);

            reader.ReadLine();
            int compared = 0;

            while (reader.ReadLine() is string line)
            {
                string[] parts = line.Split('\t');
                int frame = int.Parse(parts[0], CultureInfo.InvariantCulture);
                int band = int.Parse(parts[1], CultureInfo.InvariantCulture);
                float expected = float.Parse(parts[2], CultureInfo.InvariantCulture);

                Assert.That(spect[frame * LogMelSpectrogram.MEL_BANDS + band], Is.EqualTo(expected).Within(1e-5), $"frame {frame}, band {band}");
                compared++;
            }

            Assert.That(compared, Is.EqualTo(10 * LogMelSpectrogram.MEL_BANDS));
        }

        [Test]
        public void TestEmptyInput()
        {
            float[] spect = new LogMelSpectrogram(new float[LogMelSpectrogram.FREQUENCY_BINS * LogMelSpectrogram.MEL_BANDS]).Compute(Array.Empty<float>(), out int frames);

            Assert.That(frames, Is.EqualTo(1));
            Assert.That(spect, Has.Length.EqualTo(LogMelSpectrogram.MEL_BANDS));
        }
    }
}

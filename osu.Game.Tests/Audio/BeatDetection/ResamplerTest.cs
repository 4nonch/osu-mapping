// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using NUnit.Framework;
using osu.Game.Audio.BeatDetection.Decoding;

namespace osu.Game.Tests.Audio.BeatDetection
{
    [TestFixture]
    public class ResamplerTest
    {
        [TestCase(44100)]
        [TestCase(48000)]
        [TestCase(16000)]
        public void TestSineKeepsFrequencyAndAmplitude(int inputRate)
        {
            const int output_rate = 22050;
            const double frequency = 1000;

            float[] output = Resampler.Resample(sine(frequency, inputRate, 2), inputRate, output_rate);

            Assert.That(output, Has.Length.EqualTo(2 * output_rate));

            // away from the edges, where the filter runs past the input
            for (int i = output_rate / 2; i < output_rate * 3 / 2; i++)
                Assert.That(output[i], Is.EqualTo(0.5 * Math.Sin(2 * Math.PI * frequency * i / output_rate)).Within(1e-3), $"sample {i}");
        }

        [TestCase(44100)]
        [TestCase(48000)]
        public void TestFrequenciesAboveNyquistAreRemoved(int inputRate)
        {
            float[] output = Resampler.Resample(sine(15000, inputRate, 2), inputRate, 22050);

            Assert.That(output.Skip(11025).Take(22050).Max(Math.Abs), Is.LessThan(1e-3));
        }

        [Test]
        public void TestSameRateIsUnchanged()
        {
            float[] input = sine(1000, 22050, 1);
            Assert.That(Resampler.Resample(input, 22050, 22050), Is.SameAs(input));
        }

        private static float[] sine(double frequency, int rate, double seconds) =>
            Enumerable.Range(0, (int)(rate * seconds)).Select(i => (float)(0.5 * Math.Sin(2 * Math.PI * frequency * i / rate))).ToArray();
    }
}

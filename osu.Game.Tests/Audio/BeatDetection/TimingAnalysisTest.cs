// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using NUnit.Framework;
using osu.Game.Audio.BeatDetection;
using osu.Game.Tests.Resources;

namespace osu.Game.Tests.Audio.BeatDetection
{
    /// <summary>
    /// The timing analysis on saved model output and on synthetic input.
    /// </summary>
    [TestFixture]
    public class TimingAnalysisTest
    {
        /// <summary>
        /// The complete output (red lines with their notes, and check-by-ear regions) for saved logits (50 fps) of synthetic click tracks:
        /// D: 120 BPM, 150 BPM from exactly 20.0 s (clicks at 20.0 and 20.4 missed).
        /// t126: 120 to 126 BPM at 20 s. jump: 60 ms phase jump at 20 s. drift: sine-drifting 100 BPM.
        /// </summary>
        [Test]
        public void TestSavedLogitsExactOutput()
        {
            const string unclear = "bar start unclear";

            assertExact(fromResource("D"), new[] { new DetectedRedLine(0, 120, false, unclear), new DetectedRedLine(20000, 150, false, unclear) });
            assertExact(fromResource("jump"), new[] { new DetectedRedLine(1, 120, false, unclear), new DetectedRedLine(20061, 120, false, unclear) });
            assertExact(fromResource("t126"), new[] { new DetectedRedLine(0, 120, false, unclear), new DetectedRedLine(20489, 126, false, unclear) });
            assertExact(fromResource("drift"), new[] { new DetectedRedLine(317, 100, true, "bar start unclear; drifting tempo: grid off by up to 40 ms (raw 99.99 BPM)") },
                "2.1-36.3 (grid off by up to 40 ms)");

            static void assertExact(TimingAnalysisResult result, DetectedRedLine[] lines, params string[] regions)
            {
                Assert.That(result.RedLines, Is.EqualTo(lines));
                Assert.That(result.CheckRegions.Select(formatRegion), Is.EqualTo(regions));
            }
        }

        [Test]
        public void TestEmptyInput()
        {
            expect("empty input", TimingAnalysis.Analyse(new List<double>(), Array.Empty<float>(), Array.Empty<float>()), Array.Empty<Expected>(), "(too few beats)");
        }

        [Test]
        public void TestSilence()
        {
            expect("silence", run(synth(5, new List<double>(), new List<double>())), Array.Empty<Expected>(), "0.0-5.0 (too few beats)");
        }

        [Test]
        public void TestFiveBeats()
        {
            var (b, d) = beats(1, 120, 5, 0);
            expect("5 beats", run(synth(5, b, d)), Array.Empty<Expected>(), "(too few beats)");
        }

        [Test]
        public void TestShortestSection()
        {
            var (b, d) = beats(1, 120, 9, 0);
            expect("9 beats", run(synth(6, b, d)), new[] { new Expected(1000, 120, true, "short section") });
        }

        /// <summary>
        /// The first beat is beat 4 of a bar: the bar start before it would be &lt; 0,
        /// so the red line stays on the first beat and names the first downbeat.
        /// </summary>
        [Test]
        public void TestPickupAtSongStart()
        {
            var (b, d) = beats(1, 120, 60, 1);
            expect("pickup at song start", run(synth(32, b, d)), new[] { new Expected(1000, 120, false, FirstDownbeat: 1500) });
        }

        /// <summary>
        /// Silence before the first beat: the red line moves back to the bar start.
        /// </summary>
        [Test]
        public void TestBarStartBeforeFirstBeat()
        {
            var (b, d) = beats(3, 120, 60, 1);
            expect("bar start before first beat", run(synth(34, b, d)), new[] { new Expected(1500, 120, false) });
        }

        [Test]
        public void TestTempoChangeOnBarStart()
        {
            var (b, d) = beats(0, 120, 40, 0);
            add(b, d, beats(20, 150, 50, 0));
            expect("tempo change on a bar start", run(synth(40.5, b, d)), new[] { new Expected(0, 120, false), new Expected(20000, 150, false) });
        }

        /// <summary>
        /// Tempo change one beat before a bar start: the new tempo's bar start before its first beat would cut off the old tempo's last beats,
        /// so the line stays on the first beat.
        /// </summary>
        [Test]
        public void TestTempoChangeOffBarStart()
        {
            var (b, d) = beats(0, 120, 40, 0);
            add(b, d, beats(20, 150, 50, 1));
            expect("tempo change off a bar start", run(synth(40.5, b, d)), new[] { new Expected(0, 120, false), new Expected(20000, 150, false, FirstDownbeat: 20400) });
        }

        /// <summary>
        /// Three beats before: that bar start (19.6 s) lies between the old tempo's last beat and the new one's first, so the line goes there.
        /// </summary>
        [Test]
        public void TestBarStartBetweenTwoTempos()
        {
            var (b, d) = beats(0, 120, 40, 0);
            add(b, d, beats(20, 150, 50, 3));
            expect("bar start between two tempos", run(synth(40.5, b, d)), new[] { new Expected(0, 120, false), new Expected(19600, 150, false) });
        }

        /// <summary>
        /// The new section's beats are its off-beats (beat logits peak between them).
        /// Placing the line on the beat before its first beat (9.9 s) would put the previous section's last beat (10.0 s) under the new tempo;
        /// the line goes on the off-beat at 10.1 s.
        /// </summary>
        [Test]
        public void TestRedLineAfterPreviousSectionsLastBeat()
        {
            var (b, d) = beats(0.5, 120, 20, 0);
            var on = b.ToList();

            for (int i = 0; i < 40; i++)
            {
                b.Add(10.1 + 0.4 * i);
                on.Add(10.3 + 0.4 * i);
            }

            var p = synth(26.5, on, d);
            expect("red line after previous section's last beat", TimingAnalysis.Analyse(b, p.Beat, p.Downbeat),
                new[] { new Expected(500, 120, false), new Expected(10100, 150, false, "off-beat") });
        }

        /// <summary>
        /// The song starts on an off-beat: the first red line goes half a beat before 0.
        /// </summary>
        [Test]
        public void TestSongStartsOnOffBeat()
        {
            var b = new List<double>();
            var on = new List<double>();

            for (int i = 0; i < 40; i++)
            {
                b.Add(0.01 + 0.4 * i);
                on.Add(0.21 + 0.4 * i);
            }

            var p = synth(16.5, on, new List<double>());
            expect("song starts on an off-beat", TimingAnalysis.Analyse(b, p.Beat, p.Downbeat), new[] { new Expected(-190, 150, false) });
        }

        /// <summary>
        /// Random beats: whatever comes out must be consistent.
        /// </summary>
        [Test]
        public void TestRandomBeats()
        {
            var random = new Random(1);
            var b = new List<double>();
            for (double t = 0.3; t < 60; t += 0.15 + 0.6 * random.NextDouble())
                b.Add(t);

            var p = synth(61, b, new List<double>());
            checkInvariants(TimingAnalysis.Analyse(b, p.Beat, p.Downbeat));
        }

        private static void checkInvariants(TimingAnalysisResult r)
        {
            for (int i = 1; i < r.RedLines.Count; i++)
                Assert.That(r.RedLines[i].Time, Is.GreaterThan(r.RedLines[i - 1].Time), "red lines strictly increasing");

            foreach (var l in r.RedLines)
                Assert.That(l.Bpm, Is.InRange(50, 320), "BPM in range");

            for (int i = 0; i < r.CheckRegions.Count; i++)
            {
                Assert.That(r.CheckRegions[i].From, Is.LessThanOrEqualTo(r.CheckRegions[i].To), "region from <= to");
                if (i > 0)
                    Assert.That(r.CheckRegions[i - 1].From, Is.LessThanOrEqualTo(r.CheckRegions[i].From), "regions sorted");
            }
        }

        private static void expect(string name, TimingAnalysisResult r, Expected[] expected, params string[] regions)
        {
            checkInvariants(r);

            Assert.That(r.RedLines, Has.Count.EqualTo(expected.Length), $"{name}: red line count");

            for (int i = 0; i < expected.Length; i++)
            {
                var l = r.RedLines[i];
                var e = expected[i];
                string at = $"{name} line {i + 1}";

                Assert.That(l.Time, Is.EqualTo(e.Time).Within(2), $"{at}: offset");
                Assert.That(l.Bpm, Is.EqualTo(e.Bpm).Within(1e-9), $"{at}: BPM");
                Assert.That(l.LowConfidence, Is.EqualTo(e.Low), $"{at}: confidence");
                Assert.That(l.Note, Does.Contain(e.Note), $"{at}: note");
                if (e.FirstDownbeat != null)
                    Assert.That(l.FirstDownbeatTime, Is.EqualTo(e.FirstDownbeat).Within(2), $"{at}: first downbeat");
            }

            var formattedRegions = r.CheckRegions.Select(formatRegion).ToList();

            foreach (string want in regions)
                Assert.That(formattedRegions, Has.Some.Contain(want), $"{name}: check region");
        }

        private static string formatRegion(CheckRegion c) => FormattableString.Invariant($"{c.From:0.0}-{c.To:0.0} ({c.Reason})");

        private static TimingAnalysisResult run(BeatPrediction p) => TimingAnalysis.Analyse(p);

        private static TimingAnalysisResult fromResource(string name)
        {
            using var stream = TestResources.OpenResource($"BeatDetection/{name}.logits.tsv");
            using var reader = new StreamReader(stream);

            var beat = new List<float>();
            var down = new List<float>();

            reader.ReadLine();

            while (reader.ReadLine() is string line)
            {
                if (line.Length == 0)
                    continue;

                string[] parts = line.Split('\t');
                beat.Add(float.Parse(parts[1], CultureInfo.InvariantCulture));
                down.Add(float.Parse(parts[2], CultureInfo.InvariantCulture));
            }

            return run(new BeatPrediction(beat.ToArray(), down.ToArray()));
        }

        /// <summary>
        /// Logits for given beat and downbeat times: a 20 ms wide bump peaking at +6, -8 elsewhere.
        /// </summary>
        private static BeatPrediction synth(double duration, List<double> beatTimes, List<double> downbeatTimes)
        {
            float[] curve(List<double> at)
            {
                float[] l = new float[(int)(duration * BeatPrediction.FPS)];
                Array.Fill(l, -8f);

                for (int f = 0; f < l.Length; f++)
                {
                    foreach (double b in at)
                    {
                        double x = (f / BeatPrediction.FPS - b) / 0.02;
                        if (Math.Abs(x) < 5)
                            l[f] = Math.Max(l[f], (float)(-8 + 14 * Math.Exp(-0.5 * x * x)));
                    }
                }

                return l;
            }

            return new BeatPrediction(curve(beatTimes), curve(downbeatTimes));
        }

        /// <summary>
        /// <paramref name="count"/> beats from <paramref name="start"/> at the given BPM; every 4th from beat <paramref name="bar"/> is a downbeat.
        /// </summary>
        private static (List<double> beats, List<double> downbeats) beats(double start, double bpm, int count, int bar)
        {
            var b = new List<double>();
            var d = new List<double>();

            for (int i = 0; i < count; i++)
            {
                b.Add(start + i * 60 / bpm);
                if ((i - bar) % 4 == 0)
                    d.Add(b[^1]);
            }

            return (b, d);
        }

        private static void add(List<double> b, List<double> d, (List<double> beats, List<double> downbeats) more)
        {
            b.AddRange(more.beats);
            d.AddRange(more.downbeats);
        }

        private record Expected(int Time, double Bpm, bool Low, string Note = "", int? FirstDownbeat = null);
    }
}

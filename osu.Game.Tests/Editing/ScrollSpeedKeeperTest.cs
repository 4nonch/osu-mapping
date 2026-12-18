// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Beatmaps.Formats;
using osu.Game.IO;
using osu.Game.Rulesets.Mania;
using osu.Game.Rulesets.Mania.Beatmaps;
using osu.Game.Rulesets.Mania.Objects;
using osu.Game.Screens.Edit.ScrollSpeed;

namespace osu.Game.Tests.Editing
{
    [TestFixture]
    public class ScrollSpeedKeeperTest
    {
        private const double tolerance = 1e-9;

        // Bars of a map with sections at 276, 188 and 138 BPM, compensated by hand to the most common BPM, 276.
        private const double bar_276 = 0;
        private const double bar_188 = 46538;
        private const double bar_138 = 68240;
        private const double bar_138_resync = 82503;
        private const double bar_276_again = 90000;
        private const double last_note = 200000;

        private readonly IScrollSpeedReference reference = new MostCommonBpmReference();

        private ManiaBeatmap beatmap = null!;

        private ControlPointInfo info => beatmap.ControlPointInfo;

        [SetUp]
        public void SetUp()
        {
            beatmap = createBeatmap();

            addBar(bar_276, 276);
            addBar(bar_188, 188, 1.47);
            addBar(bar_138, 138, 2.0);
            // Loading a map drops a green line equal to the previous one, so this re-sync bar has no effect point.
            addBar(bar_138_resync, 138);
            addBar(bar_276_again, 276, 1.0);

            addNote(1000);
            addNote(last_note);

            Assert.That(reference.GetReference(beatmap), Is.EqualTo(276).Within(tolerance));
            Assert.That(effectAt(bar_138_resync), Is.Null);
        }

        #region Expected outcomes

        [Test]
        public void TestBpmChangeKeepsGreenPart()
        {
            var plan = edit(() => setBpm(bar_188, 190));

            Assert.That(effectAt(bar_188)!.ScrollSpeed, Is.EqualTo(1.47 * 188 / 190).Within(tolerance));
            Assert.That(visibleAt(bar_188), Is.EqualTo(1.47 * 188 / 276).Within(tolerance));
            Assert.That(plan.Changes, Has.Count.EqualTo(1));
        }

        [Test]
        public void TestClonedBarRetimed()
        {
            var plan = edit(() => cloneGroup(bar_188, 60000));
            Assert.That(plan.IsEmpty, Is.True, "a cloned green part is left as it is");
            Assert.That(plan.HasRelevantChanges, Is.True);

            edit(() => setBpm(60000, 276));

            Assert.That(effectAt(60000)!.ScrollSpeed, Is.EqualTo(1.47 * 188 / 276).Within(tolerance));
            Assert.That(visibleAt(60000), Is.EqualTo(1.47 * 188 / 276).Within(tolerance));
        }

        [Test]
        public void TestTimingTickedOnLoneGreenLine()
        {
            double slowDown = scrollSpeedFor(0.5, 188);
            info.Add(50000, new EffectControlPoint { ScrollSpeed = slowDown });

            var plan = edit(() => info.GroupAt(50000).Add(new TimingControlPoint { BeatLength = info.TimingPointAt(50000).BeatLength }));
            Assert.That(plan.IsEmpty, Is.True, "the lone green line became the bar's green part");

            edit(() => setBpm(50000, 200));

            Assert.That(effectAt(50000)!.ScrollSpeed, Is.EqualTo(slowDown * 188 / 200).Within(tolerance));
            Assert.That(visibleAt(50000), Is.EqualTo(0.5).Within(tolerance));
        }

        [Test]
        public void TestNewBarInsideSlowDownStartsAtTargetSpeed()
        {
            var plan = edit(() => effectAt(bar_188)!.ScrollSpeed = scrollSpeedFor(0.5, 188));
            Assert.That(plan.IsEmpty, Is.True, "the next bar has its own green part");

            plan = edit(() => addBar(55000, 188));

            Assert.That(plan.Changes.Single(), Is.InstanceOf<ScrollSpeedPlan.AddEffectPoint>());
            Assert.That(effectAt(55000)!.ScrollSpeed, Is.EqualTo(276.0 / 188).Within(tolerance));
            Assert.That(visibleAt(50000), Is.EqualTo(0.5).Within(tolerance));
            Assert.That(visibleAt(55000), Is.EqualTo(1).Within(tolerance));
        }

        [Test]
        public void TestClonedBarInsideSlowDownKeepsIt()
        {
            edit(() => effectAt(bar_188)!.ScrollSpeed = scrollSpeedFor(0.5, 188));

            var plan = edit(() => cloneGroup(bar_188, 55000));

            Assert.That(plan.IsEmpty, Is.True);
            Assert.That(visibleAt(55000), Is.EqualTo(0.5).Within(tolerance));
        }

        [Test]
        public void TestDeleteBarWithGreenPart()
        {
            double visibleOfPreviousBar = visibleAt(bar_188);
            double visibleOfResync = visibleAt(bar_138_resync);

            var plan = edit(() => info.RemoveGroup(info.GroupAt(bar_138)));

            Assert.That(visibleAt(70000), Is.EqualTo(visibleOfPreviousBar).Within(tolerance), "the segment belongs to the previous bar");
            Assert.That(info.EffectPoints.Any(e => e.Time > bar_188 && e.Time < bar_138_resync), Is.False);

            // The re-sync bar had its own green line in the saved map, carried over from the deleted bar. It keeps its speed.
            var add = (ScrollSpeedPlan.AddEffectPoint)plan.Changes.Single();
            Assert.That(add.Time, Is.EqualTo(bar_138_resync));
            Assert.That(add.ScrollSpeed, Is.EqualTo(2.0).Within(tolerance));
            Assert.That(visibleAt(bar_138_resync), Is.EqualTo(visibleOfResync).Within(tolerance));
        }

        [Test]
        public void TestUntickTiming()
        {
            var group = info.GroupAt(bar_138);

            edit(() => group.Remove(group.ControlPoints.OfType<TimingControlPoint>().Single()));

            Assert.That(effectAt(bar_138)!.ScrollSpeed, Is.EqualTo(2.0 * 138 / 188).Within(tolerance));
            Assert.That(visibleAt(bar_138), Is.EqualTo(1).Within(tolerance));
            Assert.That(visibleAt(bar_138_resync), Is.EqualTo(1).Within(tolerance));
        }

        [Test]
        public void TestNudgeAddsNothing()
        {
            var effect = effectAt(bar_188);

            var plan = edit(() => moveGroup(bar_188, bar_188 + 1));

            Assert.That(plan.IsEmpty, Is.True);
            Assert.That(plan.HasRelevantChanges, Is.True);
            Assert.That(effectAt(bar_188 + 1), Is.SameAs(effect), "moving a group keeps its point instances");
        }

        [Test]
        public void TestRetimeBaseSections()
        {
            var plan = edit(() =>
            {
                setBpm(bar_276, 240);
                setBpm(bar_276_again, 240);
            });

            Assert.That(plan.ReferenceChanged, Is.True);
            Assert.That(reference.GetReference(beatmap), Is.EqualTo(240).Within(tolerance));
            Assert.That(effectAt(bar_276), Is.Null);
            Assert.That(effectAt(bar_276_again)!.ScrollSpeed, Is.EqualTo(1));
            Assert.That(effectAt(bar_188)!.ScrollSpeed, Is.EqualTo(1.47 * 240 / 276).Within(tolerance));
            Assert.That(effectAt(bar_138)!.ScrollSpeed, Is.EqualTo(240.0 / 138).Within(tolerance));
            Assert.That(effectAt(bar_138_resync), Is.Null, "the re-sync bar carries the rescaled speed over");
        }

        [Test]
        public void TestRedLinesReplaced()
        {
            double[] barTimes = info.TimingPoints.Select(t => t.Time).ToArray();
            double[] greenTimes = info.EffectPoints.Select(e => e.Time).ToArray();
            var visibleBefore = greenTimes.ToDictionary(t => t, visibleAt);

            // Like "Detect timing": every red line replaced by one with a slightly different time and BPM.
            edit(() =>
            {
                foreach (var timingPoint in info.TimingPoints.ToArray())
                {
                    var group = info.GroupAt(timingPoint.Time);
                    group.Remove(timingPoint);
                    if (group.ControlPoints.Count == 0)
                        info.RemoveGroup(group);

                    info.Add(timingPoint.Time + 5, new TimingControlPoint { BeatLength = timingPoint.BeatLength / 1.01 });
                }
            });

            Assert.That(reference.GetReference(beatmap), Is.EqualTo(276 * 1.01).Within(1e-2));

            // The base is rounded (to 1e-3 ms of beat length), so the BPM ratios change by less than the keeper's tolerance,
            // and such tiny changes are left alone.
            foreach (double time in greenTimes)
                Assert.That(visibleAt(time), Is.EqualTo(visibleBefore[time]).Within(VisibleScrollSpeed.RELATIVE_TOLERANCE * 10), $"green line at {time} keeps its speed");

            foreach (double time in barTimes)
                Assert.That(visibleAt(time + 5), Is.EqualTo(1).Within(VisibleScrollSpeed.RELATIVE_TOLERANCE * 10), $"new bar at {time + 5} runs at target speed");
        }

        [Test]
        public void TestPlacingNotesFlipsBase()
        {
            beatmap = createBeatmap();
            addBar(0, 276);
            addBar(100000, 188, 276.0 / 188);
            addBar(120000, 138, 2.0);
            addNote(1000);
            addNote(150000);

            Assert.That(reference.GetReference(beatmap), Is.EqualTo(276).Within(tolerance));

            var plan = edit(() => addNote(400000));

            Assert.That(plan.ReferenceChanged, Is.True);
            Assert.That(reference.GetReference(beatmap), Is.EqualTo(138).Within(tolerance));
            Assert.That(effectAt(0)!.ScrollSpeed, Is.EqualTo(0.5).Within(tolerance));
            Assert.That(effectAt(100000)!.ScrollSpeed, Is.EqualTo(138.0 / 188).Within(tolerance));
            Assert.That(effectAt(120000)!.ScrollSpeed, Is.EqualTo(1).Within(tolerance));

            foreach (double time in new double[] { 0, 100000, 120000, 300000 })
                Assert.That(visibleAt(time), Is.EqualTo(1).Within(tolerance));
        }

        #endregion

        [Test]
        public void TestBarWithoutGreenPartRetimed()
        {
            addBar(150000, 276);

            edit(() => setBpm(150000, 300));

            // 276 is no longer the fastest BPM, so the base is the rounded beat length's BPM, not exactly 276.
            Assert.That(effectAt(150000)!.ScrollSpeed, Is.EqualTo(reference.GetReference(beatmap) / 300).Within(tolerance));
            Assert.That(visibleAt(150000), Is.EqualTo(1).Within(tolerance));
        }

        [Test]
        public void TestFirstBarRetimed()
        {
            var plan = edit(() => setBpm(bar_276, 250));

            Assert.That(plan.ReferenceChanged, Is.False);
            Assert.That(effectAt(bar_276)!.ScrollSpeed, Is.EqualTo(276.0 / 250).Within(tolerance));
            Assert.That(visibleAt(bar_276), Is.EqualTo(1).Within(tolerance));
        }

        [Test]
        public void TestSlowDownKeptOnBpmChanges()
        {
            edit(() => effectAt(bar_188)!.ScrollSpeed = scrollSpeedFor(0.5, 188));

            edit(() => setBpm(bar_188, 190));
            Assert.That(visibleAt(bar_188), Is.EqualTo(0.5).Within(tolerance), "own BPM changed");

            edit(() => setBpm(bar_276, 250));
            Assert.That(visibleAt(bar_188), Is.EqualTo(0.5).Within(tolerance), "previous bar's BPM changed");
        }

        [Test]
        public void TestSlowDownEndsAtNextBar()
        {
            addBar(150000, 276);

            var plan = edit(() => effectAt(bar_276_again)!.ScrollSpeed = 0.5);

            var add = (ScrollSpeedPlan.AddEffectPoint)plan.Changes.Single();
            Assert.That(add.Time, Is.EqualTo(150000));
            Assert.That(visibleAt(100000), Is.EqualTo(0.5).Within(tolerance));
            Assert.That(visibleAt(150000), Is.EqualTo(1).Within(tolerance));
        }

        [Test]
        public void TestSlowDownEndsAtResyncBar()
        {
            edit(() => effectAt(bar_138)!.ScrollSpeed = scrollSpeedFor(0.5, 138));

            Assert.That(visibleAt(bar_138), Is.EqualTo(0.5).Within(tolerance));
            Assert.That(effectAt(bar_138_resync)!.ScrollSpeed, Is.EqualTo(2.0).Within(tolerance));
            Assert.That(visibleAt(bar_138_resync), Is.EqualTo(1).Within(tolerance));
        }

        [Test]
        public void TestNewKiaiIsCopied()
        {
            effectAt(bar_276_again)!.KiaiMode = true;

            edit(() => addBar(150000, 300));

            Assert.That(effectAt(150000)!.KiaiMode, Is.True);
        }

        [Test]
        public void TestClampedWhenBarIsTooSlow()
        {
            var plan = edit(() => addBar(150000, 20));

            Assert.That(276.0 / 20, Is.GreaterThan(VisibleScrollSpeed.MaxScrollSpeed));
            Assert.That(effectAt(150000)!.ScrollSpeed, Is.EqualTo(VisibleScrollSpeed.MaxScrollSpeed));
            Assert.That(plan.ClampedTimes, Is.EqualTo(new double[] { 150000 }));
        }

        [Test]
        public void TestTimingEditFlipsBase()
        {
            var plan = edit(() => setBpm(bar_276_again, 138));

            Assert.That(plan.ReferenceChanged, Is.True);
            Assert.That(reference.GetReference(beatmap), Is.EqualTo(138).Within(tolerance));
            Assert.That(effectAt(bar_276)!.ScrollSpeed, Is.EqualTo(0.5).Within(tolerance));
            Assert.That(effectAt(bar_188)!.ScrollSpeed, Is.EqualTo(1.47 * 138 / 276).Within(tolerance));
            Assert.That(effectAt(bar_138)!.ScrollSpeed, Is.EqualTo(1).Within(tolerance));
            Assert.That(effectAt(bar_276_again)!.ScrollSpeed, Is.EqualTo(1).Within(tolerance));
        }

        [Test]
        public void TestRebaseTo138()
        {
            double[] times = { bar_276, 20000, bar_188, 50000, bar_138, bar_138_resync, 85000, bar_276_again, 150000 };
            var visibleBefore = times.ToDictionary(t => t, visibleAt);

            var plan = ScrollSpeedKeeper.PlanRebase(beatmap, 276, 138);
            ScrollSpeedKeeper.Apply(beatmap, plan);

            Assert.That(effectAt(bar_276)!.ScrollSpeed, Is.EqualTo(0.5).Within(tolerance));
            Assert.That(effectAt(bar_188)!.ScrollSpeed, Is.EqualTo(1.47 * 138 / 276).Within(tolerance));
            Assert.That(effectAt(bar_138)!.ScrollSpeed, Is.EqualTo(1).Within(tolerance));
            Assert.That(effectAt(bar_138_resync), Is.Null);
            Assert.That(effectAt(bar_276_again)!.ScrollSpeed, Is.EqualTo(0.5).Within(tolerance));

            foreach (double time in times)
                Assert.That(visibleAt(time, 138), Is.EqualTo(visibleBefore[time]).Within(tolerance), $"visible speed at {time}");
        }

        [Test]
        public void TestRebaseTo80Clamps()
        {
            info.Add(20000, new EffectControlPoint { ScrollSpeed = 0.02 });
            addBar(150000, 7);

            var plan = ScrollSpeedKeeper.PlanRebase(beatmap, 276, 80);
            ScrollSpeedKeeper.Apply(beatmap, plan);

            Assert.That(0.02 * 80 / 276, Is.LessThan(VisibleScrollSpeed.MinScrollSpeed));
            Assert.That(effectAt(20000)!.ScrollSpeed, Is.EqualTo(VisibleScrollSpeed.MinScrollSpeed));
            Assert.That(80.0 / 7, Is.GreaterThan(VisibleScrollSpeed.MaxScrollSpeed));
            Assert.That(effectAt(150000)!.ScrollSpeed, Is.EqualTo(VisibleScrollSpeed.MaxScrollSpeed));
            Assert.That(plan.ClampedTimes, Is.EqualTo(new double[] { 20000, 150000 }));
        }

        [Test]
        public void TestTimingFirstNotesLater()
        {
            beatmap = createBeatmap();
            addBar(0, 80);

            edit(() => addBar(30000, 276));

            Assert.That(reference.GetReference(beatmap), Is.EqualTo(80).Within(tolerance), "no notes yet");
            Assert.That(effectAt(30000)!.ScrollSpeed, Is.EqualTo(80.0 / 276).Within(tolerance));

            var plan = edit(() =>
            {
                addNote(1000);
                addNote(120000);
            });

            Assert.That(plan.ReferenceChanged, Is.True);
            Assert.That(reference.GetReference(beatmap), Is.EqualTo(276).Within(tolerance));
            Assert.That(effectAt(0)!.ScrollSpeed, Is.EqualTo(276.0 / 80).Within(tolerance));
            Assert.That(effectAt(30000)!.ScrollSpeed, Is.EqualTo(1).Within(tolerance));
        }

        [Test]
        public void TestResyncBarKeepsSlowDownOnRebase()
        {
            edit(() => effectAt(bar_188)!.ScrollSpeed = scrollSpeedFor(0.5, 188));
            // A re-sync bar of the slow-down, as loaded from a map: its green line equals the previous one, so it has no effect point.
            addBar(55000, 188);

            var plan = ScrollSpeedKeeper.PlanRebase(beatmap, 276, 138);
            ScrollSpeedKeeper.Apply(beatmap, plan);

            Assert.That(effectAt(55000), Is.Null);
            Assert.That(visibleAt(55000, 138), Is.EqualTo(0.5).Within(tolerance));
        }

        [Test]
        public void TestNothingRelevantChanged()
        {
            var plan = edit(() => effectAt(bar_188)!.KiaiMode = true);
            Assert.That(plan.IsEmpty, Is.True);
            Assert.That(plan.HasRelevantChanges, Is.False);

            plan = edit(() => addNote(100000));
            Assert.That(plan.IsEmpty, Is.True);
            Assert.That(plan.HasRelevantChanges, Is.False);
        }

        [Test]
        public void TestSurvivesSaveAndLoad()
        {
            edit(() => effectAt(bar_188)!.ScrollSpeed = scrollSpeedFor(0.5, 188));
            edit(() => cloneGroup(bar_188, 55000));
            edit(() => addBar(150000, 300));

            double[] times = { bar_276, bar_188, 50000, 55000, 60000, bar_138, bar_138_resync, bar_276_again, 150000, 160000 };
            var visibleBefore = times.ToDictionary(t => t, visibleAt);

            var loaded = saveAndLoad(beatmap);

            double loadedReference = VisibleScrollSpeed.BpmFromBeatLength(loaded.GetMostCommonBeatLength());
            Assert.That(loadedReference, Is.EqualTo(reference.GetReference(beatmap)).Within(tolerance));

            foreach (double time in times)
            {
                var loadedInfo = loaded.ControlPointInfo;
                double visible = VisibleScrollSpeed.Visible(loadedInfo.EffectPointAt(time).ScrollSpeed, loadedInfo.TimingPointAt(time).BPM, loadedReference);
                Assert.That(visible, Is.EqualTo(visibleBefore[time]).Within(1e-6), $"visible speed at {time}");
            }

            // The re-sync bar of the slow-down lost its effect point when loading, and still keeps its speed on a rebase.
            Assert.That(loaded.ControlPointInfo.GroupAt(55000).ControlPoints.OfType<EffectControlPoint>(), Is.Empty);

            var plan = ScrollSpeedKeeper.PlanRebase(loaded, 276, 138);
            ScrollSpeedKeeper.Apply(loaded, plan);

            Assert.That(VisibleScrollSpeed.Visible(loaded.ControlPointInfo.EffectPointAt(55000).ScrollSpeed, 188, 138), Is.EqualTo(0.5).Within(1e-6));
        }

        [TestCase(1.0, 276, 276, 1.0)]
        [TestCase(1.47, 188, 276, 1.47 * 188 / 276)]
        [TestCase(2.0, 138, 276, 1.0)]
        public void TestVisible(double scrollSpeed, double bpm, double referenceBpm, double expected)
        {
            Assert.That(VisibleScrollSpeed.Visible(scrollSpeed, bpm, referenceBpm), Is.EqualTo(expected).Within(tolerance));
            Assert.That(VisibleScrollSpeed.ScrollSpeedFor(expected, bpm, referenceBpm), Is.EqualTo(scrollSpeed).Within(tolerance));
        }

        [Test]
        public void TestClamp()
        {
            Assert.That(VisibleScrollSpeed.Clamp(13.8, out bool clamped), Is.EqualTo(10));
            Assert.That(clamped, Is.True);
            Assert.That(VisibleScrollSpeed.Clamp(0.001, out clamped), Is.EqualTo(0.01));
            Assert.That(clamped, Is.True);
            Assert.That(VisibleScrollSpeed.Clamp(1.47, out clamped), Is.EqualTo(1.47));
            Assert.That(clamped, Is.False);
        }

        [Test]
        public void TestSnapshotQueries()
        {
            var snapshot = ScrollSpeedSnapshot.Capture(beatmap, reference);

            Assert.That(snapshot.Reference, Is.EqualTo(276).Within(tolerance));
            Assert.That(snapshot.BpmAt(-1000), Is.EqualTo(276).Within(tolerance), "before the first bar: the first bar's BPM");
            Assert.That(snapshot.BpmAt(bar_188), Is.EqualTo(188).Within(tolerance), "a bar counts at its own time");
            Assert.That(snapshot.ScrollSpeedAt(1000), Is.EqualTo(1));
            Assert.That(snapshot.ScrollSpeedAt(bar_138_resync), Is.EqualTo(2.0));
            Assert.That(snapshot.VisibleAt(bar_138), Is.EqualTo(1).Within(tolerance));
        }

        /// <summary>
        /// Captures the control points, runs <paramref name="change"/>, then plans and applies the changes that keep the speeds.
        /// </summary>
        private ScrollSpeedPlan edit(Action change)
        {
            var snapshot = ScrollSpeedSnapshot.Capture(beatmap, reference);
            change();

            var plan = ScrollSpeedKeeper.Plan(snapshot, beatmap, reference.GetReference(beatmap));
            ScrollSpeedKeeper.Apply(beatmap, plan);
            return plan;
        }

        private static ManiaBeatmap createBeatmap() => new ManiaBeatmap(new StageDefinition(4))
        {
            BeatmapInfo =
            {
                Ruleset = new ManiaRuleset().RulesetInfo,
                Difficulty = { CircleSize = 4 },
            },
            Difficulty = { CircleSize = 4 },
        };

        private void addBar(double time, double bpm, double? scrollSpeed = null)
        {
            var group = info.GroupAt(time, true);
            group.Add(new TimingControlPoint { BeatLength = 60000 / bpm });
            if (scrollSpeed != null)
                group.Add(new EffectControlPoint { ScrollSpeed = scrollSpeed.Value });
        }

        private void addNote(double time) => beatmap.HitObjects.Add(new Note { StartTime = time, Column = 0 });

        private void setBpm(double time, double bpm) => info.GroupAt(time).ControlPoints.OfType<TimingControlPoint>().Single().BeatLength = 60000 / bpm;

        /// <summary>
        /// Like the timing screen's "Add": a new group with copies of the group's points.
        /// </summary>
        private void cloneGroup(double from, double to)
        {
            var target = info.GroupAt(to, true);
            foreach (var point in info.GroupAt(from).ControlPoints)
                target.Add(point.DeepClone());
        }

        /// <summary>
        /// Like changing a group's time on the timing screen: the same point instances are re-added at the new time.
        /// </summary>
        private void moveGroup(double from, double to)
        {
            var group = info.GroupAt(from);
            var points = group.ControlPoints.ToArray();

            info.RemoveGroup(group);
            foreach (var point in points)
                info.Add(to, point);
        }

        private EffectControlPoint? effectAt(double time) => info.GroupAt(time)?.ControlPoints.OfType<EffectControlPoint>().SingleOrDefault();

        private double visibleAt(double time) => visibleAt(time, reference.GetReference(beatmap));

        private double visibleAt(double time, double referenceBpm)
            => VisibleScrollSpeed.Visible(info.EffectPointAt(time).ScrollSpeed, info.TimingPointAt(time).BPM, referenceBpm);

        private double scrollSpeedFor(double visible, double bpm) => VisibleScrollSpeed.ScrollSpeedFor(visible, bpm, reference.GetReference(beatmap));

        private static IBeatmap saveAndLoad(IBeatmap beatmap)
        {
            using var stream = new MemoryStream();

            using (var writer = new StreamWriter(stream, Encoding.UTF8, 1024, true))
                new LegacyBeatmapEncoder(beatmap, null, null).Encode(writer);

            stream.Position = 0;

            using var reader = new LineBufferedReader(stream);
            return new LegacyBeatmapDecoder { ApplyOffsets = false }.Decode(reader);
        }
    }
}

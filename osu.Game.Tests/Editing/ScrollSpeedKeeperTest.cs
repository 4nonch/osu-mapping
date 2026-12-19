// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Beatmaps.Formats;
using osu.Game.Database;
using osu.Game.IO;
using osu.Game.Rulesets.Mania;
using osu.Game.Rulesets.Mania.Beatmaps;
using osu.Game.Rulesets.Mania.Objects;
using osu.Game.Screens.Edit;
using osu.Game.Screens.Edit.ScrollSpeed;

namespace osu.Game.Tests.Editing
{
    /// <summary>
    /// Keeping the scroll speed on BPM changes, through the editor's commit point: the rule, undo steps, the switch and its store.
    /// </summary>
    [TestFixture]
    public class ScrollSpeedKeeperTest
    {
        private const double tolerance = 1e-9;

        // 276 / 188 / 138 BPM, base 276. The 188 bar is compensated by hand (1.47, not 276/188): manual.
        private const double bar_276 = 0;
        private const double lone = 30000;
        private const double bar_188 = 46538;
        private const double bar_138 = 68240;
        private const double bar_138_resync = 82503;
        private const double bar_276_again = 90000;
        private const double last_note = 200000;

        private EditorBeatmap beatmap = null!;
        private BeatmapEditorChangeHandlerWithCommitHook handler = null!;
        private ScrollSpeedKeeperComponent keeper = null!;
        private ControlPointInfo info = null!;
        private readonly List<ScrollSpeedKeeper.Result> kept = new List<ScrollSpeedKeeper.Result>();
        private string startState = string.Empty;

        private double baseBpm => ScrollSpeedKeeper.BaseBpm(beatmap);

        [SetUp]
        public void SetUp()
        {
            start(b =>
            {
                addBar(bar_276, 276);
                addBar(bar_188, 188, 1.47);
                addBar(bar_138, 138, 2.0);
                // loading drops a green line equal to the previous one.
                addBar(bar_138_resync, 138);
                addBar(bar_276_again, 276, 1.0);
                addLone(lone, 0.7);
                b.HitObjects.Add(note(1000));
                b.HitObjects.Add(note(last_note));
            });

            Assert.That(baseBpm, Is.EqualTo(276).Within(tolerance));
        }

        [Test]
        public void TestLoadedMapChangesNothing()
        {
            Assert.That(greenLine(bar_276), Is.Null, "carries 1.0, its automatic value");
            Assert.That(greenLine(bar_138_resync), Is.Null, "carries 2.0, its automatic value");
            Assert.That(edit(() => { }), Is.Null);

            keeper.Enabled.Value = false;
            keeper.SwitchOn();
            Assert.That(handler.CanUndo.Value, Is.False, "switching on with nothing to change is no undo step");
        }

        [Test]
        public void TestEveryCommitPathIsOneUndoStep()
        {
            // like the timing screen's scroll speed slider, which saves when its effect point changes (undo replaces the instance).
            greenLine(bar_138)!.ScrollSpeedBindable.BindValueChanged(_ => handler.SaveState());

            // SaveState, a transaction on the beatmap, and one on the change handler (the timing screen's group time change).
            foreach (var (begin, end) in new (Action, Action)[] { (() => { }, beatmap.SaveState), (beatmap.BeginChange, beatmap.EndChange), (handler.BeginChange, handler.EndChange) })
            {
                begin();
                setBpm(bar_138, 140);
                end();

                Assert.That(greenLine(bar_138)!.ScrollSpeed, Is.EqualTo(276.0 / 140).Within(tolerance));
                Assert.That(greenLine(bar_138_resync)!.ScrollSpeed, Is.EqualTo(2.0), "other bars unchanged");
                assertOneUndoStepBackToStart();
            }
        }

        [Test]
        public void TestManualBarKeepsValueOnBpmChange()
        {
            edit(() => setBpm(bar_188, 190));
            Assert.That(greenLine(bar_188)!.ScrollSpeed, Is.EqualTo(1.47));
        }

        [Test]
        public void TestAutomaticBarFollowsMove()
        {
            Assert.That(edit(() => moveGroup(bar_138, bar_138 + 1)), Is.Null);

            edit(() => setBpm(bar_138 + 1, 140));
            Assert.That(greenLine(bar_138 + 1)!.ScrollSpeed, Is.EqualTo(276.0 / 140).Within(tolerance), "still automatic");
        }

        [Test]
        public void TestRemovingGreenLineMakesBarAutomatic()
        {
            edit(() => info.GroupAt(bar_188).Remove(greenLine(bar_188)!));
            Assert.That(greenLine(bar_188)!.ScrollSpeed, Is.EqualTo(276.0 / 188).Within(tolerance));

            edit(() => setBpm(bar_188, 190));
            Assert.That(greenLine(bar_188)!.ScrollSpeed, Is.EqualTo(276.0 / 190).Within(tolerance));
        }

        [Test]
        public void TestTypedValueMakesBarManual()
        {
            edit(() => greenLine(bar_138)!.ScrollSpeed = 1.0);
            Assert.That(greenLine(bar_138)!.ScrollSpeed, Is.EqualTo(1.0));
            Assert.That(greenLine(bar_138_resync)!.ScrollSpeed, Is.EqualTo(2.0), "the slow-down ends at the next bar");

            edit(() =>
            {
                setBpm(bar_138, 140);
                greenLine(bar_138)!.ScrollSpeed = 0.9;
            });
            Assert.That(greenLine(bar_138)!.ScrollSpeed, Is.EqualTo(0.9), "typed with a BPM change in one edit");

            edit(() => setBpm(bar_138, 150));
            Assert.That(greenLine(bar_138)!.ScrollSpeed, Is.EqualTo(0.9), "kept on its own BPM change");
        }

        [Test]
        public void TestClones()
        {
            edit(() => cloneGroup(bar_188, 60000));
            edit(() => setBpm(60000, 190));
            Assert.That(greenLine(60000)!.ScrollSpeed, Is.EqualTo(1.47), "a clone of a manual bar is manual");

            edit(() => cloneGroup(bar_138, 75000));
            edit(() => setBpm(75000, 140));
            Assert.That(greenLine(75000)!.ScrollSpeed, Is.EqualTo(276.0 / 140).Within(tolerance), "a clone of an automatic bar is automatic");
        }

        [Test]
        public void TestNewBareBars()
        {
            Assert.That(edit(() => addBar(10000, 276)), Is.Null);
            Assert.That(greenLine(10000), Is.Null, "at the base BPM: carries 1.0, needs no green line");

            edit(() => greenLine(bar_138)!.ScrollSpeed = 1.0);
            edit(() => addBar(75000, 138));
            Assert.That(greenLine(75000)!.ScrollSpeed, Is.EqualTo(2.0).Within(tolerance), "ends the slow-down");
        }

        [Test]
        public void TestDeletingBar()
        {
            edit(() => info.RemoveGroup(info.GroupAt(bar_138)));

            Assert.That(info.EffectPointAt(bar_138).ScrollSpeed, Is.EqualTo(1.47), "the part scrolls at the previous bar's speed");
            Assert.That(greenLine(bar_138_resync)!.ScrollSpeed, Is.EqualTo(2.0), "the next bar keeps 1.0x");
        }

        [Test]
        public void TestTogglingTiming()
        {
            edit(() => info.GroupAt(bar_138).Remove(info.GroupAt(bar_138).ControlPoints.OfType<TimingControlPoint>().Single()));
            Assert.That(greenLine(bar_138)!.ScrollSpeed, Is.EqualTo(2.0), "unticked: a lone green line, kept");

            edit(() => info.GroupAt(lone).Add(new TimingControlPoint { BeatLength = 60000 / 188.0 }));
            Assert.That(greenLine(lone)!.ScrollSpeed, Is.EqualTo(0.7), "ticked: decided by its value, manual");
        }

        [Test]
        public void TestBaseChangeFromTiming()
        {
            // 138 now lasts longest.
            Assert.That(edit(() => setBpm(bar_276_again, 138))!.BaseChanged, Is.True);
            Assert.That(baseBpm, Is.EqualTo(138).Within(tolerance));

            Assert.That(greenLine(bar_276)!.ScrollSpeed, Is.EqualTo(0.5).Within(tolerance), "automatic");
            Assert.That(greenLine(bar_138)!.ScrollSpeed, Is.EqualTo(1.0).Within(tolerance), "automatic");
            Assert.That(greenLine(bar_276_again)!.ScrollSpeed, Is.EqualTo(1.0).Within(tolerance), "automatic, retimed");
            Assert.That(greenLine(bar_188)!.ScrollSpeed, Is.EqualTo(1.47 * 138 / 276).Within(tolerance), "manual, rescaled");
            Assert.That(greenLine(lone)!.ScrollSpeed, Is.EqualTo(0.7 * 138 / 276).Within(tolerance), "lone, rescaled");
            assertOneUndoStepBackToStart();
        }

        [Test]
        public void TestBaseChangeFromNote()
        {
            // timing first, notes later: without notes the 80 BPM intro is the base.
            start(_ =>
            {
                addBar(0, 80);
                addBar(30000, 276, 80.0 / 276);
                addLone(40000, 0.5 * 80 / 276);
            });
            Assert.That(baseBpm, Is.EqualTo(80).Within(tolerance));

            beatmap.Add(note(100000));

            Assert.That(baseBpm, Is.EqualTo(276).Within(tolerance));
            Assert.That(greenLine(0)!.ScrollSpeed, Is.EqualTo(276.0 / 80).Within(tolerance));
            Assert.That(greenLine(30000)!.ScrollSpeed, Is.EqualTo(1.0).Within(tolerance));
            Assert.That(greenLine(40000)!.ScrollSpeed, Is.EqualTo(0.5).Within(tolerance));
            assertOneUndoStepBackToStart();
            Assert.That(beatmap.HitObjects, Is.Empty, "one undo step with the note");
        }

        [Test]
        public void TestNoteThatKeepsTheBaseChangesNothing()
        {
            beatmap.Add(note(5000));
            Assert.That(kept, Is.Empty);
        }

        [Test]
        public void TestClamping()
        {
            Assert.That(edit(() => addBar(150000, 20))!.ClampedTimes, Is.EqualTo(new[] { 150000.0 }));
            Assert.That(greenLine(150000)!.ScrollSpeed, Is.EqualTo(10));

            Assert.That(edit(() => setBpm(bar_138, 140))!.ClampedTimes, Is.Empty, "a clamped automatic bar stays automatic");
            Assert.That(greenLine(150000)!.ScrollSpeed, Is.EqualTo(10));
        }

        [Test]
        public void TestToleranceOnlyAbsorbsRounding()
        {
            Assert.That(ScrollSpeedKeeper.IsAutomatic(2.0, 138, 276.0005), Is.True);
            Assert.That(ScrollSpeedKeeper.IsAutomatic(1.47, 188, 276), Is.False);
        }

        // 0.8: the re-sync bar's green line is in the file, so it's made explicit after loading and stays manual.
        // 1.0: the file can't store a green line equal to the speed before it, so the re-sync bar is automatic.
        [TestCase(0.8, 0.8)]
        [TestCase(1.0, 2.0)]
        public void TestSlowDownAfterReload(double slowDown, double resyncAfterReload)
        {
            edit(() =>
            {
                greenLine(bar_138)!.ScrollSpeed = slowDown;
                info.GroupAt(bar_138_resync).Add(new EffectControlPoint { ScrollSpeed = slowDown });
            });

            var loaded = saveAndLoad(beatmap);
            start(b =>
            {
                b.ControlPointInfo = loaded.ControlPointInfo;
                b.HitObjects.AddRange(loaded.HitObjects.Select(h => note(h.StartTime)));
            }, enabled: false);

            string encoded = encode(beatmap);
            keeper.Enabled.Value = true;
            Assert.That(encode(beatmap), Is.EqualTo(encoded), "making green lines explicit doesn't change the file");

            edit(() => setBpm(bar_188, 190));
            Assert.That(greenLine(bar_138)!.ScrollSpeed, Is.EqualTo(slowDown), "has a green line in the file: manual");
            Assert.That(greenLine(bar_138_resync)!.ScrollSpeed, Is.EqualTo(resyncAfterReload));
        }

        [Test]
        public void TestUndoAndRedoNeverRecalculate()
        {
            edit(() => setBpm(bar_138, 140));
            string afterFirst = controlPoints();

            edit(() => addBar(180000, 200));
            string afterSecond = controlPoints();
            Assert.That(greenLine(180000)!.ScrollSpeed, Is.EqualTo(276.0 / 200).Within(tolerance));

            handler.RestoreState(-1);
            Assert.That(controlPoints(), Is.EqualTo(afterFirst));
            handler.RestoreState(-1);
            Assert.That(controlPoints(), Is.EqualTo(startState));
            handler.RestoreState(1);
            Assert.That(controlPoints(), Is.EqualTo(afterFirst));
            handler.RestoreState(1);
            Assert.That(controlPoints(), Is.EqualTo(afterSecond));
            Assert.That(kept, Has.Count.EqualTo(2), "undo and redo applied nothing");

            // the state follows the restored one: an edit after undo is kept against it.
            handler.RestoreState(-1);
            edit(() => setBpm(bar_138, 150));
            Assert.That(greenLine(bar_138)!.ScrollSpeed, Is.EqualTo(276.0 / 150).Within(1e-6));
        }

        [Test]
        public void TestSwitchingOffAndOn()
        {
            keeper.Enabled.Value = false;
            edit(() => setBpm(bar_138, 140));
            Assert.That(greenLine(bar_138)!.ScrollSpeed, Is.EqualTo(2.0), "off: like upstream");

            keeper.SwitchOn();
            edit(() => addBar(180000, 200));
            Assert.That(greenLine(bar_138)!.ScrollSpeed, Is.EqualTo(2.0), "a value set while off is manual");
            Assert.That(greenLine(180000)!.ScrollSpeed, Is.EqualTo(276.0 / 200).Within(tolerance));
        }

        [Test]
        public void TestSwitchingOnSetsBarsWithoutGreenLineInOneUndoStep()
        {
            start(b =>
            {
                addBar(bar_276, 276);
                addBar(bar_188, 188);
                addBar(bar_138, 138, 0.8);
                addBar(bar_276_again, 276);
                b.HitObjects.Add(note(last_note));
            }, enabled: false);

            keeper.SwitchOn();

            Assert.That(greenLine(bar_188)!.ScrollSpeed, Is.EqualTo(276.0 / 188).Within(tolerance), "no green line: automatic");
            Assert.That(greenLine(bar_138)!.ScrollSpeed, Is.EqualTo(0.8), "manual: untouched");
            Assert.That(greenLine(bar_276_again)!.ScrollSpeed, Is.EqualTo(0.8), "carries 0.8: saving writes a green line there, so it's kept");

            handler.RestoreState(-1);
            Assert.That(handler.CanUndo.Value, Is.False, "one undo step");
            Assert.That(greenLine(bar_188), Is.Null, "undo restores the speeds");
        }

        [Test]
        public void TestKeptMapSurvivesSaveAndLoad()
        {
            edit(() => setBpm(bar_138, 140));
            edit(() => addBar(120000, 200));

            var loaded = saveAndLoad(beatmap);
            double loadedBase = ScrollSpeedKeeper.BaseBpm(loaded);

            Assert.That(loadedBase, Is.EqualTo(baseBpm).Within(tolerance));
            Assert.That(loaded.ControlPointInfo.TimingPoints.Select(t => (t.Time, t.BeatLength)), Is.EqualTo(info.TimingPoints.Select(t => (t.Time, t.BeatLength))));

            for (double time = 0; time <= last_note; time += 250)
                Assert.That(visibleAt(loaded.ControlPointInfo, time, loadedBase), Is.EqualTo(visibleAt(info, time, baseBpm)).Within(1e-6), $"at {time}");
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("{ not json")]
        [TestCase("{ \"a\": \"b\" }")]
        public void TestStoreMissingOrUnreadableFileIsEmpty(string? content)
        {
            using var storage = new TemporaryNativeStorage($"scroll-speed-keeping-{Guid.NewGuid()}");

            if (content != null)
            {
                using var stream = storage.CreateFileSafely(ScrollSpeedKeepingMaps.FILENAME);
                stream.Write(Encoding.UTF8.GetBytes(content));
            }

            var maps = new ScrollSpeedKeepingMaps(storage);
            Guid setID = Guid.NewGuid(), beatmapID = Guid.NewGuid();

            Assert.That(maps.IsOn(setID, beatmapID), Is.False);
            Assert.DoesNotThrow(() => maps.Set(setID, beatmapID, false));

            maps.Set(setID, beatmapID, true);
            Assert.That(new ScrollSpeedKeepingMaps(storage).IsOn(setID, beatmapID), Is.True);
        }

        [Test]
        public void TestStore()
        {
            using var storage = new TemporaryNativeStorage($"scroll-speed-keeping-{Guid.NewGuid()}");
            Guid setID = Guid.NewGuid(), on = Guid.NewGuid(), off = Guid.NewGuid(), otherSetID = Guid.NewGuid(), other = Guid.NewGuid();
            var maps = new ScrollSpeedKeepingMaps(storage);

            maps.Set(setID, on, true);
            maps.Set(otherSetID, other, true);
            Assert.That(new ScrollSpeedKeepingMaps(storage).IsOn(setID, on), Is.True);
            Assert.That(maps.IsOn(setID, off), Is.False, "per difficulty");

            maps.Set(setID, off, false);
            Assert.That(maps.IsOn(setID, on), Is.True, "switching off another difficulty of the set leaves it");

            maps.Set(setID, on, false);
            Assert.That(maps.IsOn(setID, on), Is.False);
            Assert.That(maps.IsOn(otherSetID, other), Is.True);

            maps.Set(setID, on, true);
            maps.RemoveSets(new[] { setID });
            Assert.That(maps.IsOn(setID, on), Is.False, "deleted set");
            Assert.That(maps.IsOn(otherSetID, other), Is.True);

            LocalBeatmapFiles.DeleteAll(storage);
            Assert.That(storage.Exists(ScrollSpeedKeepingMaps.FILENAME), Is.False, "deleted with the other per-beatmap files");
        }

        /// <summary>
        /// Builds a beatmap like the editor does: the change handler, then the keeper, then the first state saved.
        /// </summary>
        private void start(Action<ManiaBeatmap> build, bool enabled = true)
        {
            var playable = new ManiaBeatmap(new StageDefinition(4))
            {
                BeatmapInfo =
                {
                    Ruleset = new ManiaRuleset().RulesetInfo,
                    Difficulty = { CircleSize = 4 },
                },
            };

            info = playable.ControlPointInfo;
            build(playable);

            beatmap = new EditorBeatmap(playable);
            info = beatmap.ControlPointInfo;
            handler = new BeatmapEditorChangeHandlerWithCommitHook(beatmap);
            keeper = new ScrollSpeedKeeperComponent(beatmap, handler) { Enabled = { Value = enabled } };
            kept.Clear();
            keeper.Kept += kept.Add;
            handler.SaveState();

            Assert.That(handler.CanUndo.Value, Is.False);
            startState = controlPoints();
        }

        /// <summary>
        /// Makes a change and saves it, like the editor's controls. Returns what the rule changed, null if nothing.
        /// </summary>
        private ScrollSpeedKeeper.Result? edit(Action change)
        {
            int count = kept.Count;
            change();
            beatmap.SaveState();
            return kept.Count > count ? kept[^1] : null;
        }

        private void assertOneUndoStepBackToStart()
        {
            Assert.That(handler.CanUndo.Value, Is.True);
            handler.RestoreState(-1);
            Assert.That(handler.CanUndo.Value, Is.False, "one undo step");
            Assert.That(controlPoints(), Is.EqualTo(startState), "undo restores timing and scroll speeds");
        }

        /// <summary>
        /// Every group's points, comparable across undo (which replaces instances).
        /// </summary>
        private string controlPoints() => string.Join("; ", info.Groups.Select(g => $"{g.Time}: " + string.Join(", ", g.ControlPoints.OrderBy(p => p.GetType().Name).Select(p => p switch
        {
            TimingControlPoint t => $"timing {Math.Round(t.BeatLength, 6)}",
            EffectControlPoint e => $"effect {Math.Round(e.ScrollSpeed, 6)} kiai {e.KiaiMode}",
            _ => p.GetType().Name,
        }))));

        private void addBar(double time, double bpm, double? scrollSpeed = null)
        {
            var group = info.GroupAt(time, true);
            group.Add(new TimingControlPoint { BeatLength = 60000 / bpm });
            if (scrollSpeed != null)
                group.Add(new EffectControlPoint { ScrollSpeed = scrollSpeed.Value });
        }

        private void addLone(double time, double scrollSpeed) => info.GroupAt(time, true).Add(new EffectControlPoint { ScrollSpeed = scrollSpeed });

        private static Note note(double time) => new Note { StartTime = time, Column = 0 };

        private void setBpm(double time, double bpm) => info.GroupAt(time).ControlPoints.OfType<TimingControlPoint>().Single().BeatLength = 60000 / bpm;

        // like "Add": a new group with copies of the group's points.
        private void cloneGroup(double from, double to)
        {
            var target = info.GroupAt(to, true);
            foreach (var point in info.GroupAt(from).ControlPoints)
                target.Add(point.DeepClone());
        }

        // like the group time change and A/D: the same instances at another time.
        private void moveGroup(double from, double to)
        {
            var group = info.GroupAt(from);
            var points = group.ControlPoints.ToArray();

            info.RemoveGroup(group);
            foreach (var point in points)
                info.Add(to, point);
        }

        private EffectControlPoint? greenLine(double time) => info.GroupAt(time)?.ControlPoints.OfType<EffectControlPoint>().SingleOrDefault();

        private static double visibleAt(ControlPointInfo controlPoints, double time, double baseBpm)
            => controlPoints.EffectPointAt(time).ScrollSpeed * controlPoints.TimingPointAt(time).BPM / baseBpm;

        private static string encode(IBeatmap beatmap)
        {
            using var writer = new StringWriter();
            new LegacyBeatmapEncoder(beatmap, null, null).Encode(writer);
            return writer.ToString();
        }

        private static IBeatmap saveAndLoad(IBeatmap beatmap)
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(encode(beatmap)));
            using var reader = new LineBufferedReader(stream);
            return new LegacyBeatmapDecoder { ApplyOffsets = false }.Decode(reader);
        }
    }
}

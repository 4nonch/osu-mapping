// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Input;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Screens.Edit.Compose.Components.Timeline;
using osuTK;
using osuTK.Input;

namespace osu.Game.Tests.Visual.Editing
{
    public partial class TestSceneEditorCloneTimingPoint : EditorTestScene
    {
        protected override Ruleset CreateEditorRuleset() => new OsuRuleset();

        protected override IBeatmap CreateBeatmap(RulesetInfo ruleset)
        {
            var beatmap = base.CreateBeatmap(ruleset);

            ((Beatmap)beatmap).HitObjects.Clear();
            beatmap.ControlPointInfo.Clear();
            beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 1000 });
            beatmap.ControlPointInfo.Add(2000, new TimingControlPoint { BeatLength = 500 });
            beatmap.ControlPointInfo.Add(2000, new EffectControlPoint { KiaiMode = true });

            return beatmap;
        }

        [Test]
        public void TestCloneOnCompose()
        {
            AddStep("seek to 5000", () => EditorClock.Seek(5000));
            AddStep("press T", () => InputManager.Key(Key.T));
            AddAssert("plain T adds nothing", () => EditorBeatmap.ControlPointInfo.Groups.Count == 2);

            AddStep("press shift+T", () => pressShiftT());

            AddAssert("group added at 5000", () => EditorBeatmap.ControlPointInfo.GroupAt(5000) != null);
            AddAssert("timing cloned", () => EditorBeatmap.ControlPointInfo.TimingPointAt(5000) is { Time: 5000, BeatLength: 500 });
            AddAssert("effect cloned", () => EditorBeatmap.ControlPointInfo.EffectPointAt(5000) is { Time: 5000, KiaiMode: true });

            AddStep("press shift+T again", () => pressShiftT());
            AddAssert("still 3 groups", () => EditorBeatmap.ControlPointInfo.Groups.Count == 3);

            AddStep("undo", () => InputManager.Keys(PlatformAction.Undo));
            AddAssert("back to 2 groups", () => EditorBeatmap.ControlPointInfo.Groups.Count == 2);
        }

        [Test]
        public void TestShiftClickOnTimeline()
        {
            AddStep("seek to 5000", () => EditorClock.Seek(5000));

            AddStep("move mouse to 5500 on timeline", () => InputManager.MoveMouseTo(timelinePositionAt(5500)));
            AddStep("plain click", () => InputManager.Click(MouseButton.Left));
            AddAssert("plain click adds nothing", () => EditorBeatmap.ControlPointInfo.Groups.Count == 2);

            AddStep("alt+click", () =>
            {
                InputManager.PressKey(Key.LAlt);
                InputManager.Click(MouseButton.Left);
                InputManager.ReleaseKey(Key.LAlt);
            });
            AddAssert("alt+click adds nothing", () => EditorBeatmap.ControlPointInfo.Groups.Count == 2);

            AddStep("seek back to 5000", () => EditorClock.Seek(5000));
            AddStep("shift+click", () => shiftClick());

            AddAssert("group added near 5500", () => EditorBeatmap.ControlPointInfo.Groups.Count(g => Math.Abs(g.Time - 5500) <= 1) == 1);
            AddAssert("time is whole ms", () => EditorBeatmap.ControlPointInfo.Groups.Last().Time % 1 == 0);
            AddAssert("timing cloned", () => EditorBeatmap.ControlPointInfo.TimingPoints.Last().BeatLength == 500);
            AddAssert("effect cloned", () => EditorBeatmap.ControlPointInfo.EffectPoints.Last().KiaiMode);
            AddAssert("playhead not moved", () => EditorClock.CurrentTime == 5000);

            AddStep("shift+click again", () => shiftClick());
            AddAssert("still 3 groups", () => EditorBeatmap.ControlPointInfo.Groups.Count == 3);

            AddStep("undo", () => InputManager.Keys(PlatformAction.Undo));
            AddAssert("back to 2 groups", () => EditorBeatmap.ControlPointInfo.Groups.Count == 2);
        }

        // Beatmap: timing at 0 (1000ms beats, 4/4: bar lines every 4000) and timing at 2000 (500ms beats: bar lines at 2000, 4000, 6000...).

        [Test]
        public void TestShiftAltTAddsNextBarLine()
        {
            AddStep("seek to 5000", () => EditorClock.Seek(5000));
            AddStep("press shift+alt+T", () => pressShiftAltT());

            AddAssert("4 groups", () => EditorBeatmap.ControlPointInfo.Groups.Count == 4);
            AddAssert("timing cloned at 5000", () => EditorBeatmap.ControlPointInfo.TimingPointAt(5000) is { Time: 5000, BeatLength: 500 });
            AddAssert("effect cloned at 5000", () => EditorBeatmap.ControlPointInfo.EffectPointAt(5000) is { Time: 5000, KiaiMode: true });
            AddAssert("timing cloned at bar line 6000", () => EditorBeatmap.ControlPointInfo.TimingPointAt(6000) is { Time: 6000, BeatLength: 500 });
            AddAssert("no effect at 6000", () => EditorBeatmap.ControlPointInfo.GroupAt(6000)!.ControlPoints.Count == 1);

            AddStep("undo", () => InputManager.Keys(PlatformAction.Undo));
            AddAssert("back to 2 groups", () => EditorBeatmap.ControlPointInfo.Groups.Count == 2);
        }

        [Test]
        public void TestShiftAltTOnBarLineUsesFollowingBarLine()
        {
            AddStep("seek to 4000", () => EditorClock.Seek(4000));
            AddStep("press shift+alt+T", () => pressShiftAltT());
            AddAssert("clone at 4000", () => EditorBeatmap.ControlPointInfo.GroupAt(4000) != null);
            AddAssert("clone at 6000", () => EditorBeatmap.ControlPointInfo.TimingPointAt(6000).Time == 6000);
        }

        [Test]
        public void TestShiftAltTSkipsBarLineWhenTimingPointIsCloser()
        {
            // Bar lines of the first timing point are at 0 and 4000; the timing point at 2000 comes first.
            AddStep("seek to 1500", () => EditorClock.Seek(1500));
            AddStep("press shift+alt+T", () => pressShiftAltT());

            AddAssert("3 groups", () => EditorBeatmap.ControlPointInfo.Groups.Count == 3);
            AddAssert("timing cloned at 1500", () => EditorBeatmap.ControlPointInfo.TimingPointAt(1500) is { Time: 1500, BeatLength: 1000 });
            AddAssert("nothing at 4000", () => EditorBeatmap.ControlPointInfo.GroupAt(4000) == null);
        }

        [Test]
        public void TestShiftAltClickOnTimeline()
        {
            AddStep("seek to 5000", () => EditorClock.Seek(5000));
            AddStep("move mouse to 5500 on timeline", () => InputManager.MoveMouseTo(timelinePositionAt(5500)));
            AddStep("shift+alt+click", () =>
            {
                InputManager.PressKey(Key.LShift);
                InputManager.PressKey(Key.LAlt);
                InputManager.Click(MouseButton.Left);
                InputManager.ReleaseKey(Key.LAlt);
                InputManager.ReleaseKey(Key.LShift);
            });

            AddAssert("group added near 5500", () => EditorBeatmap.ControlPointInfo.Groups.Count(g => Math.Abs(g.Time - 5500) <= 1) == 1);
            AddAssert("timing cloned at bar line 6000", () => EditorBeatmap.ControlPointInfo.TimingPointAt(6000) is { Time: 6000, BeatLength: 500 });
            AddAssert("4 groups", () => EditorBeatmap.ControlPointInfo.Groups.Count == 4);
            AddAssert("playhead not moved", () => EditorClock.CurrentTime == 5000);
        }

        [Test]
        public void TestShiftClickOnHitObjectStillRangeSelects()
        {
            HitCircle first = null!;
            HitCircle second = null!;

            AddStep("add hit objects", () =>
            {
                EditorBeatmap.Add(first = new HitCircle { StartTime = 5000 });
                EditorBeatmap.Add(second = new HitCircle { StartTime = 5250 });
            });
            AddStep("seek to 5000", () => EditorClock.Seek(5000));

            AddStep("click first object", () =>
            {
                InputManager.MoveMouseTo(blueprintOf(first));
                InputManager.Click(MouseButton.Left);
            });
            AddStep("shift+click second object", () =>
            {
                InputManager.MoveMouseTo(blueprintOf(second));
                shiftClick();
            });

            AddAssert("both selected", () => EditorBeatmap.SelectedHitObjects.Count == 2);
            AddAssert("no timing point added", () => EditorBeatmap.ControlPointInfo.Groups.Count == 2);
        }

        private TimelineHitObjectBlueprint blueprintOf(HitObject hitObject)
            => Editor.ChildrenOfType<TimelineHitObjectBlueprint>().Single(b => b.Item == hitObject);

        private void pressShiftAltT()
        {
            InputManager.PressKey(Key.LShift);
            InputManager.PressKey(Key.LAlt);
            InputManager.Key(Key.T);
            InputManager.ReleaseKey(Key.LAlt);
            InputManager.ReleaseKey(Key.LShift);
        }

        /// <summary>
        /// The playhead (current time) sits at the centre of the timeline, so offset from there.
        /// </summary>
        private Vector2 timelinePositionAt(double time)
        {
            var timeline = Editor.ChildrenOfType<Timeline>().Single();
            float offset = timeline.PositionAtTime(time) - timeline.PositionAtTime(EditorClock.CurrentTime);
            return timeline.ToScreenSpace(new Vector2(timeline.DrawWidth / 2 + offset, timeline.DrawHeight / 2));
        }

        private void shiftClick()
        {
            InputManager.PressKey(Key.LShift);
            InputManager.Click(MouseButton.Left);
            InputManager.ReleaseKey(Key.LShift);
        }

        private void pressShiftT()
        {
            InputManager.PressKey(Key.LShift);
            InputManager.Key(Key.T);
            InputManager.ReleaseKey(Key.LShift);
        }
    }
}

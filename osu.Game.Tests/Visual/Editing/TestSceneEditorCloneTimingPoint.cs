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
using osu.Game.Rulesets.Osu;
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
        public void TestAltClickOnTimeline()
        {
            AddStep("seek to 5000", () => EditorClock.Seek(5000));

            AddStep("move mouse to 5500 on timeline", () => InputManager.MoveMouseTo(timelinePositionAt(5500)));
            AddStep("plain click", () => InputManager.Click(MouseButton.Left));
            AddAssert("plain click adds nothing", () => EditorBeatmap.ControlPointInfo.Groups.Count == 2);

            AddStep("seek back to 5000", () => EditorClock.Seek(5000));
            AddStep("alt+click", () => altClick());

            AddAssert("group added near 5500", () => EditorBeatmap.ControlPointInfo.Groups.Count(g => Math.Abs(g.Time - 5500) <= 1) == 1);
            AddAssert("time is whole ms", () => EditorBeatmap.ControlPointInfo.Groups.Last().Time % 1 == 0);
            AddAssert("timing cloned", () => EditorBeatmap.ControlPointInfo.TimingPoints.Last().BeatLength == 500);
            AddAssert("effect cloned", () => EditorBeatmap.ControlPointInfo.EffectPoints.Last().KiaiMode);
            AddAssert("playhead not moved", () => EditorClock.CurrentTime == 5000);

            AddStep("alt+click again", () => altClick());
            AddAssert("still 3 groups", () => EditorBeatmap.ControlPointInfo.Groups.Count == 3);

            AddStep("undo", () => InputManager.Keys(PlatformAction.Undo));
            AddAssert("back to 2 groups", () => EditorBeatmap.ControlPointInfo.Groups.Count == 2);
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

        private void altClick()
        {
            InputManager.PressKey(Key.LAlt);
            InputManager.Click(MouseButton.Left);
            InputManager.ReleaseKey(Key.LAlt);
        }

        private void pressShiftT()
        {
            InputManager.PressKey(Key.LShift);
            InputManager.Key(Key.T);
            InputManager.ReleaseKey(Key.LShift);
        }
    }
}

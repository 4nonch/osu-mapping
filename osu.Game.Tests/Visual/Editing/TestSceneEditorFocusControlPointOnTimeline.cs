// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Osu;
using osu.Game.Screens.Edit;
using osu.Game.Screens.Edit.Compose.Components.Timeline;
using osu.Game.Screens.Edit.Timing;
using osuTK;
using osuTK.Input;

namespace osu.Game.Tests.Visual.Editing
{
    public partial class TestSceneEditorFocusControlPointOnTimeline : EditorTestScene
    {
        protected override Ruleset CreateEditorRuleset() => new OsuRuleset();

        protected override IBeatmap CreateBeatmap(RulesetInfo ruleset)
        {
            var beatmap = base.CreateBeatmap(ruleset);

            beatmap.ControlPointInfo.Clear();
            beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 1000 });
            beatmap.ControlPointInfo.Add(2000, new TimingControlPoint { BeatLength = 500 });
            beatmap.ControlPointInfo.Add(10000, new EffectControlPoint { KiaiMode = true });

            return beatmap;
        }

        [Test]
        public void TestMiddleClickFocusesNearestPoint()
        {
            openTimingTab();

            AddStep("seek to 3000", () => EditorClock.Seek(3000));
            AddStep("middle click at 3500", () => middleClickAt(3500));
            AddAssert("point at 2000 selected", () => timingScreen.SelectedGroup.Value?.Time == 2000);
            AddAssert("playhead at 2000", () => EditorClock.CurrentTime == 2000);

            AddStep("seek to 7000", () => EditorClock.Seek(7000));
            AddStep("middle click at 7500 (2500 from the point at 10000)", () => middleClickAt(7500));
            AddAssert("point at 10000 selected", () => timingScreen.SelectedGroup.Value?.Time == 10000);
            AddAssert("playhead at 10000", () => EditorClock.CurrentTime == 10000);
            AddAssert("still 3 groups", () => EditorBeatmap.ControlPointInfo.Groups.Count == 3);
        }

        [Test]
        public void TestMiddleClickTooFarDoesNothing()
        {
            openTimingTab();

            AddStep("seek to 6000", () => EditorClock.Seek(6000));
            AddStep("middle click at 6000 (4000 from both neighbours)", () => middleClickAt(6000));
            AddAssert("selection unchanged", () => timingScreen.SelectedGroup.Value?.Time == 0);
            AddAssert("playhead unchanged", () => EditorClock.CurrentTime == 6000);
        }

        [Test]
        public void TestNothingOnComposeTab()
        {
            AddStep("seek to 1500", () => EditorClock.Seek(1500));
            AddStep("middle click at 1900", () => middleClickAt(1900));
            AddAssert("playhead unchanged", () => EditorClock.CurrentTime == 1500);
        }

        private void openTimingTab()
        {
            AddStep("seek to 500", () => EditorClock.Seek(500));
            AddStep("open timing tab", () => Editor.Mode.Value = EditorScreenMode.Timing);
            AddUntilStep("point at 0 selected", () => Editor.ChildrenOfType<TimingScreen>().SingleOrDefault()?.SelectedGroup.Value?.Time == 0);
            AddUntilStep("timeline loaded", () => timingScreen.ChildrenOfType<TimelineFocusControlPointHandler>().SingleOrDefault()?.IsLoaded == true);
        }

        private void middleClickAt(double time)
        {
            InputManager.MoveMouseTo(timelinePositionAt(time));
            InputManager.Click(MouseButton.Middle);
        }

        private TimingScreen timingScreen => Editor.ChildrenOfType<TimingScreen>().Single();

        /// <summary>
        /// The playhead (current time) sits at the centre of the timeline, so offset from there.
        /// </summary>
        private Vector2 timelinePositionAt(double time)
        {
            var timeline = Editor.ChildrenOfType<EditorScreenWithTimeline>().Single(s => s.IsPresent).ChildrenOfType<Timeline>().Single();
            float offset = timeline.PositionAtTime(time) - timeline.PositionAtTime(EditorClock.CurrentTime);
            return timeline.ToScreenSpace(new Vector2(timeline.DrawWidth / 2 + offset, timeline.DrawHeight / 2));
        }
    }
}

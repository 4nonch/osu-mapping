// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Input;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Osu;
using osu.Game.Screens.Edit;
using osu.Game.Screens.Edit.Timing;
using osuTK.Input;

namespace osu.Game.Tests.Visual.Editing
{
    public partial class TestSceneEditorMoveTimingPointKeys : EditorTestScene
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
        public void TestMoveWithPlayheadOnPoint()
        {
            AddStep("seek to 2000", () => EditorClock.Seek(2000));
            AddStep("open timing tab", () => Editor.Mode.Value = EditorScreenMode.Timing);
            AddUntilStep("point at 2000 selected", () => timingScreen?.SelectedGroup.Value?.Time == 2000);
            AddUntilStep("timing panel loaded", () => Editor.ChildrenOfType<TapTimingControl>().SingleOrDefault()?.IsLoaded == true);

            AddStep("press D", () => InputManager.Key(Key.D));
            AddAssert("point moved to 2001", () => secondGroup.Time, () => Is.EqualTo(2001));
            AddAssert("effect moved with it", () => secondGroup.ControlPoints.OfType<EffectControlPoint>().Single().KiaiMode);
            AddAssert("playhead followed", () => EditorClock.CurrentTime == 2001);

            AddStep("press A twice", () =>
            {
                InputManager.Key(Key.A);
                InputManager.Key(Key.A);
            });
            AddAssert("point moved to 1999", () => secondGroup.Time == 1999);
            AddAssert("playhead followed", () => EditorClock.CurrentTime == 1999);
            AddAssert("still 2 groups", () => EditorBeatmap.ControlPointInfo.Groups.Count == 2);

            AddStep("undo", () => InputManager.Keys(PlatformAction.Undo));
            AddAssert("back to 2000", () => secondGroup.Time == 2000);
        }

        [Test]
        public void TestNothingWhenPlayheadNotOnPoint()
        {
            AddStep("seek to 2000", () => EditorClock.Seek(2000));
            AddStep("open timing tab", () => Editor.Mode.Value = EditorScreenMode.Timing);
            AddUntilStep("point at 2000 selected", () => timingScreen?.SelectedGroup.Value?.Time == 2000);
            AddUntilStep("timing panel loaded", () => Editor.ChildrenOfType<TapTimingControl>().SingleOrDefault()?.IsLoaded == true);

            AddStep("seek to 2500", () => EditorClock.Seek(2500));
            AddStep("press D", () => InputManager.Key(Key.D));
            AddAssert("point not moved", () => secondGroup.Time == 2000);
        }

        [Test]
        public void TestNothingWhileTypingInTextBox()
        {
            AddStep("seek to 2000", () => EditorClock.Seek(2000));
            AddStep("open timing tab", () => Editor.Mode.Value = EditorScreenMode.Timing);
            AddUntilStep("point at 2000 selected", () => timingScreen?.SelectedGroup.Value?.Time == 2000);
            AddUntilStep("timing panel loaded", () => Editor.ChildrenOfType<TapTimingControl>().SingleOrDefault()?.IsLoaded == true);

            AddStep("focus offset text box", () =>
            {
                var textBox = Editor.ChildrenOfType<TapTimingControl>().Single().ChildrenOfType<TextBox>().First();
                ((IFocusManager)InputManager).ChangeFocus(textBox);
            });
            AddStep("press D", () => InputManager.Key(Key.D));
            AddAssert("point not moved", () => secondGroup.Time, () => Is.EqualTo(2000));
        }

        private TimingScreen? timingScreen => Editor.ChildrenOfType<TimingScreen>().SingleOrDefault();

        private ControlPointGroup secondGroup => EditorBeatmap.ControlPointInfo.Groups[1];
    }
}

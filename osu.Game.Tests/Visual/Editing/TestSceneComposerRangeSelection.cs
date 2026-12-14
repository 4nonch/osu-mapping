// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Osu.Edit.Blueprints.HitCircles.Components;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Screens.Edit.Compose.Components;
using osu.Game.Tests.Beatmaps;
using osuTK;
using osuTK.Input;

namespace osu.Game.Tests.Visual.Editing
{
    public partial class TestSceneComposerRangeSelection : EditorTestScene
    {
        protected override Ruleset CreateEditorRuleset() => new OsuRuleset();

        protected override IBeatmap CreateBeatmap(RulesetInfo ruleset) => new TestBeatmap(ruleset, false);

        private HitCircle first = null!;
        private HitCircle middle = null!;
        private HitCircle last = null!;

        [SetUpSteps]
        public override void SetUpSteps()
        {
            base.SetUpSteps();

            AddStep("add objects", () =>
            {
                EditorBeatmap.Add(first = new HitCircle { StartTime = 100, Position = new Vector2(100, 100) });
                EditorBeatmap.Add(middle = new HitCircle { StartTime = 200, Position = new Vector2(300, 100) });
                EditorBeatmap.Add(last = new HitCircle { StartTime = 300, Position = new Vector2(200, 300) });
            });
            AddStep("seek to 100", () => EditorClock.Seek(100));
        }

        [Test]
        public void TestShiftClickSelectsRange()
        {
            AddStep("click first", () => click(first));
            AddStep("shift+click last", () => shiftClick(last));
            AddAssert("all three selected", () => EditorBeatmap.SelectedHitObjects.Count == 3);

            AddStep("shift+click middle", () => shiftClick(middle));
            AddAssert("first and middle selected", () => EditorBeatmap.SelectedHitObjects.OrderBy(h => h.StartTime), () => Is.EqualTo(new[] { first, middle }));
        }

        [Test]
        public void TestShiftClickWithoutPivotSelectsOnlyClicked()
        {
            AddStep("shift+click last", () => shiftClick(last));
            AddAssert("only last selected", () => EditorBeatmap.SelectedHitObjects.Single() == last);
        }

        [Test]
        public void TestControlShiftClickAddsRange()
        {
            AddStep("click last", () => click(last));
            AddStep("ctrl+shift+click middle", () =>
            {
                InputManager.PressKey(Key.LControl);
                shiftClick(middle);
                InputManager.ReleaseKey(Key.LControl);
            });
            AddAssert("middle and last selected", () => EditorBeatmap.SelectedHitObjects.Count == 2);

            AddStep("ctrl+shift+click first", () =>
            {
                InputManager.PressKey(Key.LControl);
                shiftClick(first);
                InputManager.ReleaseKey(Key.LControl);
            });
            AddAssert("all three selected", () => EditorBeatmap.SelectedHitObjects.Count == 3);
        }

        private void click(HitObject hitObject)
        {
            InputManager.MoveMouseTo(positionOf(hitObject));
            InputManager.Click(MouseButton.Left);
        }

        private void shiftClick(HitObject hitObject)
        {
            InputManager.MoveMouseTo(positionOf(hitObject));
            InputManager.PressKey(Key.LShift);
            InputManager.Click(MouseButton.Left);
            InputManager.ReleaseKey(Key.LShift);
        }

        private Vector2 positionOf(HitObject hitObject)
            => Editor.ChildrenOfType<ComposeBlueprintContainer>().First()
                     .SelectionBlueprints.First(s => s.Item == hitObject)
                     .ChildrenOfType<HitCirclePiece>().First().ScreenSpaceDrawQuad.Centre;
    }
}

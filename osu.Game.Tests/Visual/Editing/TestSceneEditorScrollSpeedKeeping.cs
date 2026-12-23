// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Platform;
using osu.Framework.Testing;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Configuration;
using osu.Game.Graphics.UserInterface;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mania;
using osu.Game.Rulesets.Mania.UI;
using osu.Game.Screens.Edit;
using osu.Game.Screens.Edit.Components.Menus;
using osu.Game.Screens.Edit.ScrollSpeed;
using osu.Game.Screens.Edit.Timing;
using osuTK.Input;

namespace osu.Game.Tests.Visual.Editing
{
    /// <summary>
    /// Keeping the scroll speed on BPM changes in the real editor: the Timing menu switch, the timing screen, and a placed note that moves the base BPM.
    /// </summary>
    public partial class TestSceneEditorScrollSpeedKeeping : EditorTestScene
    {
        private const string menu_text = "Keep scroll speed on BPM changes (this difficulty)";

        protected override Ruleset CreateEditorRuleset() => new ManiaRuleset();

        [Resolved]
        private OsuConfigManager config { get; set; } = null!;

        [Resolved]
        private Storage storage { get; set; } = null!;

        private ScrollSpeedKeeperComponent keeper => Editor.ChildrenOfType<ScrollSpeedKeeperComponent>().Single();

        [Test]
        public void TestSwitchInTimingMenu()
        {
            AddAssert("off by default", () => keeper.Enabled.Value, () => Is.False);
            AddAssert("menu item enabled and unticked", () => !menuItem().Action.Disabled && !menuItem().State.Value);

            AddStep("uncompensated 188 BPM bar", () => setBars(null));

            clickMenuItem();
            AddAssert("on", () => keeper.Enabled.Value && menuItem().State.Value && isStored());
            AddAssert("bar at 1.0x", () => effectAt(1000)?.ScrollSpeed, () => Is.EqualTo(276 / 188.0).Within(1e-6));
            AddAssert("next bar at 1.0x", () => effectAt(2000)?.ScrollSpeed, () => Is.EqualTo(1).Within(1e-6));

            waitForComposeScreen();
            AddStep("undo", () => Editor.Undo());
            AddAssert("green lines gone", () => effectAt(1000) == null && effectAt(2000) == null);
            AddAssert("still on", () => keeper.Enabled.Value);

            clickMenuItem();
            AddAssert("off", () => !keeper.Enabled.Value);
            AddAssert("removed from the store", () => !isStored());
        }

        [Test]
        public void TestUntickingEffectMakesBarAutomatic()
        {
            AddStep("a 188 BPM bar at 0.8", () => setBars(0.8));
            AddStep("switch on", () => keeper.SwitchOn());
            waitForComposeScreen();

            AddStep("timing screen", () => Editor.Mode.Value = EditorScreenMode.Timing);
            AddUntilStep("wait for timing screen", () => timingScreen?.IsLoaded == true && effectCheckbox() != null);
            AddStep("select the bar", () => timingScreen!.SelectedGroup.Value = EditorBeatmap.ControlPointInfo.GroupAt(1000));
            AddAssert("effect ticked", () => effectCheckbox()!.Current.Value);

            AddStep("untick effect", () => effectCheckbox()!.Current.Value = false);
            AddUntilStep("automatic value written", () => effectAt(1000)?.ScrollSpeed, () => Is.EqualTo(276 / 188.0).Within(1e-6));
            AddAssert("effect ticked again", () => effectCheckbox()!.Current.Value);

            AddStep("undo", () => Editor.Undo());
            AddAssert("0.8 again", () => effectAt(1000)?.ScrollSpeed, () => Is.EqualTo(0.8));
        }

        [Test]
        public void TestPlacedNoteThatMovesTheBaseIsKeptInOneUndoStep()
        {
            AddStep("disable seek on placement", () => config.SetValue(OsuSetting.EditorAutoSeekOnPlacement, false));

            // timing first, notes later: without notes the 80 BPM intro is the base, and the 276 part is compensated against it.
            AddStep("time the song, no notes", () =>
            {
                EditorBeatmap.BeginChange();
                EditorBeatmap.Clear();
                EditorBeatmap.ControlPointInfo.Clear();
                EditorBeatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 60000 / 80.0 });
                EditorBeatmap.ControlPointInfo.Add(5000, new TimingControlPoint { BeatLength = 60000 / 276.0 });
                EditorBeatmap.ControlPointInfo.Add(5000, new EffectControlPoint { ScrollSpeed = 80.0 / 276 });
                EditorBeatmap.EndChange();
            });
            AddStep("seek into the 276 part", () => EditorClock.Seek(15000));
            AddStep("turn on", () => keeper.Enabled.Value = true);
            waitForComposeScreen();
            AddAssert("base is 80", () => ScrollSpeedKeeper.BaseBpm(EditorBeatmap), () => Is.EqualTo(80).Within(1e-6));

            placeNote();

            AddAssert("one note", () => EditorBeatmap.HitObjects, () => Has.Count.EqualTo(1));
            AddAssert("base is 276", () => ScrollSpeedKeeper.BaseBpm(EditorBeatmap), () => Is.EqualTo(276).Within(1e-6));
            AddAssert("intro rescaled", () => effectAt(0)?.ScrollSpeed, () => Is.EqualTo(276 / 80.0).Within(1e-6));
            AddAssert("276 part rescaled", () => effectAt(5000)?.ScrollSpeed, () => Is.EqualTo(1).Within(1e-6));
            AddUntilStep("compose screen works again", () => this.ChildrenOfType<Column>().Any());

            AddStep("undo", () => Editor.Undo());
            AddAssert("note gone", () => EditorBeatmap.HitObjects, () => Is.Empty);
            AddAssert("no intro green line", () => effectAt(0), () => Is.Null);
            AddAssert("276 part as before", () => effectAt(5000)?.ScrollSpeed, () => Is.EqualTo(80.0 / 276).Within(1e-6));

            waitForComposeScreen();
            AddStep("redo", () => Editor.Redo());
            AddAssert("note back", () => EditorBeatmap.HitObjects, () => Has.Count.EqualTo(1));
            AddAssert("intro rescaled again", () => effectAt(0)?.ScrollSpeed, () => Is.EqualTo(276 / 80.0).Within(1e-6));

            waitForComposeScreen();
            placeNote();
            AddAssert("another note placed", () => EditorBeatmap.HitObjects, () => Has.Count.EqualTo(2));
        }

        // 276 BPM, a 188 BPM bar at 1000 with the given green line, 276 BPM again at 2000.
        private void setBars(double? scrollSpeed)
        {
            EditorBeatmap.ControlPointInfo.Clear();
            EditorBeatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 60000 / 276.0 });
            EditorBeatmap.ControlPointInfo.Add(1000, new TimingControlPoint { BeatLength = 60000 / 188.0 });
            if (scrollSpeed != null)
                EditorBeatmap.ControlPointInfo.Add(1000, new EffectControlPoint { ScrollSpeed = scrollSpeed.Value });
            EditorBeatmap.ControlPointInfo.Add(2000, new TimingControlPoint { BeatLength = 60000 / 276.0 });
            EditorBeatmap.SaveState();
        }

        // Control point changes reload the compose screen in the background. Undo or redo during that can crash it (official code).
        private void waitForComposeScreen() => AddUntilStep("wait for compose screen", () => this.ChildrenOfType<Column>().Any());

        private void placeNote()
        {
            AddStep("select note placement tool", () => InputManager.Key(Key.Number2));
            AddStep("move mouse to a column", () => InputManager.MoveMouseTo(this.ChildrenOfType<Column>().ElementAt(EditorBeatmap.HitObjects.Count).ScreenSpaceDrawQuad.Centre));
            AddStep("place note", () => InputManager.Click(MouseButton.Left));
        }

        private TimingScreen? timingScreen => Editor.ChildrenOfType<TimingScreen>().SingleOrDefault();

        private OsuCheckbox? effectCheckbox() => Editor.ChildrenOfType<EffectSection>().SingleOrDefault()?.ChildrenOfType<OsuCheckbox>().FirstOrDefault();

        private EffectControlPoint? effectAt(double time) => EditorBeatmap.ControlPointInfo.GroupAt(time)?.ControlPoints.OfType<EffectControlPoint>().SingleOrDefault();

        private bool isStored() => new ScrollSpeedKeepingMaps(storage).IsOn(EditorBeatmap.BeatmapInfo.BeatmapSet!.ID, EditorBeatmap.BeatmapInfo.ID);

        private ToggleMenuItem menuItem() => Editor.ChildrenOfType<EditorMenuBar>().Single().Items.Single(i => i.Text.Value.ToString() == "Timing")
                                                   .Items.OfType<ToggleMenuItem>().Single(i => i.Text.Value.ToString() == menu_text);

        private void clickMenuItem()
        {
            AddStep("open Timing menu", () => drawableMenuItem("Timing").TriggerClick());
            AddStep("click switch", () => drawableMenuItem(menu_text).TriggerClick());
        }

        private Menu.DrawableMenuItem drawableMenuItem(string text) => this.ChildrenOfType<Menu.DrawableMenuItem>().First(item => item.Item.Text.Value.ToString() == text);
    }
}

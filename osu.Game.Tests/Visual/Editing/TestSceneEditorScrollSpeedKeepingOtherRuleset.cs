// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Framework.Testing;
using osu.Game.Graphics.UserInterface;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Osu;
using osu.Game.Screens.Edit.Components.Menus;
using osu.Game.Screens.Edit.ScrollSpeed;

namespace osu.Game.Tests.Visual.Editing
{
    /// <summary>
    /// Keeping the scroll speed on BPM changes is osu!mania only: other rulesets edit like upstream.
    /// </summary>
    public partial class TestSceneEditorScrollSpeedKeepingOtherRuleset : EditorTestScene
    {
        protected override Ruleset CreateEditorRuleset() => new OsuRuleset();

        [Test]
        public void TestAbsentOutsideMania()
        {
            AddAssert("no keeper", () => Editor.ChildrenOfType<ScrollSpeedKeeperComponent>(), () => Is.Empty);
            AddAssert("switch disabled", () => Editor.ChildrenOfType<EditorMenuBar>().Single().Items.Single(i => i.Text.Value.ToString() == "Timing")
                                                     .Items.OfType<ToggleMenuItem>().Single(i => i.Text.Value.ToString() == "Keep scroll speed on BPM changes (this difficulty)")
                                                     .Action.Disabled);
        }
    }
}

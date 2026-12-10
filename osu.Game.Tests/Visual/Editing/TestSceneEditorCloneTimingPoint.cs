// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Framework.Input;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Osu;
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

        private void pressShiftT()
        {
            InputManager.PressKey(Key.LShift);
            InputManager.Key(Key.T);
            InputManager.ReleaseKey(Key.LShift);
        }
    }
}

// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics.Audio;
using osu.Framework.Testing;
using osu.Game.Configuration;
using osu.Game.Rulesets.Mania.Edit;
using osu.Game.Rulesets.Mania.UI;
using osu.Game.Tests.Visual;
using osuTK;

namespace osu.Game.Rulesets.Mania.Tests.Editor
{
    public partial class TestSceneManiaPlayfieldWaveform : EditorTestScene
    {
        protected override Ruleset CreateEditorRuleset() => new ManiaRuleset();

        [Resolved]
        private OsuConfigManager config { get; set; } = null!;

        private ManiaPlayfieldWaveform waveform => this.ChildrenOfType<ManiaPlayfieldWaveform>().Single();
        private WaveformGraph graph => waveform.ChildrenOfType<WaveformGraph>().Single();
        private Stage stage => this.ChildrenOfType<Stage>().Single();

        public override void SetUpSteps()
        {
            AddStep("show playfield waveform", () => config.SetValue(OsuSetting.EditorPlayfieldWaveformOpacity, 1f));
            AddStep("hide speed changes", () => config.SetValue(OsuSetting.EditorShowSpeedChanges, false));

            base.SetUpSteps();
        }

        [Test]
        public void TestWaveformLinesUpWithNotes()
        {
            AddStep("seek to 1000", () => EditorClock.Seek(1000));
            AddUntilStep("waveform shown", () => waveform.Alpha == 1 && graph.Alpha == 1 && graph.DrawWidth > 0);

            AddAssert("start of waveform is at its start time", () => graphPositionAt(0),
                () => Is.EqualTo(stage.HitObjectContainer.ScreenSpacePositionAtTime(-Screens.Edit.Editor.WAVEFORM_VISUAL_OFFSET).Y).Within(1));

            AddAssert("end of waveform is at its end time", () => graphPositionAt(1),
                () => Is.EqualTo(stage.HitObjectContainer.ScreenSpacePositionAtTime(Beatmap.Value.Track.Length - Screens.Edit.Editor.WAVEFORM_VISUAL_OFFSET).Y).Within(1));

            AddAssert("waveform spans the stage", () => graph.ScreenSpaceDrawQuad.AABBFloat.Width, () => Is.EqualTo(waveform.ScreenSpaceDrawQuad.AABBFloat.Width).Within(1));
        }

        [Test]
        public void TestHiddenWithSpeedChanges()
        {
            AddUntilStep("waveform shown", () => graph.Alpha == 1);
            AddStep("show speed changes", () => config.SetValue(OsuSetting.EditorShowSpeedChanges, true));
            AddUntilStep("waveform hidden", () => graph.Alpha == 0);
        }

        [Test]
        public void TestOpacitySetting()
        {
            AddStep("set opacity to 0", () => config.SetValue(OsuSetting.EditorPlayfieldWaveformOpacity, 0f));
            AddUntilStep("waveform hidden", () => waveform.Alpha == 0);
        }

        /// <summary>
        /// The screen-space Y of a point along the graph's time axis, from 0 (start of track) to 1 (end of track).
        /// </summary>
        private float graphPositionAt(float progress) => graph.ToScreenSpace(new Vector2(graph.DrawWidth * progress, graph.DrawHeight / 2)).Y;
    }
}

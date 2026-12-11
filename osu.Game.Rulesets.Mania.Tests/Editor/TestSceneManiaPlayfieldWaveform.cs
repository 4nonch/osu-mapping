// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Diagnostics;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Extensions.ObjectExtensions;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Rulesets.Mania.Configuration;
using osu.Game.Rulesets.Mania.Edit;
using osu.Game.Rulesets.Mania.UI;
using osu.Game.Screens.Edit.Compose.Components.Timeline;
using osu.Game.Storyboards;
using osu.Game.Tests;
using osu.Game.Tests.Visual;
using osuTK;

namespace osu.Game.Rulesets.Mania.Tests.Editor
{
    public partial class TestSceneManiaPlayfieldWaveform : EditorTestScene
    {
        protected override Ruleset CreateEditorRuleset() => new ManiaRuleset();

        [Resolved]
        private OsuConfigManager config { get; set; } = null!;

        [Resolved]
        private AudioManager audio { get; set; } = null!;

        private ManiaPlayfieldWaveform waveform => this.ChildrenOfType<ManiaPlayfieldWaveform>().Single();
        private ManiaPlayfieldWaveform.PlayfieldWaveformGraph graph => waveform.Graph;
        private Stage stage => this.ChildrenOfType<Stage>().Single();
        private Timeline timeline => this.ChildrenOfType<Timeline>().Single();

        private ManiaRulesetConfigManager rulesetConfig => (ManiaRulesetConfigManager)RulesetConfigs.GetConfigFor(new ManiaRuleset()).AsNonNull();

        // A real track, so that the waveform has points to resample (the default test beatmap's virtual track has none).
        protected override WorkingBeatmap CreateWorkingBeatmap(IBeatmap beatmap, Storyboard? storyboard = null) => new WaveformTestBeatmap(audio, (Beatmap)beatmap);

        public override void SetUpSteps()
        {
            AddStep("show playfield waveform", () => config.SetValue(OsuSetting.EditorPlayfieldWaveformOpacity, 1f));
            AddStep("hide speed changes", () => config.SetValue(OsuSetting.EditorShowSpeedChanges, false));
            AddStep("scroll down", () => rulesetConfig.SetValue(ManiaRulesetSetting.ScrollDirection, ManiaScrollingDirection.Down));

            base.SetUpSteps();
        }

        [TearDownSteps]
        public void ResetSettings()
        {
            AddStep("reset settings", () =>
            {
                config.SetValue(OsuSetting.EditorPlayfieldWaveformOpacity, 0f);
                config.SetValue(OsuSetting.EditorShowSpeedChanges, false);
                rulesetConfig.SetValue(ManiaRulesetSetting.ScrollDirection, ManiaScrollingDirection.Down);
            });
        }

        [Test]
        public void TestWaveformLinesUpWithNotes()
        {
            AddStep("seek to 1000", () => EditorClock.Seek(1000));
            waitForSettled();
            assertLinedUp();
        }

        [Test]
        public void TestUpwardScroll()
        {
            AddStep("scroll up", () => rulesetConfig.SetValue(ManiaRulesetSetting.ScrollDirection, ManiaScrollingDirection.Up));
            AddStep("seek to 1000", () => EditorClock.Seek(1000));
            waitForSettled();
            assertLinedUp();
        }

        [Test]
        public void TestZoomResamplesOnce()
        {
            int countBefore = 0;
            int framesBefore = 0;

            waitForSettled();
            AddStep("store resize count", () =>
            {
                countBefore = graphResizeCount;
                framesBefore = zoomFrameCount;
            });

            AddStep("zoom in", () => timeline.Zoom *= 2);
            waitForSettled();
            waitRealTime(2 * ManiaPlayfieldWaveform.SETTLE_DELAY);

            AddAssert("zoom animated over several frames", () => zoomFrameCount - framesBefore, () => Is.GreaterThan(5));
            AddAssert("resized at most twice", () => graphResizeCount - countBefore, () => Is.InRange(1, 2));

            AddStep("store resize count", () => countBefore = graphResizeCount);
            AddStep("zoom out", () => timeline.Zoom /= 2);
            waitForSettled();
            waitRealTime(2 * ManiaPlayfieldWaveform.SETTLE_DELAY);
            AddAssert("resized at most twice", () => graphResizeCount - countBefore, () => Is.InRange(1, 2));
        }

        [Test]
        public void TestAlignmentDuringAndAfterZoom()
        {
            waitForSettled();

            AddStep("zoom in", () => timeline.Zoom *= 2);
            AddUntilStep("waveform stretched", () => stretch.X, () => Is.Not.EqualTo(1));
            assertLinedUp(false);

            waitForSettled();
            assertLinedUp();

            AddStep("zoom out", () => timeline.Zoom /= 2);
            AddUntilStep("waveform stretched", () => stretch.X, () => Is.Not.EqualTo(1));
            assertLinedUp(false);

            waitForSettled();
            assertLinedUp();
        }

        [Test]
        public void TestSettledGraphIsExact()
        {
            waitForSettled();
            AddStep("zoom in", () => timeline.Zoom *= 2);
            waitForSettled();

            AddAssert("stretch is exactly 1", () => stretch, () => Is.EqualTo(Vector2.One));
            AddAssert("graph length is exact", () => graph.DrawWidth, () => Is.EqualTo(stage.HitObjectContainer.LengthAtTime(0, Beatmap.Value.Track.Length)));
            AddAssert("graph height is exact", () => graph.DrawHeight, () => Is.EqualTo(waveform.DrawWidth));
        }

        [Test]
        public void TestPointCountCappedAtSource()
        {
            int sourcePointCount = 0;

            waitForSettled();
            AddStep("zoom in fully", () => timeline.Zoom = float.MaxValue);
            waitForSettled();

            AddStep("get source point count", () => sourcePointCount = Beatmap.Value.Waveform.GetPoints().Length);
            AddAssert("graph is longer than the source has points", () => graph.DrawWidth, () => Is.GreaterThan(sourcePointCount));
            AddAssert("point count doesn't exceed the source's", () => graph.RegeneratedPointCount, () => Is.LessThanOrEqualTo(sourcePointCount).And.GreaterThan(sourcePointCount * 0.99));
        }

        [Test]
        public void TestGraphReplacedAfterZoomingOut()
        {
            ManiaPlayfieldWaveform.PlayfieldWaveformGraph? initialGraph = null;
            ManiaPlayfieldWaveform.PlayfieldWaveformGraph? zoomedInGraph = null;

            waitForSettled();
            AddStep("store graph", () => initialGraph = graph);

            AddStep("zoom out fully", () => timeline.Zoom = float.MinValue);
            waitForSettled();
            AddStep("store graph", () => initialGraph = graph);

            AddStep("zoom in fully", () => timeline.Zoom = float.MaxValue);
            waitForSettled();
            AddAssert("graph not replaced", () => graph, () => Is.SameAs(initialGraph));
            AddStep("store graph", () => zoomedInGraph = graph);

            AddStep("zoom out fully", () => timeline.Zoom = float.MinValue);
            waitForSettled();
            AddAssert("graph replaced", () => graph, () => Is.Not.SameAs(zoomedInGraph));
            AddUntilStep("old graph removed", () => zoomedInGraph!.Parent, () => Is.Null);
            AddAssert("only one graph", () => waveform.ChildrenOfType<ManiaPlayfieldWaveform.PlayfieldWaveformGraph>().Count(), () => Is.EqualTo(1));
            assertLinedUp();
        }

        [Test]
        public void TestHiddenWithSpeedChanges()
        {
            waitForSettled();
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
        /// The scale stretching the graph from its settled size to the current one.
        /// </summary>
        private Vector2 stretch => graph.Parent!.Scale;

        /// <summary>
        /// The number of frames during which the timeline's zoom was animating.
        /// </summary>
        private int zoomFrameCount;

        /// <summary>
        /// The number of times the graph's size changed. A change of size is what makes the graph resample.
        /// </summary>
        private int graphResizeCount;

        private ManiaPlayfieldWaveform.PlayfieldWaveformGraph? lastGraph;
        private Vector2 lastGraphSize;

        /// <summary>
        /// The graph's regeneration count when it last changed size or was replaced.
        /// </summary>
        private int regenerationCountAtResize;

        protected override void Update()
        {
            base.Update();

            var currentTimeline = this.ChildrenOfType<Timeline>().SingleOrDefault();

            if (currentTimeline != null && currentTimeline.CurrentZoom.Value != currentTimeline.Zoom)
                zoomFrameCount++;

            var currentGraph = this.ChildrenOfType<ManiaPlayfieldWaveform>().SingleOrDefault()?.Graph;

            if (currentGraph == null)
                return;

            if (currentGraph != lastGraph || currentGraph.DrawSize != lastGraphSize)
            {
                if (currentGraph == lastGraph)
                    graphResizeCount++;

                lastGraph = currentGraph;
                lastGraphSize = currentGraph.DrawSize;
                regenerationCountAtResize = currentGraph.RegenerationCount;
            }
        }

        /// <summary>
        /// Waits until the zoom has finished, and the graph has been resampled at its exact size and is no longer stretched.
        /// </summary>
        private void waitForSettled() =>
            AddUntilStep("waveform settled", () => waveform.Alpha == 1 && graph.Alpha == 1
                                                   && timeline.CurrentZoom.Value == timeline.Zoom
                                                   && stretch == Vector2.One
                                                   && graph == lastGraph && graph.DrawSize == lastGraphSize
                                                   && graph.RegenerationCount > regenerationCountAtResize
                                                   && graph.RegeneratedPointCount > 0);

        private void waitRealTime(double milliseconds)
        {
            long start = 0;

            AddStep("start waiting", () => start = Stopwatch.GetTimestamp());
            AddUntilStep($"wait {milliseconds} ms", () => Stopwatch.GetElapsedTime(start).TotalMilliseconds >= milliseconds);
        }

        private void assertLinedUp(bool waitForIt = true)
        {
            const double start_time = -Screens.Edit.Editor.WAVEFORM_VISUAL_OFFSET;

            // Evaluated when the steps run: the beatmap isn't loaded yet when they're added.
            double endTime() => Beatmap.Value.Track.Length - Screens.Edit.Editor.WAVEFORM_VISUAL_OFFSET;

            if (waitForIt)
            {
                AddUntilStep("start of waveform is at its start time", () => graphPositionAt(0), () => Is.EqualTo(screenPositionAtTime(start_time)).Within(1));
                AddUntilStep("end of waveform is at its end time", () => graphPositionAt(1), () => Is.EqualTo(screenPositionAtTime(endTime())).Within(1));
            }
            else
            {
                AddAssert("start of waveform is at its start time", () => graphPositionAt(0), () => Is.EqualTo(screenPositionAtTime(start_time)).Within(1));
                AddAssert("end of waveform is at its end time", () => graphPositionAt(1), () => Is.EqualTo(screenPositionAtTime(endTime())).Within(1));
            }

            AddAssert("waveform spans the stage", () => graph.ScreenSpaceDrawQuad.AABBFloat.Width, () => Is.EqualTo(waveform.ScreenSpaceDrawQuad.AABBFloat.Width).Within(1));
        }

        private float screenPositionAtTime(double time) => stage.HitObjectContainer.ScreenSpacePositionAtTime(time).Y;

        /// <summary>
        /// The screen-space Y of a point along the graph's time axis, from 0 (start of track) to 1 (end of track).
        /// </summary>
        private float graphPositionAt(float progress) => graph.ToScreenSpace(new Vector2(graph.DrawWidth * progress, graph.DrawHeight / 2)).Y;
    }
}

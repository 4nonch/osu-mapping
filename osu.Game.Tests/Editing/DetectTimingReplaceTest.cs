// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Game.Audio.BeatDetection;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Beatmaps.Timing;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Osu.Beatmaps;
using osu.Game.Screens.Edit;
using osu.Game.Screens.Edit.Timing;

namespace osu.Game.Tests.Editing
{
    [TestFixture]
    public class DetectTimingReplaceTest
    {
        [Test]
        public void TestReplaceTimingPointsIsOneUndoableChange()
        {
            var beatmap = new EditorBeatmap(new OsuBeatmap { BeatmapInfo = { Ruleset = new OsuRuleset().RulesetInfo } });
            var handler = new BeatmapEditorChangeHandler(beatmap);

            beatmap.ControlPointInfo.Add(100, new TimingControlPoint { BeatLength = 300, TimeSignature = TimeSignature.SimpleTriple });
            beatmap.ControlPointInfo.Add(5000, new TimingControlPoint { BeatLength = 400 });
            beatmap.ControlPointInfo.Add(5000, new EffectControlPoint { KiaiMode = true });
            beatmap.ControlPointInfo.Add(8000, new EffectControlPoint { ScrollSpeed = 2 });

            DetectTimingButton.ReplaceTimingPoints(beatmap, new[]
            {
                new DetectedRedLine(-190, 150, false, string.Empty),
                new DetectedRedLine(20000, 120, true, "short section"),
            });

            Assert.That(beatmap.ControlPointInfo.TimingPoints.Select(t => (t.Time, t.BeatLength, t.TimeSignature)),
                Is.EqualTo(new[] { (-210.0, 400.0, TimeSignature.SimpleQuadruple), (19980.0, 500.0, TimeSignature.SimpleQuadruple) }), "shifted to map time");
            Assert.That(beatmap.ControlPointInfo.EffectPoints.Select(e => e.Time), Is.EqualTo(new[] { 5000.0, 8000.0 }), "effect points kept");
            Assert.That(beatmap.ControlPointInfo.Groups.Select(g => g.Time), Is.EqualTo(new[] { -210.0, 5000.0, 8000.0, 19980.0 }), "emptied groups removed");

            Assert.That(handler.CanUndo.Value, Is.True);
            handler.RestoreState(-1);

            Assert.That(handler.CanUndo.Value, Is.False);
            Assert.That(beatmap.ControlPointInfo.TimingPoints.Select(t => (t.Time, t.BeatLength)), Is.EqualTo(new[] { (100.0, 300.0), (5000.0, 400.0) }));
        }

        [TestCase(1000, 980)]
        [TestCase(10, -10)]
        [TestCase(-190, -210)]
        public void TestMapTime(double audioTime, double expected)
        {
            Assert.That(DetectTimingButton.ToMapTime(audioTime), Is.EqualTo(expected));
        }

        [Test]
        public void TestReportUsesMapTime()
        {
            var result = new TimingAnalysisResult();
            result.RedLines.Add(new DetectedRedLine(10000, 150, true, "beat/off-beat unclear, 50 % on beat", FirstDownbeatTime: 10400, AlternativeTime: 10200));
            result.CheckRegions.Add(new CheckRegion(8, 9.5, "no grid fits"));

            string report = DetectTimingButton.FormatReport(result);

            Assert.That(report, Does.Contain("Low confidence at 00:09:980 (150 BPM): if the off-beats are the beats, offset 00:10:180; first bar starts at 00:10:380; beat/off-beat unclear, 50 % on beat"));
            Assert.That(report, Does.Contain("Check 00:07:980–00:09:480: no grid fits"));
        }
    }
}

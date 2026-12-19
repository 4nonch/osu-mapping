// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;

namespace osu.Game.Screens.Edit.ScrollSpeed
{
    /// <summary>
    /// Keeps osu!mania scroll speed on BPM changes. A red line without a green line, or with one at base BPM ÷ bar BPM,
    /// is automatic and follows changes; any other value is manual and kept. On a base change, manual bars and lone green lines
    /// are scaled by new base ÷ old base.
    /// </summary>
    public static class ScrollSpeedKeeper
    {
        // for rounding only: the base comes from beat lengths rounded to 1e-3 ms.
        private const double automatic_tolerance = 1e-4;

        // Bar: the red line in the green line's group, null for a lone green line.
        public record GreenLine(TimingControlPoint? Bar, double ScrollSpeed, bool Automatic);

        /// <summary>
        /// Every green line at a commit, by instance (control points compare by value), so the next edit's changes can be told apart.
        /// </summary>
        public record State(double Base, IReadOnlyDictionary<EffectControlPoint, GreenLine> GreenLines);

        public record Result(int ChangedGreenLines, IReadOnlyList<double> AddedGreenLineTimes, IReadOnlyList<double> ClampedTimes, double NewBase, bool BaseChanged);

        /// <summary>
        /// The BPM osu!mania measures scroll speed against: the most common one by duration, up to the last hit object.
        /// </summary>
        public static double BaseBpm(IBeatmap beatmap) => 60000 / beatmap.GetMostCommonBeatLength();

        public static bool IsAutomatic(double scrollSpeed, double bpm, double baseBpm)
        {
            double automatic = clamp(baseBpm / bpm, out _);
            return Math.Abs(scrollSpeed - automatic) <= automatic_tolerance * automatic;
        }

        public static State Capture(IBeatmap beatmap, double baseBpm)
        {
            var greenLines = new Dictionary<EffectControlPoint, GreenLine>(ReferenceEqualityComparer.Instance);

            foreach (var group in beatmap.ControlPointInfo.Groups)
            {
                if (point<EffectControlPoint>(group) is not EffectControlPoint greenLine)
                    continue;

                var bar = point<TimingControlPoint>(group);
                greenLines[greenLine] = new GreenLine(bar, greenLine.ScrollSpeed, bar != null && IsAutomatic(greenLine.ScrollSpeed, bar.BPM, baseBpm));
            }

            return new State(baseBpm, greenLines);
        }

        /// <summary>
        /// Loading drops a green line equal to the previous one, so bars that carry a speed other than 1.0 (a green line in the file)
        /// get it back explicitly, unless it's their automatic value. The encoded beatmap stays the same.
        /// </summary>
        public static void MakeGreenLinesExplicit(IBeatmap beatmap, double baseBpm)
        {
            foreach (var group in beatmap.ControlPointInfo.Groups.ToArray())
            {
                var carried = beatmap.ControlPointInfo.EffectPointAt(group.Time);

                if (point<TimingControlPoint>(group) is not TimingControlPoint bar || point<EffectControlPoint>(group) != null
                    || carried.ScrollSpeed == EffectControlPoint.DEFAULT.ScrollSpeed || IsAutomatic(carried.ScrollSpeed, bar.BPM, baseBpm))
                    continue;

                // `ControlPointInfo.Add` would drop it as redundant.
                group.Add(carried.DeepClone());
            }
        }

        /// <summary>
        /// Applies the rule in place after an edit, compared with the state at the previous commit.
        /// A bar or green line that's new, retimed onto another bar, or typed in keeps its value: it's automatic only if that value is.
        /// </summary>
        public static Result Keep(State before, IBeatmap beatmap, double newBase)
        {
            var info = beatmap.ControlPointInfo;
            bool baseChanged = !almostEqual(before.Base, newBase);

            int changed = 0;
            var addedTimes = new List<double>();
            var clampedTimes = new List<double>();

            // in time order, so carried-over speeds include earlier changes.
            foreach (var group in info.Groups.ToArray())
            {
                var bar = point<TimingControlPoint>(group);
                var greenLine = point<EffectControlPoint>(group);

                if (greenLine == null)
                {
                    var carried = info.EffectPointAt(group.Time);

                    if (bar != null && !IsAutomatic(carried.ScrollSpeed, bar.BPM, newBase))
                    {
                        group.Add(new EffectControlPoint { ScrollSpeed = clamp(newBase / bar.BPM, out bool clamped), KiaiMode = carried.KiaiMode });
                        addedTimes.Add(group.Time);
                        count(clamped);
                    }
                }
                else if (before.GreenLines.TryGetValue(greenLine, out var old) && ReferenceEquals(old.Bar, bar) && old.ScrollSpeed == greenLine.ScrollSpeed)
                {
                    // automatic: to its new automatic value; manual or lone: scaled with the base.
                    double scrollSpeed = clamp(old.Automatic ? newBase / bar!.BPM : greenLine.ScrollSpeed * newBase / before.Base, out bool clamped);

                    if (old.Automatic ? !IsAutomatic(greenLine.ScrollSpeed, bar!.BPM, newBase) : baseChanged && !almostEqual(scrollSpeed, greenLine.ScrollSpeed))
                    {
                        greenLine.ScrollSpeed = scrollSpeed;
                        count(clamped);
                    }
                }

                void count(bool clamped)
                {
                    changed++;
                    if (clamped)
                        clampedTimes.Add(group.Time);
                }
            }

            return new Result(changed, addedTimes, clampedTimes, newBase, baseChanged);
        }

        private static double clamp(double scrollSpeed, out bool clamped)
        {
            var range = EffectControlPoint.DEFAULT.ScrollSpeedBindable;
            double result = Math.Clamp(scrollSpeed, range.MinValue, range.MaxValue);
            clamped = result != scrollSpeed;
            return result;
        }

        private static bool almostEqual(double a, double b) => Math.Abs(a - b) <= 1e-6 * Math.Max(Math.Abs(a), Math.Abs(b));

        private static T? point<T>(ControlPointGroup group) where T : ControlPoint => group.ControlPoints.OfType<T>().FirstOrDefault();
    }
}

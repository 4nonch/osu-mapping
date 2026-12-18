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
    /// Works out the effect point changes that keep every section's visible scroll speed after an edit,
    /// the way mappers compensate BPM changes with green lines by hand.
    /// </summary>
    /// <remarks>
    /// A bar is a group with a timing point; its green part is the effect point in the same group.
    /// A bar's speed lasts until the next bar, and a bar without a green part runs at visible speed 1.
    /// <list type="bullet">
    /// <item>Every effect point that existed before the edit keeps its visible speed, measured with the BPM
    /// at its old and new time and the old and new reference. An effect point whose scroll speed the edit itself
    /// changed is left as the mapper set it.</item>
    /// <item>A bar without an effect point that carried over a scroll speed other than 1 had a green part in the saved
    /// map (a re-sync bar after loading), so it keeps its visible speed too, getting an effect point where needed.</item>
    /// <item>A bar without a green part gets one at visible speed 1 where the scroll speed carried over from earlier
    /// would give another speed. Checked are bars the edit added, moved or re-timed, bars whose green part the edit
    /// removed, the first bar after every effect point the edit added or whose scroll speed changed,
    /// and every bar when the reference changed.</item>
    /// <item>Effect points the edit added are left as they are.</item>
    /// <item>Scroll speeds are clamped to the range an effect point accepts; clamped times are reported.</item>
    /// </list>
    /// </remarks>
    public static class ScrollSpeedKeeper
    {
        /// <summary>
        /// Works out the changes for an edit.
        /// </summary>
        /// <param name="before">The control points before the edit.</param>
        /// <param name="after">The beatmap after the edit.</param>
        /// <param name="referenceAfter">The reference BPM after the edit.</param>
        public static ScrollSpeedPlan Plan(ScrollSpeedSnapshot before, IBeatmap after, double referenceAfter)
        {
            var info = after.ControlPointInfo;
            double oldReference = before.Reference;
            bool referenceChanged = !VisibleScrollSpeed.AlmostEqual(oldReference, referenceAfter);
            bool relevant = referenceChanged;

            var updates = new List<ScrollSpeedPlan.Change>();
            var additions = new List<ScrollSpeedPlan.AddEffectPoint>();
            var clampedTimes = new SortedSet<double>();

            var barsToCheck = new HashSet<TimingControlPoint>(ReferenceEqualityComparer.Instance);
            var plannedScrollSpeeds = new Dictionary<EffectControlPoint, double>(ReferenceEqualityComparer.Instance);
            var speedChangedAt = new List<double>();

            int keptTimingPoints = 0;

            foreach (var timingPoint in info.TimingPoints)
            {
                if (before.TryGetState(timingPoint, out var state))
                {
                    keptTimingPoints++;
                    if (state.Time == timingPoint.Time && state.BeatLength == timingPoint.BeatLength)
                        continue;
                }

                barsToCheck.Add(timingPoint);
                relevant = true;
            }

            if (keptTimingPoints != before.TimingPoints.Count)
                relevant = true;

            int keptEffectPoints = 0;

            foreach (var effectPoint in info.EffectPoints)
            {
                if (!before.TryGetState(effectPoint, out var state))
                {
                    speedChangedAt.Add(effectPoint.Time);
                    relevant = true;
                    continue;
                }

                keptEffectPoints++;

                if (state.Time != effectPoint.Time)
                    relevant = true;

                if (state.ScrollSpeed != effectPoint.ScrollSpeed)
                {
                    // The mapper set this speed in this edit.
                    speedChangedAt.Add(effectPoint.Time);
                    relevant = true;
                    continue;
                }

                double visible = VisibleScrollSpeed.Visible(state.ScrollSpeed, before.BpmAt(state.Time), oldReference);
                double target = VisibleScrollSpeed.ScrollSpeedFor(visible, bpmAt(info, effectPoint.Time), referenceAfter);
                double scrollSpeed = VisibleScrollSpeed.Clamp(target, out bool clamped);

                if (clamped)
                    clampedTimes.Add(effectPoint.Time);

                if (VisibleScrollSpeed.AlmostEqual(scrollSpeed, effectPoint.ScrollSpeed))
                    continue;

                updates.Add(new ScrollSpeedPlan.UpdateScrollSpeed(effectPoint, effectPoint.Time, effectPoint.ScrollSpeed, scrollSpeed));
                plannedScrollSpeeds[effectPoint] = scrollSpeed;
                speedChangedAt.Add(effectPoint.Time);
            }

            if (keptEffectPoints != before.EffectPoints.Count)
            {
                relevant = true;

                // A bar whose green part was removed runs at visible speed 1 again.
                var kept = new HashSet<EffectControlPoint>(info.EffectPoints, ReferenceEqualityComparer.Instance);

                foreach (var removed in before.EffectPoints.Where(e => !kept.Contains(e.Point)))
                {
                    var bar = info.GroupAt(removed.Time)?.ControlPoints.OfType<TimingControlPoint>().FirstOrDefault();
                    if (bar != null)
                        barsToCheck.Add(bar);
                }
            }

            if (referenceChanged)
                barsToCheck.UnionWith(info.TimingPoints);

            // A speed set on a bar or a green line ends at the next bar.
            foreach (double time in speedChangedAt)
            {
                var nextBar = info.TimingPointAfter(time);
                if (nextBar != null)
                    barsToCheck.Add(nextBar);
            }

            foreach (var bar in info.TimingPoints)
            {
                if (info.GroupAt(bar.Time)?.ControlPoints.Any(p => p is EffectControlPoint) == true)
                    continue;

                double targetVisible = 1;

                if (before.TryGetState(bar, out var state) && hasImplicitGreenPart(before, state.Time))
                    targetVisible = before.VisibleAt(state.Time);
                else if (!barsToCheck.Contains(bar))
                    continue;

                double target = VisibleScrollSpeed.ScrollSpeedFor(targetVisible, bar.BPM, referenceAfter);
                double scrollSpeed = VisibleScrollSpeed.Clamp(target, out bool clamped);

                var (activeScrollSpeed, activeKiai) = activeEffectAt(info, bar.Time, plannedScrollSpeeds, additions);

                if (VisibleScrollSpeed.AlmostEqual(scrollSpeed, activeScrollSpeed))
                    continue;

                if (clamped)
                    clampedTimes.Add(bar.Time);

                additions.Add(new ScrollSpeedPlan.AddEffectPoint(bar.Time, scrollSpeed, activeKiai));
            }

            return new ScrollSpeedPlan(updates.Concat(additions).ToArray(), clampedTimes.ToArray(), relevant, oldReference, referenceAfter);
        }

        /// <summary>
        /// Works out the changes that move every section to a new reference BPM with the same visible speed.
        /// </summary>
        public static ScrollSpeedPlan PlanRebase(IBeatmap beatmap, double oldReference, double newReference)
            => Plan(ScrollSpeedSnapshot.Capture(beatmap, oldReference), beatmap, newReference);

        /// <summary>
        /// Applies a plan made for <paramref name="beatmap"/>'s current control points.
        /// </summary>
        public static void Apply(IBeatmap beatmap, ScrollSpeedPlan plan)
        {
            foreach (var change in plan.Changes)
            {
                switch (change)
                {
                    case ScrollSpeedPlan.UpdateScrollSpeed update:
                        update.Point.ScrollSpeed = update.NewScrollSpeed;
                        break;

                    case ScrollSpeedPlan.AddEffectPoint add:
                        beatmap.ControlPointInfo.Add(add.Time, new EffectControlPoint
                        {
                            ScrollSpeed = add.ScrollSpeed,
                            KiaiMode = add.KiaiMode,
                        });
                        break;

                    default:
                        throw new ArgumentOutOfRangeException(nameof(plan), change, "Unknown scroll speed change");
                }
            }
        }

        /// <summary>
        /// Whether a bar at <paramref name="time"/> without an effect point in its group had a green part before the edit.
        /// It had one when the scroll speed it carried over wasn't 1: saving writes a green line there, and loading the map
        /// again drops a green line equal to the previous one, which is how re-sync bars come back.
        /// A bar whose own effect point the edit removed has no green part any more.
        /// </summary>
        private static bool hasImplicitGreenPart(ScrollSpeedSnapshot before, double time)
        {
            if (before.EffectPoints.Any(e => e.Time == time))
                return false;

            return !VisibleScrollSpeed.AlmostEqual(before.ScrollSpeedAt(time), EffectControlPoint.DEFAULT.ScrollSpeed);
        }

        private static double bpmAt(ControlPointInfo info, double time) => info.TimingPointAt(time).BPM;

        /// <summary>
        /// The effect active at <paramref name="time"/>, with the plan so far applied.
        /// <paramref name="additions"/> are in time order and none is later than <paramref name="time"/>.
        /// </summary>
        private static (double scrollSpeed, bool kiai) activeEffectAt(ControlPointInfo info, double time,
                                                                      Dictionary<EffectControlPoint, double> plannedScrollSpeeds,
                                                                      List<ScrollSpeedPlan.AddEffectPoint> additions)
        {
            var existing = info.EffectPointAt(time);
            var lastAddition = additions.LastOrDefault();

            if (lastAddition != null && (ReferenceEquals(existing, EffectControlPoint.DEFAULT) || lastAddition.Time > existing.Time))
                return (lastAddition.ScrollSpeed, lastAddition.KiaiMode);

            double scrollSpeed = plannedScrollSpeeds.TryGetValue(existing, out double planned) ? planned : existing.ScrollSpeed;
            return (scrollSpeed, existing.KiaiMode);
        }
    }
}

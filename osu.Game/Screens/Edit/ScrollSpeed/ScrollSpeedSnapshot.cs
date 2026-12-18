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
    /// The timing and effect points of a beatmap as they were before an edit, kept by instance,
    /// so <see cref="ScrollSpeedKeeper"/> can tell which points an edit added, moved or changed.
    /// </summary>
    public class ScrollSpeedSnapshot
    {
        public record TimingPointState(TimingControlPoint Point, double Time, double BeatLength)
        {
            public double Bpm => VisibleScrollSpeed.BpmFromBeatLength(BeatLength);
        }

        public record EffectPointState(EffectControlPoint Point, double Time, double ScrollSpeed, bool KiaiMode);

        /// <summary>
        /// Timing points, ordered by time.
        /// </summary>
        public IReadOnlyList<TimingPointState> TimingPoints { get; }

        /// <summary>
        /// Effect points, ordered by time.
        /// </summary>
        public IReadOnlyList<EffectPointState> EffectPoints { get; }

        /// <summary>
        /// The BPM visible scroll speed was measured against.
        /// </summary>
        public double Reference { get; }

        private readonly Dictionary<TimingControlPoint, TimingPointState> timingByInstance;
        private readonly Dictionary<EffectControlPoint, EffectPointState> effectByInstance;

        private ScrollSpeedSnapshot(IReadOnlyList<TimingPointState> timingPoints, IReadOnlyList<EffectPointState> effectPoints, double reference)
        {
            TimingPoints = timingPoints;
            EffectPoints = effectPoints;
            Reference = reference;

            // Control points compare by value, so instances must be matched by reference.
            timingByInstance = timingPoints.ToDictionary<TimingPointState, TimingControlPoint>(t => t.Point, ReferenceEqualityComparer.Instance);
            effectByInstance = effectPoints.ToDictionary<EffectPointState, EffectControlPoint>(e => e.Point, ReferenceEqualityComparer.Instance);
        }

        public static ScrollSpeedSnapshot Capture(IBeatmap beatmap, IScrollSpeedReference reference) => Capture(beatmap, reference.GetReference(beatmap));

        public static ScrollSpeedSnapshot Capture(IBeatmap beatmap, double reference)
        {
            var info = beatmap.ControlPointInfo;

            return new ScrollSpeedSnapshot(
                info.TimingPoints.Select(t => new TimingPointState(t, t.Time, t.BeatLength)).ToArray(),
                info.EffectPoints.Select(e => new EffectPointState(e, e.Time, e.ScrollSpeed, e.KiaiMode)).ToArray(),
                reference);
        }

        public bool TryGetState(TimingControlPoint point, out TimingPointState state) => timingByInstance.TryGetValue(point, out state!);

        public bool TryGetState(EffectControlPoint point, out EffectPointState state) => effectByInstance.TryGetValue(point, out state!);

        /// <summary>
        /// The BPM active at <paramref name="time"/>: the last timing point at or before it,
        /// or the first one before any timing point (like <see cref="ControlPointInfo.TimingPointAt"/>).
        /// </summary>
        public double BpmAt(double time)
        {
            if (TimingPoints.Count == 0)
                return VisibleScrollSpeed.BpmFromBeatLength(TimingControlPoint.DEFAULT_BEAT_LENGTH);

            int index = lastIndexAtOrBefore(TimingPoints, t => t.Time, time);
            return TimingPoints[Math.Max(index, 0)].Bpm;
        }

        /// <summary>
        /// The stored scroll speed active at <paramref name="time"/>: the last effect point at or before it, or 1.
        /// </summary>
        public double ScrollSpeedAt(double time)
        {
            int index = lastIndexAtOrBefore(EffectPoints, e => e.Time, time);
            return index < 0 ? EffectControlPoint.DEFAULT.ScrollSpeed : EffectPoints[index].ScrollSpeed;
        }

        /// <summary>
        /// The visible scroll speed at <paramref name="time"/>, measured against <see cref="Reference"/>.
        /// </summary>
        public double VisibleAt(double time) => VisibleScrollSpeed.Visible(ScrollSpeedAt(time), BpmAt(time), Reference);

        private static int lastIndexAtOrBefore<T>(IReadOnlyList<T> list, Func<T, double> timeOf, double time)
        {
            int low = 0;
            int high = list.Count - 1;
            int result = -1;

            while (low <= high)
            {
                int mid = low + (high - low) / 2;

                if (timeOf(list[mid]) <= time)
                {
                    result = mid;
                    low = mid + 1;
                }
                else
                    high = mid - 1;
            }

            return result;
        }
    }
}

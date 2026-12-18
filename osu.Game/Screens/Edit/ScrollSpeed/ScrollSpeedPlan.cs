// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using osu.Game.Beatmaps.ControlPoints;

namespace osu.Game.Screens.Edit.ScrollSpeed
{
    /// <summary>
    /// The changes <see cref="ScrollSpeedKeeper"/> works out to keep every section's visible scroll speed after an edit.
    /// </summary>
    public class ScrollSpeedPlan
    {
        public abstract record Change(double Time);

        /// <summary>
        /// Give an existing effect point a new scroll speed.
        /// </summary>
        public record UpdateScrollSpeed(EffectControlPoint Point, double Time, double OldScrollSpeed, double NewScrollSpeed) : Change(Time);

        /// <summary>
        /// Add an effect point to the timing point's group at <see cref="Change.Time"/>.
        /// </summary>
        public record AddEffectPoint(double Time, double ScrollSpeed, bool KiaiMode) : Change(Time);

        /// <summary>
        /// The changes, updates first, then additions in time order.
        /// </summary>
        public IReadOnlyList<Change> Changes { get; }

        /// <summary>
        /// Times of changes whose scroll speed was clamped to the range an effect point accepts,
        /// so the visible speed there couldn't be kept.
        /// </summary>
        public IReadOnlyList<double> ClampedTimes { get; }

        /// <summary>
        /// Whether the edit changed anything visible scroll speed depends on:
        /// timing points, effect points' times or scroll speeds, or the reference BPM.
        /// </summary>
        public bool HasRelevantChanges { get; }

        public double OldReference { get; }

        public double NewReference { get; }

        public bool ReferenceChanged => !VisibleScrollSpeed.AlmostEqual(OldReference, NewReference);

        public bool IsEmpty => Changes.Count == 0;

        public ScrollSpeedPlan(IReadOnlyList<Change> changes, IReadOnlyList<double> clampedTimes, bool hasRelevantChanges, double oldReference, double newReference)
        {
            Changes = changes;
            ClampedTimes = clampedTimes;
            HasRelevantChanges = hasRelevantChanges;
            OldReference = oldReference;
            NewReference = newReference;
        }
    }
}

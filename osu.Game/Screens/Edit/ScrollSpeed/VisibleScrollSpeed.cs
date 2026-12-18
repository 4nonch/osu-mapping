// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Game.Beatmaps.ControlPoints;

namespace osu.Game.Screens.Edit.ScrollSpeed
{
    /// <summary>
    /// Conversions between a stored scroll speed (SV) and the speed a section visibly scrolls at.
    /// The visible speed is measured against a reference BPM: V = SV × BPM / reference.
    /// In osu!mania the reference is the beatmap's most common BPM, so V is exactly the on-screen multiplier.
    /// </summary>
    public static class VisibleScrollSpeed
    {
        /// <summary>
        /// Two speeds closer than this, relative to the larger one, count as equal.
        /// </summary>
        public const double RELATIVE_TOLERANCE = 1e-6;

        public static double MinScrollSpeed => EffectControlPoint.DEFAULT.ScrollSpeedBindable.MinValue;

        public static double MaxScrollSpeed => EffectControlPoint.DEFAULT.ScrollSpeedBindable.MaxValue;

        /// <summary>
        /// The visible speed of a section at <paramref name="bpm"/> with stored scroll speed <paramref name="scrollSpeed"/>.
        /// </summary>
        public static double Visible(double scrollSpeed, double bpm, double reference) => scrollSpeed * bpm / reference;

        /// <summary>
        /// The stored scroll speed that makes a section at <paramref name="bpm"/> scroll at <paramref name="visible"/>.
        /// Not clamped: see <see cref="Clamp"/>.
        /// </summary>
        public static double ScrollSpeedFor(double visible, double bpm, double reference) => visible * reference / bpm;

        /// <summary>
        /// Clamps a stored scroll speed to the range an effect point accepts.
        /// </summary>
        /// <param name="scrollSpeed">The scroll speed to clamp.</param>
        /// <param name="clamped">Whether the value was outside the range.</param>
        public static double Clamp(double scrollSpeed, out bool clamped)
        {
            double result = Math.Clamp(scrollSpeed, MinScrollSpeed, MaxScrollSpeed);
            clamped = result != scrollSpeed;
            return result;
        }

        public static bool AlmostEqual(double a, double b) => Math.Abs(a - b) <= RELATIVE_TOLERANCE * Math.Max(Math.Abs(a), Math.Abs(b));

        public static double BpmFromBeatLength(double beatLength) => 60000 / beatLength;
    }
}

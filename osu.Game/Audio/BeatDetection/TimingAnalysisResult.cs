// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;

namespace osu.Game.Audio.BeatDetection
{
    public class TimingAnalysisResult
    {
        /// <summary>
        /// One red line per constant-BPM section, strictly increasing in time.
        /// </summary>
        public readonly List<DetectedRedLine> RedLines = new List<DetectedRedLine>();

        /// <summary>
        /// Time ranges the user should check by ear, sorted by start.
        /// </summary>
        public readonly List<CheckRegion> CheckRegions = new List<CheckRegion>();
    }

    /// <param name="Time">Offset in milliseconds. Negative only if the song starts on an off-beat.</param>
    /// <param name="Bpm">Rounded to an integer, .5, .1 or .01.</param>
    /// <param name="LowConfidence">Whether the phase, tempo octave or tempo stability is doubtful (see <paramref name="Note"/>).</param>
    /// <param name="Note">Human-readable remarks, may be empty.</param>
    /// <param name="FirstDownbeatTime">The first bar start in milliseconds, if the red line could not go on one.</param>
    /// <param name="AlternativeTime">The red line's offset in milliseconds if the off-beats are the real beats, if beat and off-beat are hard to tell apart.</param>
    public record DetectedRedLine(int Time, double Bpm, bool LowConfidence, string Note, int? FirstDownbeatTime = null, int? AlternativeTime = null);

    /// <param name="From">Start in seconds.</param>
    /// <param name="To">End in seconds.</param>
    /// <param name="Reason">Why the range should be checked.</param>
    public record CheckRegion(double From, double To, string Reason);
}

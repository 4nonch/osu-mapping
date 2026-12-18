// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Beatmaps;

namespace osu.Game.Screens.Edit.ScrollSpeed
{
    /// <summary>
    /// osu!mania measures scroll speed against the beatmap's most common BPM by duration,
    /// which follows the timing and the hit objects (<see cref="IBeatmap.GetMostCommonBeatLength"/>).
    /// </summary>
    public class MostCommonBpmReference : IScrollSpeedReference
    {
        public double GetReference(IBeatmap beatmap) => VisibleScrollSpeed.BpmFromBeatLength(beatmap.GetMostCommonBeatLength());
    }
}

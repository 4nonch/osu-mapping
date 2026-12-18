// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Beatmaps;

namespace osu.Game.Screens.Edit.ScrollSpeed
{
    /// <summary>
    /// The BPM that visible scroll speed is measured against in a ruleset (see <see cref="VisibleScrollSpeed"/>).
    /// </summary>
    public interface IScrollSpeedReference
    {
        double GetReference(IBeatmap beatmap);
    }
}

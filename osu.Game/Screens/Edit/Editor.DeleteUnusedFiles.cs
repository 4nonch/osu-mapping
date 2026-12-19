// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Beatmaps;
using osu.Game.Screens.Edit.ImportDifficulty;

namespace osu.Game.Screens.Edit
{
    public partial class Editor
    {
        /// <summary>
        /// Delete the given difficulty along with the files of the set which only it used.
        /// </summary>
        private void deleteDifficultyAndUnusedFiles(BeatmapInfo difficulty)
        {
            DifficultyDeleter.Delete(beatmapManager, realm, difficulty);
            removeMainDifficultyDesignation(difficulty);
            removeScrollSpeedKeeping(difficulty);
        }
    }
}

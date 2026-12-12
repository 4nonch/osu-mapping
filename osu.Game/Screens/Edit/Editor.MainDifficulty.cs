// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Allocation;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Game.Beatmaps;
using osu.Game.Graphics.UserInterface;
using osu.Game.Screens.Edit.Components.Menus;
using osu.Game.Screens.Edit.ImportDifficulty;

namespace osu.Game.Screens.Edit
{
    public partial class Editor
    {
        [Resolved]
        private Storage storage { get; set; } = null!;

        private MainDifficultyDesignations mainDifficultyDesignations => new MainDifficultyDesignations(storage);

        private EditorMenuItem setAsMainDifficultyMenuItem = null!;

        private EditorMenuItem createSetAsMainDifficultyMenuItem()
        {
            setAsMainDifficultyMenuItem = new EditorMenuItem("Set as main difficulty", MenuItemType.Standard, SetAsMainDifficulty);

            // not in `saveRelatedMenuItems`, as those get enabled whenever a save completes.
            MutationTracker.InProgress.BindValueChanged(_ => updateSetAsMainDifficultyState());
            // restoring must come first, so that the menu item reflects its result.
            Saved += restoreDesignatedMainDifficulty;
            Saved += updateSetAsMainDifficultyState;
            updateSetAsMainDifficultyState();

            return setAsMainDifficultyMenuItem;
        }

        private void updateSetAsMainDifficultyState()
            => setAsMainDifficultyMenuItem.Action.Disabled = MutationTracker.InProgress.Value || (!isNewBeatmap && MainDifficulty.IsMain(editorBeatmap.BeatmapInfo));

        /// <summary>
        /// Saving re-adds the saved difficulty's .osu file at the end of the set, so put a designated main difficulty back in front.
        /// </summary>
        /// <remarks>
        /// Only the set's order in the database changes, not the edited beatmap, so the editor's saved state (and unsaved changes detection) is unaffected.
        /// </remarks>
        private void restoreDesignatedMainDifficulty()
        {
            try
            {
                MainDifficulty.RestoreDesignated(beatmapManager, realm, mainDifficultyDesignations, editorBeatmap.BeatmapInfo.BeatmapSet!);
            }
            catch (Exception ex)
            {
                Logger.Error(ex, $"Failed to keep the main difficulty first: {ex.Message}");
            }
        }

        /// <summary>
        /// Make the current difficulty the one song select shows the set's metadata and background of, including after exporting.
        /// The choice is remembered, so that saving keeps it first.
        /// </summary>
        public void SetAsMainDifficulty()
        {
            // mirrors `CreateNewDifficulty()`: a new beatmap has no file to move yet.
            if (isNewBeatmap)
            {
                dialogOverlay.Push(new SaveRequiredPopupDialog(() => attemptMutationOperation(() =>
                {
                    if (!Save())
                        return false;

                    SetAsMainDifficulty();
                    return true;
                })));

                return;
            }

            try
            {
                MainDifficulty.Designate(beatmapManager, realm, mainDifficultyDesignations, editorBeatmap.BeatmapInfo);
                onScreenDisplay?.Display(new BeatmapEditorToast("Set as main difficulty", editorBeatmap.BeatmapInfo.GetDisplayTitle()));
            }
            catch (Exception ex)
            {
                Logger.Error(ex, $"Failed to set the main difficulty: {ex.Message}");
            }

            updateSetAsMainDifficultyState();
        }

        /// <summary>
        /// Forget the designation of a deleted main difficulty.
        /// </summary>
        private void removeMainDifficultyDesignation(BeatmapInfo deletedDifficulty)
            => mainDifficultyDesignations.Remove(deletedDifficulty.BeatmapSet!.ID, deletedDifficulty.ID);
    }
}

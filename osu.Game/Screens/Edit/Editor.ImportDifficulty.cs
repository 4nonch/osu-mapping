// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.UserInterface;
using osu.Game.Graphics.UserInterface;
using osu.Game.Screens.Edit.Components.Menus;
using osu.Game.Screens.Edit.ImportDifficulty;
using osuTK.Graphics;

namespace osu.Game.Screens.Edit
{
    public partial class Editor
    {
        private Container? importDifficultyLayer;
        private ImportDifficultyOverlay? importDifficultyOverlay;

        private IEnumerable<MenuItem> createMappingFileMenuItems()
        {
            yield return createImportDifficultyMenuItem();
            yield return createSetAsMainDifficultyMenuItem();
        }

        private EditorMenuItem createImportDifficultyMenuItem()
        {
            var item = new EditorMenuItem("Import difficulty from another beatmap...", MenuItemType.Standard, ShowImportDifficultyPicker);
            // disabled while a save is in progress.
            saveRelatedMenuItems.Add(item);
            return item;
        }

        /// <summary>
        /// Show the picker for importing a difficulty from another beatmap set into the current one.
        /// </summary>
        public void ShowImportDifficultyPicker()
        {
            // mirrors `CreateNewDifficulty()`: a new beatmap must be saved before difficulties can be added to it.
            if (isNewBeatmap)
            {
                dialogOverlay.Push(new SaveRequiredPopupDialog(() => attemptMutationOperation(() =>
                {
                    if (!Save())
                        return false;

                    ShowImportDifficultyPicker();
                    return true;
                })));

                return;
            }

            importDifficultyLayer?.Expire();

            Box dim;

            // the overlay lives inside the editor screen, so it can't use the game-wide dim (that would dim the overlay too). dim the editor locally instead.
            AddInternal(importDifficultyLayer = new Container
            {
                RelativeSizeAxes = Axes.Both,
                Depth = float.MinValue,
                Children = new Drawable[]
                {
                    dim = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = Color4.Black,
                        Alpha = 0,
                    },
                    importDifficultyOverlay = new ImportDifficultyOverlay(editorBeatmap.BeatmapInfo.Ruleset, editorBeatmap.BeatmapInfo.BeatmapSet!.ID)
                    {
                        Selected = ImportDifficulty,
                    },
                }
            });

            importDifficultyOverlay.State.BindValueChanged(state => dim.FadeTo(state.NewValue == Visibility.Visible ? 0.5f : 0, 300, Easing.OutQuint), true);
            importDifficultyOverlay.Show();
        }

        /// <summary>
        /// Copy the given difficulty from another beatmap set into the current set and switch to it.
        /// </summary>
        /// <remarks>
        /// As with any other difficulty switch, unsaved changes to the current difficulty will prompt for saving first.
        /// </remarks>
        public void ImportDifficulty(Guid sourceBeatmapID)
        {
            importDifficultyOverlay?.Hide();

            var state = GetState(editorBeatmap.BeatmapInfo.Ruleset);
            // the imported difficulty most likely uses a different track.
            state.Time = 0;

            switchingDifficulty = true;
            loader?.ScheduleImportDifficulty(editorBeatmap.BeatmapInfo, sourceBeatmapID, state);
        }
    }
}

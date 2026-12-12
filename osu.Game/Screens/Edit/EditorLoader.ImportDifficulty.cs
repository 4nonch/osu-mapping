// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Allocation;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Logging;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.Overlays;
using osu.Game.Overlays.Notifications;
using osu.Game.Screens.Edit.ImportDifficulty;

namespace osu.Game.Screens.Edit
{
    public partial class EditorLoader
    {
        [Resolved]
        private RealmAccess realmAccess { get; set; } = null!;

        [Resolved]
        private INotificationOverlay? notificationOverlay { get; set; }

        /// <summary>
        /// Copy the difficulty <paramref name="sourceBeatmapID"/> from another beatmap set into the set of <paramref name="referenceBeatmapInfo"/>, then switch to the copy.
        /// </summary>
        public void ScheduleImportDifficulty(BeatmapInfo referenceBeatmapInfo, Guid sourceBeatmapID, EditorState editorState)
            => scheduleDifficultySwitch(() =>
            {
                try
                {
                    // fetch fresh detached references to avoid polluting model instances attached to cached working beatmaps.
                    var targetBeatmapSet = beatmapManager.QueryBeatmap(b => b.ID == referenceBeatmapInfo.ID)?.BeatmapSet
                                           ?? throw new InvalidOperationException("The current beatmap could not be found.");
                    var sourceBeatmap = beatmapManager.QueryBeatmap(b => b.ID == sourceBeatmapID)
                                        ?? throw new InvalidOperationException("The difficulty to import could not be found.");

                    var result = DifficultyImporter.Import(beatmapManager, realmAccess, targetBeatmapSet, sourceBeatmap);

                    string summary = result.GetSummary();
                    Logger.Log(summary);

                    notificationOverlay?.Post(new SimpleNotification
                    {
                        Icon = result.Warnings.Count > 0 ? FontAwesome.Solid.ExclamationTriangle : FontAwesome.Solid.FileImport,
                        Text = summary,
                    });

                    return result.Beatmap;
                }
                catch (Exception ex)
                {
                    Logger.Error(ex, $"Failed to import difficulty: {ex.Message}");
                    return Beatmap.Value;
                }
            }, editorState);
    }
}

// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Game.Beatmaps;
using osu.Game.Screens.Edit.ImportDifficulty;
using osu.Game.Screens.Edit.ScrollSpeed;
using Realms;

namespace osu.Game.Database
{
    /// <summary>
    /// The small files in the data folder in which this client keeps per-beatmap choices outside the database (such as <see cref="MainDifficultyDesignations"/>).
    /// Their entries are removed when the beatmaps go away, so that the files don't keep growing:
    /// <list type="bullet">
    /// <item>when a beatmap set is deleted (marked as pending deletion, however that happens), its entries are removed;</item>
    /// <item>a sync with the official client replaces the whole library, so <see cref="DeleteAll"/> removes the files (<see cref="OfficialSyncApplier"/>).</item>
    /// </list>
    /// A set restored after deletion doesn't get its entries back.
    /// </summary>
    /// <remarks>
    /// A new per-beatmap file is added to <see cref="FILENAMES"/> and <see cref="removeSets"/>.
    /// </remarks>
    public partial class LocalBeatmapFiles : Component
    {
        /// <summary>
        /// Every per-beatmap file, by name in the data folder.
        /// </summary>
        public static readonly IReadOnlyList<string> FILENAMES = new[]
        {
            MainDifficultyDesignations.FILENAME,
            ScrollSpeedKeepingMaps.FILENAME,
        };

        [Resolved]
        private RealmAccess realm { get; set; } = null!;

        [Resolved]
        private Storage storage { get; set; } = null!;

        private IDisposable? deletedSetsSubscription;

        /// <summary>
        /// Deletes every per-beatmap file in <paramref name="storage"/>.
        /// </summary>
        public static void DeleteAll(Storage storage)
        {
            foreach (string filename in FILENAMES)
            {
                try
                {
                    storage.Delete(filename);
                }
                catch (Exception e)
                {
                    Logger.Log($"Couldn't delete {filename}: {e.Message}", LoggingTarget.Database, LogLevel.Important);
                }
            }
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            deletedSetsSubscription = realm.RegisterForNotifications(r => r.All<BeatmapSetInfo>().Where(s => s.DeletePending), deletedSetsChanged);
        }

        private void deletedSetsChanged(IRealmCollection<BeatmapSetInfo> sender, ChangeSet? changes)
        {
            // the first callback has every set pending deletion (purged at the next start), later ones only the sets deleted since.
            var deleted = changes == null ? sender.ToList() : changes.InsertedIndices.Select(i => sender[i]).ToList();

            if (deleted.Count > 0)
                removeSets(storage, deleted);
        }

        private static void removeSets(Storage storage, IReadOnlyCollection<BeatmapSetInfo> sets)
        {
            new MainDifficultyDesignations(storage).RemoveSets(sets.Select(s => s.ID));
            new ScrollSpeedKeepingMaps(storage).RemoveSets(sets.Select(s => s.ID));
        }

        protected override void Dispose(bool isDisposing)
        {
            deletedSetsSubscription?.Dispose();
            base.Dispose(isDisposing);
        }
    }
}

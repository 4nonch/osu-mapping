// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using osu.Framework.Logging;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.Extensions;
using osu.Game.Models;
using Realms;

namespace osu.Game.Screens.Edit.ImportDifficulty
{
    /// <summary>
    /// The main difficulty is the one song select shows the set's metadata and background of.
    /// Before the set is uploaded, it is the first of the set's difficulties, and an import creates difficulties in the order of their (root-level) .osu files.
    /// The first upload assigns beatmap IDs in that order, and from then on the website and song select use the difficulty with the lowest beatmap ID instead,
    /// so reordering no longer has any effect (see <see cref="MainDifficultyCoverExport"/>).
    /// </summary>
    public static class MainDifficulty
    {
        /// <summary>
        /// Whether <paramref name="set"/> was uploaded, that is, any of its difficulties has a beatmap ID.
        /// </summary>
        public static bool IsPublished(BeatmapSetInfo set) => set.Beatmaps.Any(b => b.OnlineID > 0);

        /// <summary>
        /// The difficulty of a published <paramref name="set"/> with the lowest beatmap ID, or <c>null</c> if the set is not published.
        /// </summary>
        public static BeatmapInfo? GetLowestOnlineID(BeatmapSetInfo set)
            => set.Beatmaps.Where(b => b.OnlineID > 0).MinBy(b => b.OnlineID);

        /// <summary>
        /// Whether <paramref name="beatmapInfo"/> is the main difficulty of its set:
        /// for a published set (<see cref="IsPublished"/>), the difficulty with the lowest beatmap ID; otherwise see <see cref="IsFirst"/>.
        /// </summary>
        public static bool IsMain(BeatmapInfo beatmapInfo)
        {
            var set = beatmapInfo.BeatmapSet!;

            if (IsPublished(set))
                return beatmapInfo.OnlineID > 0 && GetLowestOnlineID(set)!.ID == beatmapInfo.ID;

            return IsFirst(beatmapInfo);
        }

        /// <summary>
        /// Whether <paramref name="beatmapInfo"/> is first in both its set's difficulties and its set's .osu files.
        /// </summary>
        public static bool IsFirst(BeatmapInfo beatmapInfo)
        {
            var set = beatmapInfo.BeatmapSet!;

            return set.Beatmaps.FirstOrDefault()?.ID == beatmapInfo.ID
                   && set.Files.FirstOrDefault(isRootBeatmapFile)?.File.Hash == beatmapInfo.Hash;
        }

        /// <summary>
        /// Move <paramref name="beatmapInfo"/> and its .osu file to the front of its set. File contents are not changed.
        /// A detached set of <paramref name="beatmapInfo"/> is updated to match.
        /// </summary>
        public static void Set(BeatmapManager beatmaps, RealmAccess realm, BeatmapInfo beatmapInfo) => moveToFront(beatmaps, realm, beatmapInfo.BeatmapSet!, beatmapInfo.ID);

        /// <summary>
        /// <see cref="Set"/>, and remember the choice so that <see cref="RestoreDesignated"/> keeps the difficulty first after saves.
        /// </summary>
        public static void Designate(BeatmapManager beatmaps, RealmAccess realm, MainDifficultyDesignations designations, BeatmapInfo beatmapInfo)
        {
            Set(beatmaps, realm, beatmapInfo);
            designations.Set(beatmapInfo.BeatmapSet!.ID, beatmapInfo.ID);
        }

        /// <summary>
        /// If a difficulty of <paramref name="set"/> was designated with <see cref="Designate"/>, move it (and its .osu file) back to the front of the set.
        /// Saving a difficulty re-adds its .osu file at the end of the set's files, so this should follow every save.
        /// A designation of a difficulty which no longer exists is removed. Sets without a designation are left untouched, and so are published sets
        /// (<see cref="IsPublished"/>), whose order no longer matters: a designation from before the upload is kept but ignored.
        /// A detached <paramref name="set"/> is updated to match.
        /// </summary>
        /// <returns>Whether the set was reordered.</returns>
        public static bool RestoreDesignated(BeatmapManager beatmaps, RealmAccess realm, MainDifficultyDesignations designations, BeatmapSetInfo set)
        {
            if (designations.Get(set.ID) is not Guid beatmapID)
                return false;

            var (exists, leaveAsIs) = realm.Run(r =>
            {
                var liveBeatmap = r.Find<BeatmapInfo>(beatmapID);

                if (liveBeatmap?.BeatmapSet?.ID != set.ID)
                    return (false, false);

                // the order of a published set doesn't matter, so it is left as it is.
                return (true, IsPublished(liveBeatmap.BeatmapSet) || IsFirst(liveBeatmap));
            });

            if (!exists)
            {
                designations.Remove(set.ID, beatmapID);
                Logger.Log($"The designated main difficulty of {set.GetDisplayString()} no longer exists; its designation was removed.");
                return false;
            }

            if (leaveAsIs)
                return false;

            moveToFront(beatmaps, realm, set, beatmapID);
            Logger.Log($"Moved the designated main difficulty of {set.GetDisplayString()} back to the front of the set.");
            return true;
        }

        private static void moveToFront(BeatmapManager beatmaps, RealmAccess realm, BeatmapSetInfo set, Guid beatmapID)
        {
            realm.Write(r =>
            {
                var liveBeatmap = r.Find<BeatmapInfo>(beatmapID) ?? throw new InvalidOperationException("The difficulty could not be found.");
                var liveSet = liveBeatmap.BeatmapSet!;
                var file = liveBeatmap.File ?? throw new InvalidOperationException("The difficulty has no saved file.");

                liveSet.Beatmaps.Move(liveBeatmap, 0);
                liveSet.Files.Move(file, 0);

                if (set.IsManaged)
                    return;

                if (set.Beatmaps.SingleOrDefault(b => b.ID == beatmapID) is BeatmapInfo detachedBeatmap)
                    set.Beatmaps.Move(detachedBeatmap, 0);

                set.Files.Clear();
                set.Files.AddRange(liveSet.Files.Detach());
            });

            ((IWorkingBeatmapCache)beatmaps).Invalidate(set);
        }

        private static bool isRootBeatmapFile(RealmNamedFileUsage file)
            => !file.Filename.Contains('/') && file.Filename.EndsWith(@".osu", StringComparison.OrdinalIgnoreCase);
    }
}

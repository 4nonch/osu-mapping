// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Logging;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.Extensions;
using osu.Game.Storyboards;
using static osu.Game.Screens.Edit.ImportDifficulty.BeatmapFileReferences;

namespace osu.Game.Screens.Edit.ImportDifficulty
{
    /// <summary>
    /// Deletes a difficulty along with the files of its set which only it used.
    /// </summary>
    public static class DifficultyDeleter
    {
        /// <summary>
        /// Delete <paramref name="beatmapInfo"/> and the files only it used. Must be called from the update thread.
        /// </summary>
        public static void Delete(BeatmapManager beatmaps, RealmAccess realm, BeatmapInfo beatmapInfo)
        {
            IReadOnlyList<string> unusedFiles;

            try
            {
                unusedFiles = GetFilesOnlyUsedBy(beatmaps, beatmapInfo.ID);
            }
            catch (Exception e)
            {
                Logger.Error(e, $"Could not determine the files only used by difficulty \"{beatmapInfo.DifficultyName}\"; they were kept.");
                unusedFiles = Array.Empty<string>();
            }

            Guid setID = beatmapInfo.BeatmapSet!.ID;

            // a single transaction (`DeleteDifficultyImmediately()` joins it), so that a failure leaves the set untouched.
            realm.Realm.Write(r =>
            {
                beatmaps.DeleteDifficultyImmediately(beatmapInfo);

                var liveSet = r.Find<BeatmapSetInfo>(setID)!;

                foreach (string filename in unusedFiles)
                {
                    var file = liveSet.Files.FirstOrDefault(f => f.Filename == filename);

                    if (file != null)
                        beatmaps.DeleteFile(liveSet, file, r);
                }
            });

            if (unusedFiles.Count > 0)
                Logger.Log($"Deleted files only used by difficulty \"{beatmapInfo.DifficultyName}\": {string.Join(", ", unusedFiles)}");
        }

        /// <summary>
        /// Files of the set which the given difficulty uses, but no other difficulty nor the set-wide storyboard (.osb) does.
        /// </summary>
        /// <remarks>
        /// Files which can't be attributed to the difficulty (skin elements, unknown files) are never included.
        /// Throws if any difficulty or storyboard of the set can't be read.
        /// </remarks>
        public static IReadOnlyList<string> GetFilesOnlyUsedBy(BeatmapManager beatmaps, Guid beatmapID)
        {
            var beatmapInfo = beatmaps.QueryBeatmap(b => b.ID == beatmapID) ?? throw new InvalidOperationException("The difficulty could not be found.");
            var set = beatmapInfo.BeatmapSet!;

            var files = new Dictionary<string, string>();
            foreach (var file in set.Files)
                files.TryAdd(Normalise(file.Filename), file.Filename);

            string? findFile(string normalisedFilename) => files.GetValueOrDefault(normalisedFilename);

            var working = beatmaps.GetWorkingBeatmap(beatmapInfo, true);
            var (playable, storyboard) = load(working);

            // filename-referenced files which beatmap skin lookups may also pick up are kept.
            var used = GetFilenameLookups(working.BeatmapInfo, playable, storyboard).Select(l => Resolve(l, findFile)).Where(f => f != null && !IsConventionLike(f))
                                                                                     .Concat(GetConventionLookups(working.BeatmapInfo, playable).Select(l => Resolve(l, findFile)))
                                                                                     .OfType<string>()
                                                                                     .Where(f => !f.EndsWith(@".osu", StringComparison.OrdinalIgnoreCase) && !f.EndsWith(@".osb", StringComparison.OrdinalIgnoreCase))
                                                                                     .ToHashSet();

            if (used.Count == 0)
                return Array.Empty<string>();

            // anything another difficulty or the .osb may look up is kept, not just what its lookups currently resolve to.
            var lookupsToKeep = new List<IEnumerable<string>>();

            foreach (var other in set.Beatmaps.Where(b => b.ID != beatmapID))
            {
                var otherWorking = beatmaps.GetWorkingBeatmap(other);
                var (otherPlayable, otherStoryboard) = load(otherWorking);

                lookupsToKeep.AddRange(GetFilenameLookups(otherWorking.BeatmapInfo, otherPlayable, otherStoryboard));
                lookupsToKeep.AddRange(GetConventionLookups(otherWorking.BeatmapInfo, otherPlayable));
            }

            foreach (var osb in set.Files.Where(f => f.Filename.EndsWith(@".osb", StringComparison.OrdinalIgnoreCase)))
            {
                var osbStoryboard = DecodeStoryboard(working, osb.File.GetStoragePath()) ?? throw new InvalidOperationException($"Could not read \"{osb.Filename}\".");
                lookupsToKeep.AddRange(GetStoryboardLookups(osbStoryboard));
            }

            foreach (string candidate in lookupsToKeep.SelectMany(l => l))
            {
                if (findFile(Normalise(candidate)) is string filename)
                    used.Remove(filename);
            }

            return used.OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
        }

        private static (IBeatmap Playable, Storyboard OwnStoryboard) load(WorkingBeatmap working)
        {
            LoadBeatmap(working);

            var storyboard = DecodeOwnStoryboard(working) ?? throw new InvalidOperationException($"Could not read the storyboard of difficulty \"{working.BeatmapInfo.DifficultyName}\".");

            return (working.GetPlayableBeatmap(working.BeatmapInfo.Ruleset), storyboard);
        }
    }
}

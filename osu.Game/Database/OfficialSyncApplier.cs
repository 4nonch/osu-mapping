// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Game.Input.Bindings;
using osu.Game.Models;
using osu.Game.Utils;

namespace osu.Game.Database
{
    /// <summary>
    /// Applies a sync with the official client prepared by <see cref="OfficialSyncPreparer"/> and <see cref="OfficialSyncLinker"/>, at startup.
    /// <list type="number">
    /// <item><see cref="ApplyPending"/>, before this client opens its database: replaces the database with the staged copy.</item>
    /// <item><see cref="Finish"/>, right after the database is opened and before <c>RealmKeyBindingStore.Register</c>:
    /// deletes this client's per-beatmap files (<see cref="LocalBeatmapFiles"/>), restores this client's own key bindings, removes stored files the new database doesn't use, and removes the staging folder.</item>
    /// </list>
    /// Nothing in the official folder is touched: the staged copy and this client's <c>files</c> folder are this client's own.
    /// </summary>
    public class OfficialSyncApplier
    {
        private const string files_folder = @"files";

        /// <summary>
        /// Names of stored files: SHA-256 hashes (<see cref="RealmFileStore"/>). Nothing else in <c>files</c> is removed.
        /// </summary>
        private static readonly Regex stored_file_name = new Regex(@"^[0-9a-f]{64}$", RegexOptions.Compiled);

        private readonly Storage storage;

        public OfficialSyncStaging Staging { get; }

        private OfficialSyncApplier(Storage storage, OfficialSyncStaging staging)
        {
            this.storage = storage;
            Staging = staging;
        }

        /// <summary>
        /// Makes the game start again after its next exit, so the prepared sync is applied: installed releases restart through Velopack,
        /// other builds on Linux and macOS through <see cref="SelfRestart"/>. Undo with <see cref="OsuGameBase.CancelRestartOnExit"/>.
        /// </summary>
        /// <returns>Whether the game will start again by itself. If not (other builds on Windows), the user starts it again; the sync is applied then.</returns>
        public static bool PrepareRestart(OsuGameBase game) => game.RestartAppWhenExited() || SelfRestart.TryQueue(game);

        /// <summary>
        /// <see cref="PrepareRestart"/>, then exits. The exit can be cancelled by the user (main menu); the sync is then applied at the next start.
        /// </summary>
        /// <returns>Whether the game starts again by itself.</returns>
        public static bool RequestRestart(OsuGameBase game)
        {
            bool restarts = PrepareRestart(game);
            game.AttemptExit();
            return restarts;
        }

        /// <summary>
        /// Cancels a prepared sync that hasn't been applied yet: removes the staging folder.
        /// </summary>
        public static void CancelPending(Storage storage) => new OfficialSyncStaging(storage.GetFullPath(".")).Delete();

        /// <summary>
        /// Call before this client's database is opened. If a complete staging folder exists (prepared and files linked),
        /// replaces the database with the staged copy. An incomplete staging folder is removed and nothing is replaced.
        /// </summary>
        /// <param name="storage">This client's data storage (the one its database lives in).</param>
        /// <returns>The sync to <see cref="Finish"/> once the database is open, or <c>null</c> if there's nothing to finish.</returns>
        public static OfficialSyncApplier? ApplyPending(Storage storage)
        {
            var staging = new OfficialSyncStaging(storage.GetFullPath("."));

            if (!staging.Exists)
                return null;

            try
            {
                if (staging.IsComplete)
                {
                    var manifest = staging.LoadManifest();
                    Logger.Log($"Applying the sync with the official client prepared at {manifest?.PreparedAt} from {manifest?.OfficialDataPath} "
                               + $"(schema {manifest?.OfficialSchemaVersion}).", LoggingTarget.Database);

                    replaceDatabase(storage, staging);
                    return new OfficialSyncApplier(storage, staging);
                }

                if (staging.IsSwapped)
                {
                    // The database was replaced, but the game stopped before the sync was finished.
                    Logger.Log("Finishing a sync with the official client that was interrupted after the database was replaced.", LoggingTarget.Database);
                    return new OfficialSyncApplier(storage, staging);
                }

                Logger.Log("Removing an incomplete official sync staging folder; nothing is replaced.", LoggingTarget.Database);
                staging.Delete();
                return null;
            }
            catch (Exception e)
            {
                Logger.Error(e, "The sync with the official client couldn't be applied.", LoggingTarget.Database);
                deleteStaging(staging);
                return null;
            }
        }

        /// <summary>
        /// Call once the replaced database is open (and migrated), before <c>RealmKeyBindingStore.Register</c> runs.
        /// </summary>
        /// <param name="realm">This client's database.</param>
        public void Finish(RealmAccess realm)
        {
            try
            {
                // the per-beatmap choices were about the replaced library.
                LocalBeatmapFiles.DeleteAll(storage);

                int restored = RestoreForkKeyBindings(realm, Staging.LoadKeyBindings());
                int removed = removeUnusedFiles(realm);

                Logger.Log($"Sync with the official client applied: {restored} key binding(s) of this client restored, {removed} unused file(s) removed.",
                    LoggingTarget.Database);
            }
            catch (Exception e)
            {
                Logger.Error(e, "The sync with the official client couldn't be finished.", LoggingTarget.Database);
            }
            finally
            {
                deleteStaging(Staging);
            }
        }

        /// <summary>
        /// Replaces every binding for this client's own actions (<see cref="SavedKeyBinding.FIRST_FORK_ACTION"/> and up),
        /// including any the official database has for those numbers, with the saved ones.
        /// Actions with no saved binding get their defaults from <c>RealmKeyBindingStore.Register</c>.
        /// </summary>
        /// <returns>How many bindings were written.</returns>
        public static int RestoreForkKeyBindings(RealmAccess realm, IReadOnlyCollection<SavedKeyBinding> bindings)
        {
            if (bindings.Any(b => b.Action < SavedKeyBinding.FIRST_FORK_ACTION))
                throw new ArgumentException("Only this client's own key bindings can be restored.", nameof(bindings));

            realm.Write(r =>
            {
                r.RemoveRange(r.All<RealmKeyBinding>().Where(b => b.ActionInt >= SavedKeyBinding.FIRST_FORK_ACTION));

                foreach (var saved in bindings)
                {
                    r.Add(new RealmKeyBinding(saved.Action, saved.KeyCombination, saved.RulesetName, saved.Variant)
                    {
                        // As stored, so nothing is lost in a round trip through KeyCombination.
                        KeyCombinationString = saved.KeyCombination,
                    });
                }
            });

            return bindings.Count;
        }

        /// <summary>
        /// Deletes the database and every file realm keeps next to it, then moves the staged copy in its place.
        /// </summary>
        private static void replaceDatabase(Storage storage, OfficialSyncStaging staging)
        {
            string dataPath = storage.GetFullPath(".");
            string databasePath = storage.GetFullPath(OsuGameBase.CLIENT_DATABASE_FILENAME);

            foreach (string entry in GetDatabaseEntries(dataPath))
            {
                if (Directory.Exists(entry))
                    Directory.Delete(entry, true);
                else
                    File.Delete(entry);
            }

            // Same drive (the staging folder is inside the data folder): a rename.
            File.Move(staging.DatabasePath, databasePath);
        }

        /// <summary>
        /// This client's database files in <paramref name="dataPath"/>: <c>client.realm</c>, the schema-versioned copies Debug builds use
        /// (<c>client_53.realm</c>), the "newer version" backup realm would otherwise recover over the new database
        /// (<c>client_newer_version.realm</c>), and realm's note and management files of each. Lock files stay: realm reuses them, and its own
        /// <c>DeleteRealm</c> leaves them too.
        /// Other backups (<c>client_…_corrupt.realm</c>) aren't opened by the game and stay.
        /// </summary>
        public static IEnumerable<string> GetDatabaseEntries(string dataPath)
        {
            string name = Path.GetFileNameWithoutExtension(OsuGameBase.CLIENT_DATABASE_FILENAME);
            string extension = Path.GetExtension(OsuGameBase.CLIENT_DATABASE_FILENAME);

            var database = new Regex($@"^{Regex.Escape(name)}(_[0-9]+|_newer_version)?{Regex.Escape(extension)}(\.(?!lock$).+)?$");

            return Directory.EnumerateFileSystemEntries(dataPath)
                            .Where(e => database.IsMatch(Path.GetFileName(e)))
                            .ToList();
        }

        /// <summary>
        /// Lazer's own cleanup only removes files the database still lists without users. Files this client stored that
        /// the new database doesn't list at all would stay forever: remove them. They're this client's own files or links.
        /// </summary>
        private int removeUnusedFiles(RealmAccess realm)
        {
            string filesPath = storage.GetFullPath(files_folder);

            if (!Directory.Exists(filesPath))
                return 0;

            var used = realm.Run(r => r.All<RealmFile>().AsEnumerable().Select(f => f.Hash).ToHashSet());
            int removed = 0;

            foreach (string file in Directory.EnumerateFiles(filesPath, "*", SearchOption.AllDirectories))
            {
                string name = Path.GetFileName(file);

                if (!stored_file_name.IsMatch(name) || used.Contains(name))
                    continue;

                try
                {
                    File.Delete(file);
                    removed++;
                }
                catch (Exception e)
                {
                    Logger.Log($"Couldn't remove unused file {name}: {e.Message}", LoggingTarget.Database);
                }
            }

            return removed;
        }

        private static void deleteStaging(OfficialSyncStaging staging)
        {
            try
            {
                staging.Delete();
            }
            catch (Exception e)
            {
                Logger.Error(e, "Couldn't delete the official sync staging folder.", LoggingTarget.Database);
            }
        }
    }
}

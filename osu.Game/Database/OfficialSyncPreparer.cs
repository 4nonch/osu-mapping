// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using osu.Framework.Logging;
using osu.Game.Input.Bindings;
using Realms;
using Realms.Schema;

namespace osu.Game.Database
{
    /// <summary>
    /// Prepares a sync with the official client while this client runs: copies the official database into the
    /// staging folder (<see cref="OfficialSyncStaging"/>), checks the copy, and saves this client's own key bindings.
    /// If asked to, also copies the official settings files (<see cref="OfficialSyncSettings"/>).
    /// Nothing in this client's library changes; the swap happens at the next start.
    /// Nothing in the official folder is written, moved or opened in place.
    /// Reads the whole database copy: run it off the update thread.
    /// </summary>
    public class OfficialSyncPreparer
    {
        // Realm class names (see the [MapTo] attributes of the models).
        private const string named_file_usage_class = @"RealmNamedFileUsage";
        private const string file_property = @"File";
        private const string hash_property = @"Hash";

        private readonly OfficialClientLocator locator;
        private readonly RealmAccess forkRealm;

        public OfficialSyncStaging Staging { get; }

        /// <param name="locator">Finds the official install.</param>
        /// <param name="forkRealm">This client's open database, to save its own key bindings from.</param>
        /// <param name="forkDataPath">This client's data folder; the staging folder goes inside it.</param>
        public OfficialSyncPreparer(OfficialClientLocator locator, RealmAccess forkRealm, string forkDataPath)
        {
            this.locator = locator;
            this.forkRealm = forkRealm;
            Staging = new OfficialSyncStaging(forkDataPath);
        }

        /// <summary>
        /// Prepares the sync. On success the staging folder is prepared (<see cref="OfficialSyncStaging.IsPrepared"/>) and the files can be
        /// linked (<see cref="OfficialSyncLinker"/>); on any other result, cancellation or error,
        /// no staging folder is left (an earlier one is replaced or removed).
        /// Can be called again after <see cref="OfficialSyncPreparationStatus.CopyCheckFailed"/> (Retry).
        /// The library only: this client's settings stay.
        /// </summary>
        public OfficialSyncPreparationResult Prepare(CancellationToken cancellationToken = default) => Prepare(false, cancellationToken);

        /// <inheritdoc cref="Prepare(CancellationToken)"/>
        /// <param name="includeSettings">osu!mapping unofficial: also copy the official settings files, to replace this client's
        /// (<see cref="OfficialSyncSettings"/>).</param>
        /// <param name="cancellationToken">Cancels the preparation; nothing is left behind.</param>
        public OfficialSyncPreparationResult Prepare(bool includeSettings, CancellationToken cancellationToken = default)
        {
            bool succeeded = false;

            try
            {
                var result = prepare(includeSettings, cancellationToken);
                succeeded = result.Status == OfficialSyncPreparationStatus.Ready;

                Logger.Log($"Official sync preparation: {result.Status}{(result.Error != null ? $" ({result.Error})" : string.Empty)}", LoggingTarget.Database);
                return result;
            }
            finally
            {
                if (!succeeded)
                    deleteStaging();
            }
        }

        private OfficialSyncPreparationResult prepare(bool includeSettings, CancellationToken cancellationToken)
        {
            deleteStaging();

            var install = locator.Locate();

            if (install == null)
                return new OfficialSyncPreparationResult(OfficialSyncPreparationStatus.NoOfficialInstall);

            if (!install.HasDatabase)
                return new OfficialSyncPreparationResult(OfficialSyncPreparationStatus.NoOfficialDatabase, Install: install);

            Directory.CreateDirectory(Staging.Path);

            // 1. Copy (works while the official client runs). The original is never opened.
            try
            {
                install.CopyDatabaseTo(Staging.DatabasePath);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return checkFailed(install, $"The official database couldn't be copied: {e.Message}");
            }

            cancellationToken.ThrowIfCancellationRequested();

            // 2. Schema version, from the copy.
            ulong officialVersion;

            try
            {
                officialVersion = OfficialClientLocator.ReadSchemaVersion(Staging.DatabasePath);
            }
            catch (Exception e)
            {
                // Most likely copied while the official client was writing.
                return checkFailed(install, $"The copy of the official database couldn't be opened: {e.Message}");
            }

            if (officialVersion > (ulong)OfficialClientLocator.ForkSchemaVersion)
            {
                return new OfficialSyncPreparationResult(OfficialSyncPreparationStatus.OfficialNewer, Install: install,
                    OfficialSchemaVersion: officialVersion);
            }

            // 3. Check the copy: it reads without errors and every file it references exists.
            HashSet<string> referencedHashes;

            try
            {
                referencedHashes = readCopy(Staging.DatabasePath, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception e)
            {
                return checkFailed(install, $"The copy of the official database couldn't be read: {e.Message}", officialVersion);
            }

            var missing = new List<string>();

            foreach (string hash in referencedHashes)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (!File.Exists(Path.Combine(install.FilesPath, getStoragePath(hash))))
                    missing.Add(hash);
            }

            if (missing.Count > 0)
            {
                return checkFailed(install, $"{missing.Count} file(s) the official database uses are missing, first: {missing[0]}", officialVersion,
                    missing);
            }

            removeRealmAuxiliaryFiles();

            // 4. This client's own key bindings.
            var bindings = SaveForkKeyBindings(forkRealm);
            Staging.SaveKeyBindings(bindings);

            cancellationToken.ThrowIfCancellationRequested();

            // 5. The official settings, if asked for (copies; the originals are only read).
            List<string>? settingsFiles = null;

            if (includeSettings)
            {
                try
                {
                    settingsFiles = OfficialSyncSettings.Stage(install, Staging, cancellationToken);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    return checkFailed(install, $"The official settings couldn't be copied: {e.Message}", officialVersion);
                }
            }

            cancellationToken.ThrowIfCancellationRequested();

            // 6. The manifest, last: it marks the staging folder complete.
            Staging.SaveManifest(new OfficialSyncManifest(install.DataPath, officialVersion, referencedHashes.Count, DateTimeOffset.Now, settingsFiles));

            return new OfficialSyncPreparationResult(OfficialSyncPreparationStatus.Ready, Install: install, OfficialSchemaVersion: officialVersion,
                ReferencedFileCount: referencedHashes.Count, SavedKeyBindingCount: bindings.Count, SettingsFiles: settingsFiles);
        }

        /// <summary>
        /// Every key binding for this client's own actions (<see cref="SavedKeyBinding.FIRST_FORK_ACTION"/> and up), with its ruleset and variant.
        /// </summary>
        public static List<SavedKeyBinding> SaveForkKeyBindings(RealmAccess realm) => realm.Run(r =>
            r.All<RealmKeyBinding>()
             .Where(b => b.ActionInt >= SavedKeyBinding.FIRST_FORK_ACTION)
             .AsEnumerable()
             .Select(b => new SavedKeyBinding(b.ActionInt, b.KeyCombinationString, b.RulesetName, b.Variant))
             .ToList());

        /// <summary>
        /// Reads every object of the copy (catching a copy that's inconsistent) and returns the hashes of all files it references.
        /// </summary>
        private static HashSet<string> readCopy(string copyPath, CancellationToken cancellationToken)
        {
            var config = new RealmConfiguration(copyPath)
            {
                // Dynamic: the copy may have an older schema, and isn't migrated here (that happens at startup).
                IsDynamic = true,
                IsReadOnly = true,
            };

            return OfficialClientLocator.RunWithoutSynchronizationContext(() =>
            {
                var hashes = new HashSet<string>();

                using (var realm = Realm.GetInstance(config))
                {
                    foreach (var objectSchema in realm.Schema.Where(s => s.BaseType == ObjectSchema.ObjectType.RealmObject))
                    {
                        var properties = objectSchema.ToArray();

                        foreach (var obj in realm.DynamicApi.All(objectSchema.Name))
                        {
                            cancellationToken.ThrowIfCancellationRequested();

                            foreach (var property in properties)
                                readProperty(obj, property, hashes);
                        }
                    }
                }

                return hashes;
            });
        }

        private static void readProperty(IRealmObjectBase obj, Property property, HashSet<string> hashes)
        {
            var type = property.Type;

            if (type.HasFlag(PropertyType.LinkingObjects) || type.HasFlag(PropertyType.Set) || type.HasFlag(PropertyType.Dictionary))
                return;

            if (type.HasFlag(PropertyType.Array))
            {
                if (property.ObjectType != named_file_usage_class)
                    return;

                foreach (var usage in obj.DynamicApi.GetList<IEmbeddedObject>(property.Name))
                {
                    var file = usage.DynamicApi.Get<IRealmObject?>(file_property)
                               ?? throw new InvalidDataException($"A file usage in {property.Name} has no file.");

                    string hash = file.DynamicApi.Get<string>(hash_property);

                    if (string.IsNullOrEmpty(hash) || hash.Length < 2)
                        throw new InvalidDataException($"A file in {property.Name} has an invalid hash \"{hash}\".");

                    hashes.Add(hash);
                }

                return;
            }

            obj.DynamicApi.Get<RealmValue>(property.Name);
        }

        /// <summary>
        /// Same layout as <c>ModelExtensions.GetStoragePath</c>.
        /// </summary>
        private static string getStoragePath(string hash) => Path.Combine(hash.Remove(1), hash.Remove(2), hash);

        /// <summary>
        /// Opening the copy creates realm's lock and management files next to it. Only the database is kept.
        /// </summary>
        private void removeRealmAuxiliaryFiles()
        {
            foreach (string entry in Directory.GetFileSystemEntries(Staging.Path))
            {
                if (entry == Staging.DatabasePath)
                    continue;

                if (Directory.Exists(entry))
                    Directory.Delete(entry, true);
                else
                    File.Delete(entry);
            }
        }

        private OfficialSyncPreparationResult checkFailed(OfficialInstall install, string error, ulong? officialVersion = null, IReadOnlyList<string>? missingFiles = null)
            => new OfficialSyncPreparationResult(OfficialSyncPreparationStatus.CopyCheckFailed, error, install, officialVersion, MissingFiles: missingFiles);

        private void deleteStaging()
        {
            try
            {
                Staging.Delete();
            }
            catch (Exception e)
            {
                Logger.Error(e, "Couldn't delete the official sync staging folder.", LoggingTarget.Database);
            }
        }
    }

    public enum OfficialSyncPreparationStatus
    {
        /// <summary>
        /// The staging folder is prepared. Next, link the files (<see cref="OfficialSyncLinker"/>); the sync then happens at the next start.
        /// </summary>
        Ready,

        /// <summary>
        /// No official data folder was found.
        /// </summary>
        NoOfficialInstall,

        /// <summary>
        /// The official folder (or the one its <c>storage.ini</c> points to) has no database.
        /// </summary>
        NoOfficialDatabase,

        /// <summary>
        /// The official database is newer than this client can open: "Update osu!mapping unofficial first".
        /// </summary>
        OfficialNewer,

        /// <summary>
        /// The copy couldn't be read or references missing files, likely because the official client was writing.
        /// Ask the user to close the official client, then Retry (prepare again) or Cancel.
        /// </summary>
        CopyCheckFailed,
    }

    /// <param name="Status">The outcome.</param>
    /// <param name="Error">For <see cref="OfficialSyncPreparationStatus.CopyCheckFailed"/>: what went wrong, for the log.</param>
    /// <param name="Install">The official install, if found.</param>
    /// <param name="OfficialSchemaVersion">The copy's schema version, if it could be read.</param>
    /// <param name="ReferencedFileCount">How many different files the copy references.</param>
    /// <param name="SavedKeyBindingCount">How many of this client's own key bindings were saved.</param>
    /// <param name="MissingFiles">Hashes of referenced files missing from the official <c>files</c> folder.</param>
    /// <param name="SettingsFiles">The official settings files copied, or <c>null</c> if the settings weren't asked for.</param>
    public record OfficialSyncPreparationResult(
        OfficialSyncPreparationStatus Status,
        string? Error = null,
        OfficialInstall? Install = null,
        ulong? OfficialSchemaVersion = null,
        int ReferencedFileCount = 0,
        int SavedKeyBindingCount = 0,
        IReadOnlyList<string>? MissingFiles = null,
        IReadOnlyList<string>? SettingsFiles = null);
}

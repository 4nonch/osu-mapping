// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;

namespace osu.Game.Database
{
    /// <summary>
    /// The staging folder of a sync with the official client, in this client's data folder.
    /// Its presence, complete, is the request to replace this client's database at the next start.
    /// </summary>
    public class OfficialSyncStaging
    {
        public const string FOLDER_NAME = @"pending-sync";

        private const string key_bindings_filename = @"key-bindings.json";
        private const string manifest_filename = @"manifest.json";
        private const string files_linked_filename = @"files-linked.json";
        private const string settings_folder = @"settings";
        private const string settings_applied_filename = @"settings-applied.json";

        /// <summary>
        /// The staging folder.
        /// </summary>
        public string Path { get; }

        /// <summary>
        /// The copy of the official database.
        /// </summary>
        public string DatabasePath => System.IO.Path.Combine(Path, OsuGameBase.CLIENT_DATABASE_FILENAME);

        /// <summary>
        /// This client's own key bindings (see <see cref="SavedKeyBinding.FIRST_FORK_ACTION"/>), saved before the swap.
        /// </summary>
        public string KeyBindingsPath => System.IO.Path.Combine(Path, key_bindings_filename);

        /// <summary>
        /// Written last: a staging folder without it was left by an interrupted preparation.
        /// </summary>
        public string ManifestPath => System.IO.Path.Combine(Path, manifest_filename);

        /// <summary>
        /// Written by <see cref="OfficialSyncLinker"/> once every official file is in this client's <c>files</c> folder.
        /// Without it the sync isn't applied: the new database would miss its files.
        /// </summary>
        public string FilesLinkedPath => System.IO.Path.Combine(Path, files_linked_filename);

        /// <summary>
        /// Copies of the official client's settings files (<see cref="OfficialSyncSettings"/>), if the sync includes the settings
        /// (<see cref="OfficialSyncManifest.SettingsFiles"/>).
        /// </summary>
        public string SettingsPath => System.IO.Path.Combine(Path, settings_folder);

        /// <summary>
        /// Written by <see cref="OfficialSyncSettings.ApplyPending"/> once the settings are in place, so a start that is interrupted before the sync
        /// is finished doesn't apply them again over changes made since.
        /// </summary>
        public string SettingsAppliedPath => System.IO.Path.Combine(Path, settings_applied_filename);

        /// <param name="forkDataPath">This client's data folder.</param>
        public OfficialSyncStaging(string forkDataPath)
        {
            Path = System.IO.Path.Combine(forkDataPath, FOLDER_NAME);
        }

        public bool Exists => Directory.Exists(Path);

        /// <summary>
        /// Whether the preparation (<see cref="OfficialSyncPreparer"/>) finished: the database copy, the key bindings and the manifest are all there.
        /// The files may not be linked yet.
        /// </summary>
        public bool IsPrepared => File.Exists(ManifestPath) && File.Exists(DatabasePath) && File.Exists(KeyBindingsPath);

        /// <summary>
        /// Whether the sync is ready to apply: prepared, and the files are linked (<see cref="OfficialSyncLinker"/>).
        /// </summary>
        public bool IsComplete => IsPrepared && File.Exists(FilesLinkedPath);

        /// <summary>
        /// Whether a complete staging folder's database was already moved into place (<see cref="OfficialSyncApplier"/>),
        /// but the sync wasn't finished. A preparation writes the database before the manifest, so it never leaves this state.
        /// </summary>
        public bool IsSwapped => File.Exists(ManifestPath) && File.Exists(KeyBindingsPath) && File.Exists(FilesLinkedPath) && !File.Exists(DatabasePath);

        /// <summary>
        /// Whether the staged settings were already applied (<see cref="OfficialSyncSettings.ApplyPending"/>).
        /// </summary>
        public bool SettingsApplied => File.Exists(SettingsAppliedPath);

        public void Delete()
        {
            if (Directory.Exists(Path))
                Directory.Delete(Path, true);
        }

        public void SaveKeyBindings(IEnumerable<SavedKeyBinding> bindings)
            => File.WriteAllText(KeyBindingsPath, JsonConvert.SerializeObject(bindings, Formatting.Indented));

        public List<SavedKeyBinding> LoadKeyBindings()
            => JsonConvert.DeserializeObject<List<SavedKeyBinding>>(File.ReadAllText(KeyBindingsPath)) ?? new List<SavedKeyBinding>();

        public void SaveManifest(OfficialSyncManifest manifest)
            => File.WriteAllText(ManifestPath, JsonConvert.SerializeObject(manifest, Formatting.Indented));

        public OfficialSyncManifest? LoadManifest()
            => JsonConvert.DeserializeObject<OfficialSyncManifest>(File.ReadAllText(ManifestPath));

        public void SaveFilesLinked(OfficialSyncFilesLinked filesLinked)
            => File.WriteAllText(FilesLinkedPath, JsonConvert.SerializeObject(filesLinked, Formatting.Indented));

        public OfficialSyncFilesLinked? LoadFilesLinked()
            => JsonConvert.DeserializeObject<OfficialSyncFilesLinked>(File.ReadAllText(FilesLinkedPath));

        public void SaveSettingsApplied(OfficialSyncSettingsApplied applied)
            => File.WriteAllText(SettingsAppliedPath, JsonConvert.SerializeObject(applied, Formatting.Indented));
    }

    /// <summary>
    /// A key binding of this client's own, kept across a sync.
    /// </summary>
    public record SavedKeyBinding(int Action, string KeyCombination, string? RulesetName, int? Variant)
    {
        /// <summary>
        /// Actions numbered from here up exist only in this client (<c>GlobalAction</c> 1000 and up).
        /// </summary>
        public const int FIRST_FORK_ACTION = 1000;
    }

    /// <summary>
    /// Where a staged database came from.
    /// </summary>
    /// <param name="OfficialDataPath">The official library folder the database was copied from.</param>
    /// <param name="OfficialSchemaVersion">The copy's schema version.</param>
    /// <param name="ReferencedFileCount">How many different files the copy references; all were present in the official <c>files</c> folder.</param>
    /// <param name="PreparedAt">When the preparation finished.</param>
    /// <param name="SettingsFiles">osu!mapping unofficial: the official settings files copied into <see cref="OfficialSyncStaging.SettingsPath"/>
    /// (<see cref="OfficialSyncSettings"/>), or <c>null</c> if the sync doesn't include the settings.</param>
    public record OfficialSyncManifest(string OfficialDataPath, ulong OfficialSchemaVersion, int ReferencedFileCount, DateTimeOffset PreparedAt,
                                       IReadOnlyList<string>? SettingsFiles = null)
    {
        /// <summary>
        /// Whether the sync replaces this client's settings too.
        /// </summary>
        [JsonIgnore]
        public bool IncludesSettings => SettingsFiles != null;
    }

    /// <summary>
    /// How the official files got into this client's <c>files</c> folder (<see cref="OfficialSyncLinker"/>).
    /// </summary>
    /// <param name="Linked">Hard-linked.</param>
    /// <param name="Copied">Copied, with the user's agreement (links weren't possible).</param>
    /// <param name="Skipped">Already there with the same content.</param>
    /// <param name="LinkedAt">When linking finished.</param>
    public record OfficialSyncFilesLinked(int Linked, int Copied, int Skipped, DateTimeOffset LinkedAt);

    /// <summary>
    /// osu!mapping unofficial: which staged settings files were put in place (<see cref="OfficialSyncSettings.ApplyPending"/>).
    /// </summary>
    /// <param name="Files">The files put in place.</param>
    /// <param name="AppliedAt">When.</param>
    public record OfficialSyncSettingsApplied(IReadOnlyList<string> Files, DateTimeOffset AppliedAt);
}

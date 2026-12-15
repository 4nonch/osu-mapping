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

        /// <param name="forkDataPath">This client's data folder.</param>
        public OfficialSyncStaging(string forkDataPath)
        {
            Path = System.IO.Path.Combine(forkDataPath, FOLDER_NAME);
        }

        public bool Exists => Directory.Exists(Path);

        /// <summary>
        /// Whether the preparation finished: the database copy, the key bindings and the manifest are all there.
        /// </summary>
        public bool IsComplete => File.Exists(ManifestPath) && File.Exists(DatabasePath) && File.Exists(KeyBindingsPath);

        /// <summary>
        /// Whether a complete staging folder's database was already moved into place (<see cref="OfficialSyncApplier"/>),
        /// but the sync wasn't finished. A preparation writes the database before the manifest, so it never leaves this state.
        /// </summary>
        public bool IsSwapped => File.Exists(ManifestPath) && File.Exists(KeyBindingsPath) && !File.Exists(DatabasePath);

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
    public record OfficialSyncManifest(string OfficialDataPath, ulong OfficialSchemaVersion, int ReferencedFileCount, DateTimeOffset PreparedAt);
}

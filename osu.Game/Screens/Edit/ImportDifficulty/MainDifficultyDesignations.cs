// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using osu.Framework.Logging;
using osu.Framework.Platform;

namespace osu.Game.Screens.Edit.ImportDifficulty
{
    /// <summary>
    /// The difficulties chosen with "Set as main difficulty", by beatmap set, kept in a small JSON file so that the database schema stays as upstream's.
    /// </summary>
    /// <remarks>
    /// The file is read on every access: it is tiny, and this way separate instances never see stale data.
    /// A missing or unreadable file is treated as empty.
    /// </remarks>
    public class MainDifficultyDesignations
    {
        public const string FILENAME = @"main-difficulties.json";

        private static readonly object file_lock = new object();

        private readonly Storage storage;

        public MainDifficultyDesignations(Storage storage)
        {
            this.storage = storage;
        }

        /// <summary>
        /// The ID of the difficulty designated as main of the set with ID <paramref name="setID"/>, if any.
        /// </summary>
        public Guid? Get(Guid setID)
        {
            lock (file_lock)
                return read().TryGetValue(setID, out var beatmapID) ? beatmapID : null;
        }

        /// <summary>
        /// Designate the difficulty with ID <paramref name="beatmapID"/> as main of the set with ID <paramref name="setID"/>, replacing any previous designation.
        /// </summary>
        public void Set(Guid setID, Guid beatmapID)
        {
            lock (file_lock)
            {
                var designations = read();
                designations[setID] = beatmapID;
                write(designations);
            }
        }

        /// <summary>
        /// Remove the designation of the set with ID <paramref name="setID"/>, if it is the difficulty with ID <paramref name="beatmapID"/>.
        /// </summary>
        public void Remove(Guid setID, Guid beatmapID)
        {
            lock (file_lock)
            {
                var designations = read();

                if (!designations.TryGetValue(setID, out var designated) || designated != beatmapID)
                    return;

                designations.Remove(setID);
                write(designations);
            }
        }

        /// <summary>
        /// Remove the designations of the sets with IDs <paramref name="setIDs"/>, such as deleted sets.
        /// </summary>
        public void RemoveSets(IEnumerable<Guid> setIDs)
        {
            lock (file_lock)
            {
                var designations = read();
                int count = designations.Count;

                foreach (var setID in setIDs)
                    designations.Remove(setID);

                if (designations.Count != count)
                    write(designations);
            }
        }

        private Dictionary<Guid, Guid> read()
        {
            try
            {
                if (!storage.Exists(FILENAME))
                    return new Dictionary<Guid, Guid>();

                using (var stream = storage.GetStream(FILENAME))
                using (var reader = new StreamReader(stream))
                    return JsonConvert.DeserializeObject<Dictionary<Guid, Guid>>(reader.ReadToEnd()) ?? new Dictionary<Guid, Guid>();
            }
            catch (Exception e)
            {
                Logger.Log($"Could not read {FILENAME}, so no main difficulties are designated: {e.Message}", level: LogLevel.Important);
                return new Dictionary<Guid, Guid>();
            }
        }

        private void write(Dictionary<Guid, Guid> designations)
        {
            string json = JsonConvert.SerializeObject(designations, Formatting.Indented);

            try
            {
                // written to a temporary file which then replaces the existing one.
                using (var stream = storage.CreateFileSafely(FILENAME))
                using (var writer = new StreamWriter(stream))
                    writer.Write(json);
            }
            catch (Exception e)
            {
                Logger.Error(e, $"Could not save the main difficulty choice to {FILENAME}.");
            }
        }
    }
}

// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using osu.Framework.Logging;
using osu.Framework.Platform;

namespace osu.Game.Screens.Edit.ScrollSpeed
{
    /// <summary>
    /// The difficulties with scroll speed keeping on, by set, in a local JSON file (never in the beatmap).
    /// Read on every access; missing or unreadable means empty.
    /// </summary>
    public class ScrollSpeedKeepingMaps
    {
        public const string FILENAME = @"scroll-speed-keeping.json";

        private static readonly object file_lock = new object();

        private readonly Storage storage;

        public ScrollSpeedKeepingMaps(Storage storage)
        {
            this.storage = storage;
        }

        public bool IsOn(Guid setID, Guid beatmapID)
        {
            lock (file_lock)
                return read().TryGetValue(setID, out var difficulties) && difficulties.Contains(beatmapID);
        }

        public void Set(Guid setID, Guid beatmapID, bool on) => update(maps =>
        {
            var difficulties = maps.GetValueOrDefault(setID) ?? new SortedSet<Guid>();

            if (!(on ? difficulties.Add(beatmapID) : difficulties.Remove(beatmapID)))
                return false;

            if (difficulties.Count > 0)
                maps[setID] = difficulties;
            else
                maps.Remove(setID);

            return true;
        });

        public void RemoveSets(IEnumerable<Guid> setIDs) => update(maps =>
        {
            int count = maps.Count;

            foreach (var setID in setIDs)
                maps.Remove(setID);

            return maps.Count != count;
        });

        /// <param name="change">Returns whether it changed anything to write.</param>
        private void update(Func<Dictionary<Guid, SortedSet<Guid>>, bool> change)
        {
            lock (file_lock)
            {
                var maps = read();

                if (!change(maps))
                    return;

                try
                {
                    // written to a temporary file which then replaces the existing one.
                    using (var stream = storage.CreateFileSafely(FILENAME))
                    using (var writer = new StreamWriter(stream))
                        writer.Write(JsonConvert.SerializeObject(maps, Formatting.Indented));
                }
                catch (Exception e)
                {
                    Logger.Error(e, $"Could not save the scroll speed keeping choice to {FILENAME}.");
                }
            }
        }

        private Dictionary<Guid, SortedSet<Guid>> read()
        {
            try
            {
                if (storage.Exists(FILENAME))
                {
                    using (var stream = storage.GetStream(FILENAME))
                    using (var reader = new StreamReader(stream))
                        return JsonConvert.DeserializeObject<Dictionary<Guid, SortedSet<Guid>>>(reader.ReadToEnd()) ?? new Dictionary<Guid, SortedSet<Guid>>();
                }
            }
            catch (Exception e)
            {
                Logger.Log($"Could not read {FILENAME}, so scroll speed keeping is off for every difficulty: {e.Message}", level: LogLevel.Important);
            }

            return new Dictionary<Guid, SortedSet<Guid>>();
        }
    }
}

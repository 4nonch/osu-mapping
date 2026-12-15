// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using osu.Framework.Logging;
using osu.Game.Configuration;

namespace osu.Game.Database
{
    /// <summary>
    /// osu!mapping unofficial: copies the official client's settings as part of a sync, if the user asked for it:
    /// <c>game.ini</c> (merged, see <see cref="MergeGameConfig"/>), <c>framework.ini</c> and <c>input.json</c> (whole).
    /// <list type="number">
    /// <item><see cref="Stage"/>, while preparing (<see cref="OfficialSyncPreparer"/>): copies the official files into the staging folder.
    /// The originals are only read, with shared access, never opened in place.</item>
    /// <item><see cref="ApplyPending"/>, at the next start before the framework reads <c>framework.ini</c> and <c>input.json</c> and before the
    /// game reads <c>game.ini</c> (osu.Desktop's <c>OsuGameDesktop.CreateStorage</c>): puts them in place, only for a staging folder whose database
    /// is applied (complete) or was just applied.</item>
    /// </list>
    /// The files can't be written while the game runs or as it exits: the framework and the game write their own settings back on exit.
    /// </summary>
    public static class OfficialSyncSettings
    {
        public const string GAME_CONFIG_FILENAME = @"game.ini";

        /// <summary>
        /// The game's settings in Debug builds (<see cref="DevelopmentOsuConfigManager"/>).
        /// </summary>
        public const string DEVELOPMENT_GAME_CONFIG_FILENAME = @"game.dev.ini";

        public const string FRAMEWORK_CONFIG_FILENAME = @"framework.ini";

        public const string INPUT_CONFIG_FILENAME = @"input.json";

        /// <summary>
        /// The settings files copied from the official client, all in its data folder (<see cref="OfficialInstall.DataPath"/>).
        /// </summary>
        public static readonly IReadOnlyList<string> FILENAMES = new[] { GAME_CONFIG_FILENAME, FRAMEWORK_CONFIG_FILENAME, INPUT_CONFIG_FILENAME };

        /// <summary>
        /// <c>game.ini</c> settings that keep this client's value (or default) instead of the official one.
        /// Why each one is in <c>RELEASE_PREPARATIONS.md</c>, "Settings copy".
        /// </summary>
        public static readonly IReadOnlySet<string> EXCLUDED_GAME_SETTINGS = new HashSet<string>
        {
            // No login data from the official client (decided): this client starts logged out, nothing pre-filled.
            nameof(OsuSetting.Token),
            nameof(OsuSetting.Username),
            nameof(OsuSetting.SavePassword),
            nameof(OsuSetting.SaveUsername),
            // The cached supporter status of the official client's logged-in account: account data, not a preference.
            nameof(OsuSetting.WasSupporter),
            // This client's own version and update channel ("what's new" after an update, the updater).
            nameof(OsuSetting.Version),
            nameof(OsuSetting.ReleaseStream),
            // This client's own first-run state: the first-run import marks it done itself.
            nameof(OsuSetting.ShowFirstRunSetup),
            // A one-time notice of the platform the client runs on.
            nameof(OsuSetting.ShowMobileDisclaimer),
            // This client adds a "None" option: keep its own choice.
            nameof(OsuSetting.IntroSequence),
        };

        /// <summary>
        /// The <c>game.ini</c> file name of the running build: Debug builds use <see cref="DevelopmentOsuConfigManager"/>.
        /// </summary>
        /// <param name="development"><see cref="OsuGameBase.UseDevelopmentServer"/>.</param>
        public static string GetGameConfigFilename(bool development) => development ? DEVELOPMENT_GAME_CONFIG_FILENAME : GAME_CONFIG_FILENAME;

        /// <summary>
        /// Copies the official settings files that exist into <see cref="OfficialSyncStaging.SettingsPath"/>.
        /// </summary>
        /// <returns>The names of the copied files, for <see cref="OfficialSyncManifest.SettingsFiles"/>.</returns>
        public static List<string> Stage(OfficialInstall install, OfficialSyncStaging staging, CancellationToken cancellationToken = default)
        {
            Directory.CreateDirectory(staging.SettingsPath);

            var staged = new List<string>();

            foreach (string name in FILENAMES)
            {
                cancellationToken.ThrowIfCancellationRequested();

                string source = Path.Combine(install.DataPath, name);

                if (!File.Exists(source))
                    continue;

                OfficialInstall.CopyShared(source, Path.Combine(staging.SettingsPath, name));
                staged.Add(name);
            }

            return staged;
        }

        /// <summary>
        /// Call at startup before the framework and the game read their settings. If the staging folder is complete (its database is replaced
        /// later in this start, <see cref="OfficialSyncApplier.ApplyPending"/>) or its database was already replaced, and the sync includes the
        /// settings, puts the staged settings in place. Does nothing for an incomplete staging folder, or if the settings were already applied.
        /// Never throws.
        /// </summary>
        /// <param name="forkDataPath">This client's data folder (its storage, following its <c>storage.ini</c>).</param>
        /// <param name="gameConfigFilename">The <c>game.ini</c> file name of the running build (<see cref="GetGameConfigFilename"/>).</param>
        /// <returns>Whether settings were put in place.</returns>
        public static bool ApplyPending(string forkDataPath, string gameConfigFilename)
        {
            var staging = new OfficialSyncStaging(forkDataPath);

            try
            {
                if (!staging.Exists || !(staging.IsComplete || staging.IsSwapped) || staging.SettingsApplied)
                    return false;

                var files = staging.LoadManifest()?.SettingsFiles;

                if (files == null)
                    return false;

                var applied = new List<string>();

                foreach (string name in files.Where(FILENAMES.Contains))
                {
                    string source = Path.Combine(staging.SettingsPath, name);

                    if (!File.Exists(source))
                    {
                        Logger.Log($"The staged official {name} is missing; this client's is kept.", LoggingTarget.Database);
                        continue;
                    }

                    if (name == GAME_CONFIG_FILENAME)
                    {
                        string target = Path.Combine(forkDataPath, gameConfigFilename);
                        string? fork = File.Exists(target) ? File.ReadAllText(target) : null;

                        replace(staging, target, temp => File.WriteAllText(temp, MergeGameConfig(fork, File.ReadAllText(source))));
                    }
                    else
                        replace(staging, Path.Combine(forkDataPath, name), temp => File.Copy(source, temp, true));

                    applied.Add(name);
                }

                // Last: a start interrupted before this applies them again, which gives the same result.
                staging.SaveSettingsApplied(new OfficialSyncSettingsApplied(applied, DateTimeOffset.Now));

                Logger.Log($"Settings of the official client applied: {string.Join(", ", applied)}.", LoggingTarget.Database);
                return true;
            }
            catch (Exception e)
            {
                Logger.Error(e, "The settings of the official client couldn't be applied.", LoggingTarget.Database);
                return false;
            }
        }

        /// <summary>
        /// This client's <c>game.ini</c> with the official values: every official setting except <see cref="EXCLUDED_GAME_SETTINGS"/> replaces this
        /// client's or is added; this client's own settings the official file doesn't have and the excluded ones keep their values.
        /// Applying it twice gives the same result.
        /// </summary>
        /// <param name="forkConfig">This client's <c>game.ini</c>, or <c>null</c> if it has none yet.</param>
        /// <param name="officialConfig">The official <c>game.ini</c>.</param>
        public static string MergeGameConfig(string? forkConfig, string officialConfig)
        {
            var official = new Dictionary<string, string>();

            foreach (var (key, value) in ParseIni(officialConfig))
                official[key] = value;

            var merged = new List<(string Key, string Value)>();
            var seen = new HashSet<string>();

            foreach (var (key, value) in ParseIni(forkConfig ?? string.Empty))
            {
                if (!seen.Add(key))
                    continue;

                merged.Add((key, !EXCLUDED_GAME_SETTINGS.Contains(key) && official.TryGetValue(key, out string? officialValue) ? officialValue : value));
            }

            foreach (var (key, value) in official)
            {
                if (!EXCLUDED_GAME_SETTINGS.Contains(key) && seen.Add(key))
                    merged.Add((key, value));
            }

            return string.Concat(merged.Select(s => $"{s.Key} = {s.Value}{Environment.NewLine}"));
        }

        /// <summary>
        /// Reads "key = value" lines the way the framework's <c>IniConfigManager</c> does. Other lines are skipped.
        /// </summary>
        public static IEnumerable<(string Key, string Value)> ParseIni(string content)
        {
            foreach (string line in content.Split('\n'))
            {
                int equals = line.IndexOf('=');

                if (equals <= 0 || line.TrimStart().StartsWith('#'))
                    continue;

                string key = line[..equals].Trim();

                if (key.Length > 0)
                    yield return (key, line[(equals + 1)..].Trim());
            }
        }

        /// <summary>
        /// Writes through a temporary file in the staging folder (same drive), so a stopped start never leaves a half-written settings file.
        /// </summary>
        private static void replace(OfficialSyncStaging staging, string path, Action<string> writeTemp)
        {
            string temp = Path.Combine(staging.Path, $"{Path.GetFileName(path)}.tmp");

            writeTemp(temp);
            File.Move(temp, path, true);
        }
    }
}

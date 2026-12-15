// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Platform;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Database;
using osu.Game.Extensions;
using osu.Game.IO;
using osu.Game.Models;
using FileInfo = System.IO.FileInfo;

namespace osu.Game.Tests.Database
{
    /// <summary>
    /// osu!mapping unofficial: copying the official client's settings as part of a sync (<see cref="OfficialSyncSettings"/>):
    /// staged while preparing, put in place at the next start the way osu.Desktop does, before the database is replaced.
    /// </summary>
    [TestFixture]
    public class OfficialSyncSettingsTest : RealmTest
    {
        private const string official_framework_config = "WindowMode = Borderless\nVolumeUniversal = 0.03\nRenderer = Automatic\n";
        private const string official_input_config = "{\"InputHandlers\":[{\"Description\":\"Mouse\",\"Sensitivity\":1.5}]}";

        private static readonly string official_game_config = string.Join('\n',
            "Token = official-token",
            "Username = official-user",
            "SavePassword = True",
            "SaveUsername = True",
            "WasSupporter = True",
            "Version = 2026.1117.0-lazer",
            "ReleaseStream = Lazer",
            "ShowFirstRunSetup = False",
            "ShowMobileDisclaimer = False",
            "IntroSequence = Triangles",
            "DimLevel = 0.7",
            "Skin = cffa69de-b3e3-4dee-8563-3c4f425c05d0",
            "LastProcessedMetadataId = 11122050",
            "SongSelectCollectionFilter = ",
            "OfficialOnlySetting = from-official",
            "");

        private static readonly string fork_game_config = string.Join('\n',
            "Token = fork-token",
            "Username = fork-user",
            "SavePassword = False",
            "SaveUsername = False",
            "WasSupporter = False",
            "Version = 2026.1215.0",
            "ReleaseStream = Lazer",
            "ShowFirstRunSetup = True",
            "ShowMobileDisclaimer = False",
            "IntroSequence = None",
            "DimLevel = 0.2",
            "Skin = 00000000-0000-0000-0000-000000000000",
            "LastProcessedMetadataId = -1",
            "ForkOnlySetting = from-fork",
            "");

        private string root = null!;
        private string userStorage = null!;
        private string officialPath = null!;

        // This client's data folder. Not the test host's storage, where the framework writes its own framework.ini.
        private Storage storage = null!;

        [SetUp]
        public void SetUp()
        {
            root = Path.Combine(Path.GetTempPath(), $"osu-mapping-settings-test-{Guid.NewGuid()}");
            userStorage = Path.Combine(root, "share");
            officialPath = Path.Combine(userStorage, OfficialClientLocator.OFFICIAL_FOLDER_NAME);

            Directory.CreateDirectory(officialPath);

            Directory.CreateDirectory(Path.Combine(root, "fork"));
            storage = new NativeStorage(Path.Combine(root, "fork"));
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        }

        [Test]
        public void TestMergeTakesOfficialValues()
        {
            var merged = parse(OfficialSyncSettings.MergeGameConfig(fork_game_config, official_game_config));

            Assert.That(merged["DimLevel"], Is.EqualTo("0.7"));
            Assert.That(merged["Skin"], Is.EqualTo("cffa69de-b3e3-4dee-8563-3c4f425c05d0"));
            Assert.That(merged["LastProcessedMetadataId"], Is.EqualTo("11122050"), "describes the official database, which comes along");
            Assert.That(merged["SongSelectCollectionFilter"], Is.Empty);
            Assert.That(merged["OfficialOnlySetting"], Is.EqualTo("from-official"), "official settings this client's file lacks are added");
        }

        [Test]
        public void TestMergeKeepsExcludedAndForkOnlySettings()
        {
            var merged = parse(OfficialSyncSettings.MergeGameConfig(fork_game_config, official_game_config));

            Assert.That(merged["Token"], Is.EqualTo("fork-token"));
            Assert.That(merged["Username"], Is.EqualTo("fork-user"));
            Assert.That(merged["SavePassword"], Is.EqualTo("False"));
            Assert.That(merged["SaveUsername"], Is.EqualTo("False"));
            Assert.That(merged["WasSupporter"], Is.EqualTo("False"));
            Assert.That(merged["Version"], Is.EqualTo("2026.1215.0"));
            Assert.That(merged["ShowFirstRunSetup"], Is.EqualTo("True"));
            Assert.That(merged["IntroSequence"], Is.EqualTo("None"));
            Assert.That(merged["ForkOnlySetting"], Is.EqualTo("from-fork"));
        }

        [Test]
        public void TestMergeWithoutForkConfigLeavesExcludedOut()
        {
            var merged = parse(OfficialSyncSettings.MergeGameConfig(null, official_game_config));

            foreach (string excluded in OfficialSyncSettings.EXCLUDED_GAME_SETTINGS)
                Assert.That(merged.ContainsKey(excluded), Is.False, $"{excluded} copied");

            Assert.That(merged["DimLevel"], Is.EqualTo("0.7"));
        }

        [Test]
        public void TestMergeTwiceIsTheSame()
        {
            string once = OfficialSyncSettings.MergeGameConfig(fork_game_config, official_game_config);
            Assert.That(OfficialSyncSettings.MergeGameConfig(once, official_game_config), Is.EqualTo(once));
        }

        [Test]
        public void TestExcludedSettingsExist()
        {
            string[] names = Enum.GetNames<OsuSetting>();

            foreach (string excluded in OfficialSyncSettings.EXCLUDED_GAME_SETTINGS)
                Assert.That(names, Does.Contain(excluded));
        }

        [Test]
        public void TestGameConfigFilenamesMatchConfigManagers()
        {
            var storage = new NativeStorage(Path.Combine(root, "config"));

            using (var release = new ExposedOsuConfigManager(storage))
                Assert.That(OfficialSyncSettings.GetGameConfigFilename(false), Is.EqualTo(release.ConfigFilename));

            using (var development = new ExposedDevelopmentOsuConfigManager(storage))
                Assert.That(OfficialSyncSettings.GetGameConfigFilename(true), Is.EqualTo(development.ConfigFilename));
        }

        [Test]
        public void TestPrepareStagesSettings() => RunTestWithRealm((realm, _) =>
        {
            createOfficialLibrary();
            writeOfficialSettings();

            var before = snapshot(officialPath);
            var result = prepare(realm, storage, true);

            var staging = new OfficialSyncStaging(storage.GetFullPath("."));

            Assert.That(result.SettingsFiles, Is.EquivalentTo(OfficialSyncSettings.FILENAMES));
            Assert.That(staging.LoadManifest()!.SettingsFiles, Is.EquivalentTo(OfficialSyncSettings.FILENAMES));

            foreach (string name in OfficialSyncSettings.FILENAMES)
            {
                Assert.That(File.ReadAllText(Path.Combine(staging.SettingsPath, name)), Is.EqualTo(File.ReadAllText(Path.Combine(officialPath, name))), name);
            }

            Assert.That(snapshot(officialPath), Is.EquivalentTo(before), "official folder changed");
        });

        [Test]
        public void TestPrepareStagesOnlyExistingSettings() => RunTestWithRealm((realm, _) =>
        {
            createOfficialLibrary();
            File.WriteAllText(Path.Combine(officialPath, OfficialSyncSettings.GAME_CONFIG_FILENAME), official_game_config);

            var result = prepare(realm, storage, true);

            Assert.That(result.SettingsFiles, Is.EquivalentTo(new[] { OfficialSyncSettings.GAME_CONFIG_FILENAME }));
        });

        [Test]
        public void TestUntickedCopiesNothing() => RunTestWithRealm((realm, _) =>
        {
            createOfficialLibrary();
            writeOfficialSettings();
            writeForkSettings(storage, OfficialSyncSettings.GAME_CONFIG_FILENAME);

            var result = prepare(realm, storage, false);
            var staging = new OfficialSyncStaging(storage.GetFullPath("."));

            Assert.That(result.SettingsFiles, Is.Null);
            Assert.That(staging.LoadManifest()!.SettingsFiles, Is.Null);
            Assert.That(Directory.Exists(staging.SettingsPath), Is.False);

            realm.Dispose();

            Assert.That(OfficialSyncSettings.ApplyPending(storage.GetFullPath("."), OfficialSyncSettings.GAME_CONFIG_FILENAME), Is.False);
            restart(storage);

            assertForkSettingsUnchanged(storage, OfficialSyncSettings.GAME_CONFIG_FILENAME);
        });

        [Test]
        public void TestSettingsAppliedAtStartup() => RunTestWithRealm((realm, _) =>
        {
            createOfficialLibrary();
            writeOfficialSettings();
            writeForkSettings(storage, OfficialSyncSettings.GAME_CONFIG_FILENAME);

            prepare(realm, storage, true);
            realm.Dispose();

            Assert.That(OfficialSyncSettings.ApplyPending(storage.GetFullPath("."), OfficialSyncSettings.GAME_CONFIG_FILENAME), Is.True);
            restart(storage);

            Assert.That(forkFile(storage, OfficialSyncSettings.FRAMEWORK_CONFIG_FILENAME), Is.EqualTo(official_framework_config));
            Assert.That(forkFile(storage, OfficialSyncSettings.INPUT_CONFIG_FILENAME), Is.EqualTo(official_input_config));

            var game = parse(forkFile(storage, OfficialSyncSettings.GAME_CONFIG_FILENAME));
            Assert.That(game["DimLevel"], Is.EqualTo("0.7"));
            Assert.That(game["Token"], Is.EqualTo("fork-token"));
            Assert.That(game["IntroSequence"], Is.EqualTo("None"));
            Assert.That(game["ForkOnlySetting"], Is.EqualTo("from-fork"));

            Assert.That(Directory.Exists(new OfficialSyncStaging(storage.GetFullPath(".")).Path), Is.False, "staging folder left behind");
        });

        [Test]
        public void TestWritesTheRunningBuildsGameConfig() => RunTestWithRealm((realm, _) =>
        {
            createOfficialLibrary();
            writeOfficialSettings();
            writeForkSettings(storage, OfficialSyncSettings.DEVELOPMENT_GAME_CONFIG_FILENAME);

            prepare(realm, storage, true);
            realm.Dispose();

            OfficialSyncSettings.ApplyPending(storage.GetFullPath("."), OfficialSyncSettings.DEVELOPMENT_GAME_CONFIG_FILENAME);
            restart(storage);

            var game = parse(forkFile(storage, OfficialSyncSettings.DEVELOPMENT_GAME_CONFIG_FILENAME));
            Assert.That(game["DimLevel"], Is.EqualTo("0.7"));
            Assert.That(game["IntroSequence"], Is.EqualTo("None"));
            Assert.That(File.Exists(storage.GetFullPath(OfficialSyncSettings.GAME_CONFIG_FILENAME)), Is.False, "the Release build's file was written");
        });

        [Test]
        public void TestIncompleteStagingAppliesNothing() => RunTestWithRealm((realm, _) =>
        {
            createOfficialLibrary();
            writeOfficialSettings();
            writeForkSettings(storage, OfficialSyncSettings.GAME_CONFIG_FILENAME);

            // Prepared, but the files weren't linked: the sync isn't applied, so neither are the settings.
            prepare(realm, storage, true, link: false);
            realm.Dispose();

            Assert.That(OfficialSyncSettings.ApplyPending(storage.GetFullPath("."), OfficialSyncSettings.GAME_CONFIG_FILENAME), Is.False);
            restart(storage);

            assertForkSettingsUnchanged(storage, OfficialSyncSettings.GAME_CONFIG_FILENAME);
            Assert.That(Directory.Exists(new OfficialSyncStaging(storage.GetFullPath(".")).Path), Is.False, "incomplete staging folder left behind");
        });

        [Test]
        public void TestNoManifestAppliesNothing() => RunTestWithRealm((realm, _) =>
        {
            createOfficialLibrary();
            writeOfficialSettings();
            writeForkSettings(storage, OfficialSyncSettings.GAME_CONFIG_FILENAME);

            prepare(realm, storage, true);
            realm.Dispose();

            // Like a preparation that stopped before writing the manifest.
            File.Delete(new OfficialSyncStaging(storage.GetFullPath(".")).ManifestPath);

            Assert.That(OfficialSyncSettings.ApplyPending(storage.GetFullPath("."), OfficialSyncSettings.GAME_CONFIG_FILENAME), Is.False);
            restart(storage);

            assertForkSettingsUnchanged(storage, OfficialSyncSettings.GAME_CONFIG_FILENAME);
        });

        [Test]
        public void TestInterruptedStartDoesNotApplyTwice() => RunTestWithRealm((realm, _) =>
        {
            createOfficialLibrary();
            writeOfficialSettings();

            prepare(realm, storage, true);
            realm.Dispose();

            string dataPath = storage.GetFullPath(".");
            Assert.That(OfficialSyncSettings.ApplyPending(dataPath, OfficialSyncSettings.GAME_CONFIG_FILENAME), Is.True);
            Assert.That(new OfficialSyncStaging(dataPath).SettingsApplied, Is.True);

            // The start stopped here (before the database was replaced); a setting changed meanwhile isn't overwritten again.
            File.WriteAllText(storage.GetFullPath(OfficialSyncSettings.FRAMEWORK_CONFIG_FILENAME), "WindowMode = Windowed\n");

            Assert.That(OfficialSyncSettings.ApplyPending(dataPath, OfficialSyncSettings.GAME_CONFIG_FILENAME), Is.False);
            Assert.That(forkFile(storage, OfficialSyncSettings.FRAMEWORK_CONFIG_FILENAME), Is.EqualTo("WindowMode = Windowed\n"));

            // The database is still replaced at the next start.
            var sync = OfficialSyncApplier.ApplyPending(storage);
            Assert.That(sync, Is.Not.Null);

            using (var synced = new RealmAccess(storage, OsuGameBase.CLIENT_DATABASE_FILENAME))
            {
                sync!.Finish(synced);
                Assert.That(synced.Run(r => r.All<BeatmapSetInfo>().Count()), Is.EqualTo(1));
            }
        });

        [Test]
        public void TestAppliedAfterSwapIfNotYet() => RunTestWithRealm((realm, _) =>
        {
            createOfficialLibrary();
            writeOfficialSettings();

            prepare(realm, storage, true);
            realm.Dispose();

            // The database was replaced (without the settings step), then the start stopped before the sync was finished.
            Assert.That(OfficialSyncApplier.ApplyPending(storage), Is.Not.Null);
            Assert.That(new OfficialSyncStaging(storage.GetFullPath(".")).IsSwapped, Is.True);

            Assert.That(OfficialSyncSettings.ApplyPending(storage.GetFullPath("."), OfficialSyncSettings.GAME_CONFIG_FILENAME), Is.True);
            Assert.That(forkFile(storage, OfficialSyncSettings.FRAMEWORK_CONFIG_FILENAME), Is.EqualTo(official_framework_config));

            restart(storage);
        });

        /// <summary>
        /// The rest of the start of <see cref="OsuGameBase"/>: replace the database, open it, finish.
        /// </summary>
        private static void restart(Storage storage)
        {
            var sync = OfficialSyncApplier.ApplyPending(storage);

            using (var realm = new RealmAccess(storage, OsuGameBase.CLIENT_DATABASE_FILENAME))
                sync?.Finish(realm);
        }

        private OfficialSyncPreparationResult prepare(RealmAccess realm, Storage storage, bool includeSettings, bool link = true)
        {
            string forkPath = storage.GetFullPath(".");
            var result = new OfficialSyncPreparer(new OfficialClientLocator(new[] { userStorage }, forkPath), realm, forkPath).Prepare(includeSettings);

            Assert.That(result.Status, Is.EqualTo(OfficialSyncPreparationStatus.Ready), result.Error);

            if (link)
            {
                var linked = new OfficialSyncLinker(forkPath).Link(false);
                Assert.That(linked.Status, Is.EqualTo(OfficialSyncLinkStatus.Done), linked.Error);
            }

            return result;
        }

        private void writeOfficialSettings()
        {
            File.WriteAllText(Path.Combine(officialPath, OfficialSyncSettings.GAME_CONFIG_FILENAME), official_game_config);
            File.WriteAllText(Path.Combine(officialPath, OfficialSyncSettings.FRAMEWORK_CONFIG_FILENAME), official_framework_config);
            File.WriteAllText(Path.Combine(officialPath, OfficialSyncSettings.INPUT_CONFIG_FILENAME), official_input_config);
        }

        private const string fork_framework_config = "WindowMode = Windowed\nVolumeUniversal = 0.5\n";
        private const string fork_input_config = "{\"InputHandlers\":[]}";

        private static void writeForkSettings(Storage storage, string gameConfigFilename)
        {
            File.WriteAllText(storage.GetFullPath(gameConfigFilename), fork_game_config);
            File.WriteAllText(storage.GetFullPath(OfficialSyncSettings.FRAMEWORK_CONFIG_FILENAME), fork_framework_config);
            File.WriteAllText(storage.GetFullPath(OfficialSyncSettings.INPUT_CONFIG_FILENAME), fork_input_config);
        }

        private static void assertForkSettingsUnchanged(Storage storage, string gameConfigFilename)
        {
            Assert.That(forkFile(storage, gameConfigFilename), Is.EqualTo(fork_game_config));
            Assert.That(forkFile(storage, OfficialSyncSettings.FRAMEWORK_CONFIG_FILENAME), Is.EqualTo(fork_framework_config));
            Assert.That(forkFile(storage, OfficialSyncSettings.INPUT_CONFIG_FILENAME), Is.EqualTo(fork_input_config));
        }

        private static string forkFile(Storage storage, string name) => File.ReadAllText(storage.GetFullPath(name));

        private static Dictionary<string, string> parse(string ini) => OfficialSyncSettings.ParseIni(ini).ToDictionary(s => s.Key, s => s.Value);

        /// <summary>
        /// An official database with one beatmap set and every file it references, like a closed official client.
        /// </summary>
        private void createOfficialLibrary()
        {
            using (var official = new RealmAccess(new NativeStorage(officialPath), OsuGameBase.CLIENT_DATABASE_FILENAME))
            {
                official.Write(r =>
                {
                    var ruleset = CreateRuleset();
                    r.Add(ruleset);
                    r.Add(CreateBeatmapSet(ruleset));
                });

                foreach (string hash in official.Run(r => r.All<RealmFile>().AsEnumerable().Select(f => f.Hash).ToList()))
                {
                    string path = Path.Combine(officialPath, "files", new RealmFileHash(hash).GetStoragePath());
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    File.WriteAllText(path, hash);
                }
            }
        }

        // Folders by path only: on Windows, their listed times can change right after their files are written.
        private static List<string> snapshot(string folder) =>
            new DirectoryInfo(folder).EnumerateFileSystemInfos("*", SearchOption.AllDirectories)
                                     .Select(i => i is FileInfo f ? $"{f.FullName} {f.Length} {f.LastWriteTimeUtc.Ticks}" : i.FullName)
                                     .ToList();

        private record RealmFileHash(string Hash) : IFileInfo;

        private class ExposedOsuConfigManager : OsuConfigManager
        {
            public ExposedOsuConfigManager(Storage storage)
                : base(storage)
            {
            }

            public string ConfigFilename => Filename;
        }

        private class ExposedDevelopmentOsuConfigManager : DevelopmentOsuConfigManager
        {
            public ExposedDevelopmentOsuConfigManager(Storage storage)
                : base(storage)
            {
            }

            public string ConfigFilename => Filename;
        }
    }
}

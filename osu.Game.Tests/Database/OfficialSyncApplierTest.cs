// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Extensions;
using osu.Framework.Input;
using osu.Framework.Input.Bindings;
using osu.Framework.Platform;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.Extensions;
using osu.Game.Input;
using osu.Game.Input.Bindings;
using osu.Game.IO;
using osu.Game.Models;
using osu.Game.Rulesets;
using FileInfo = System.IO.FileInfo;

namespace osu.Game.Tests.Database
{
    /// <summary>
    /// The whole sync: prepare and link the files while the game runs (<see cref="OfficialSyncPreparer"/>, <see cref="OfficialSyncLinker"/>),
    /// then apply at the next start the way <see cref="OsuGameBase"/> does (<see cref="OfficialSyncApplier"/>).
    /// </summary>
    [TestFixture]
    public class OfficialSyncApplierTest : RealmTest
    {
        private static readonly KeyCombination rebound_clone = new KeyCombination(InputKey.Control, InputKey.Shift, InputKey.T);

        private string root = null!;
        private string userStorage = null!;
        private string officialPath = null!;

        [SetUp]
        public void SetUp()
        {
            root = Path.Combine(Path.GetTempPath(), $"osu-mapping-apply-test-{Guid.NewGuid()}");
            userStorage = Path.Combine(root, "share");
            officialPath = Path.Combine(userStorage, OfficialClientLocator.OFFICIAL_FOLDER_NAME);

            Directory.CreateDirectory(officialPath);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        }

        [Test]
        public void TestNothingPending() => RunTestWithRealm((realm, storage) =>
        {
            realm.Dispose();

            Assert.That(OfficialSyncApplier.ApplyPending(storage), Is.Null);
        });

        [Test]
        public void TestSyncIntoEmptyFork() => RunTestWithRealm((realm, storage) =>
        {
            var official = createOfficialLibrary(2);

            prepare(realm, storage);
            realm.Dispose();

            using (var synced = restart(storage, out var sync))
            {
                Assert.That(sync, Is.Not.Null);
                Assert.That(beatmapSetIds(synced), Is.EquivalentTo(official));

                foreach (string hash in synced.Run(r => r.All<RealmFile>().AsEnumerable().Select(f => f.Hash).ToList()))
                    Assert.That(File.Exists(forkFilePath(storage, hash)), Is.True, $"{hash} missing");
            }

            assertNoStaging(storage);
        });

        [Test]
        public void TestSyncOverForkWithOwnMaps() => RunTestWithRealm((realm, storage) =>
        {
            var official = createOfficialLibrary(2);
            var forkFiles = addForkMap(realm, storage);

            // A file in this client's files folder that its own database doesn't list either.
            string strayFile = storeFile(storage.GetFullPath("files"), "stray".ComputeSHA2Hash());

            prepare(realm, storage);
            realm.Dispose();

            using (var synced = restart(storage, out _))
            {
                Assert.That(beatmapSetIds(synced), Is.EquivalentTo(official), "only the official maps");
                Assert.That(synced.Run(r => r.All<RealmFile>().AsEnumerable().Select(f => f.Hash).Intersect(forkFiles).Count()), Is.Zero);
            }

            foreach (string file in forkFiles.Select(h => forkFilePath(storage, h)).Append(strayFile))
                Assert.That(File.Exists(file), Is.False, $"{file} is still there");

            assertNoStaging(storage);
        });

        [Test]
        public void TestFilesUsedByNewDatabaseKept() => RunTestWithRealm((realm, storage) =>
        {
            createOfficialLibrary(1);
            prepare(realm, storage);
            realm.Dispose();

            // Linked before the restart.
            var hashes = hashesOf(Path.Combine(storage.GetFullPath("."), OfficialSyncStaging.FOLDER_NAME, OsuGameBase.CLIENT_DATABASE_FILENAME));
            Assert.That(hashes, Is.Not.Empty);

            // Not a stored file: left alone.
            string other = Path.Combine(storage.GetFullPath("files"), "readme.txt");
            File.WriteAllText(other, string.Empty);

            restart(storage, out _).Dispose();

            foreach (string hash in hashes)
                Assert.That(File.Exists(forkFilePath(storage, hash)), Is.True);
            Assert.That(File.Exists(other), Is.True);
        });

        [Test]
        public void TestIncompleteStagingNotApplied() => RunTestWithRealm((realm, storage) =>
        {
            createOfficialLibrary(2);
            var forkFiles = addForkMap(realm, storage);
            var forkSets = beatmapSetIds(realm);

            prepare(realm, storage);
            realm.Dispose();

            // An interrupted preparation: no manifest.
            File.Delete(new OfficialSyncStaging(storage.GetFullPath(".")).ManifestPath);

            using (var restarted = restart(storage, out var sync))
            {
                Assert.That(sync, Is.Null);
                Assert.That(beatmapSetIds(restarted), Is.EquivalentTo(forkSets), "the fork's own library");
            }

            foreach (string hash in forkFiles)
                Assert.That(File.Exists(forkFilePath(storage, hash)), Is.True);

            assertNoStaging(storage);
        });

        [Test]
        public void TestNotLinkedNotApplied() => RunTestWithRealm((realm, storage) =>
        {
            createOfficialLibrary(2);
            addForkMap(realm, storage);
            var forkSets = beatmapSetIds(realm);

            // The game stopped while linking the files: the new database would miss them.
            prepare(realm, storage, link: false);
            realm.Dispose();

            using (var restarted = restart(storage, out var sync))
            {
                Assert.That(sync, Is.Null);
                Assert.That(beatmapSetIds(restarted), Is.EquivalentTo(forkSets), "the fork's own library");
            }

            assertNoStaging(storage);
        });

        [Test]
        public void TestInterruptedAfterSwapIsFinished() => RunTestWithRealm((realm, storage) =>
        {
            var official = createOfficialLibrary(1);

            realm.Write(r => r.Add(new RealmKeyBinding(GlobalAction.EditorCloneTimingPointToCurrentTime, rebound_clone)));
            prepare(realm, storage);
            realm.Dispose();

            // The game stopped right after the swap: Finish never ran.
            Assert.That(OfficialSyncApplier.ApplyPending(storage), Is.Not.Null);

            var staging = new OfficialSyncStaging(storage.GetFullPath("."));
            Assert.That(staging.IsSwapped, Is.True);

            using (var synced = restart(storage, out var sync))
            {
                Assert.That(sync, Is.Not.Null);
                Assert.That(beatmapSetIds(synced), Is.EquivalentTo(official));
                Assert.That(bindingsFor(synced, GlobalAction.EditorCloneTimingPointToCurrentTime), Is.EqualTo(new[] { rebound_clone.ToString() }));
            }

            assertNoStaging(storage);
        });

        [Test]
        public void TestReboundForkActionKept() => RunTestWithRealm((realm, storage) =>
        {
            // The official client knows nothing of the fork's actions, but give it a stray binding for one anyway.
            createOfficialLibrary(1, r => r.Add(new RealmKeyBinding(GlobalAction.EditorCloneTimingPointToCurrentTime, new KeyCombination(InputKey.F1))));

            register(realm);
            realm.Write(r =>
            {
                r.All<RealmKeyBinding>().Single(b => b.ActionInt == (int)GlobalAction.EditorCloneTimingPointToCurrentTime).KeyCombination = rebound_clone;
                r.All<RealmKeyBinding>().First(b => b.ActionInt == (int)GlobalAction.Back && b.RulesetName == null).KeyCombination = new KeyCombination(InputKey.F2);
            });

            prepare(realm, storage);
            realm.Dispose();

            using (var synced = restart(storage, out _))
            {
                register(synced);

                Assert.That(bindingsFor(synced, GlobalAction.EditorCloneTimingPointToCurrentTime), Is.EqualTo(new[] { rebound_clone.ToString() }), "rebound fork action");

                // Not rebound: the default.
                Assert.That(bindingsFor(synced, GlobalAction.EditorCloneTimingPointToCurrentTimeKeepingNextBarLine),
                    Is.EqualTo(new[] { new KeyCombination(InputKey.Shift, InputKey.Alt, InputKey.T).ToString() }));

                // Official actions come from the official database (empty here: defaults), not from the fork.
                Assert.That(bindingsFor(synced, GlobalAction.Back), Does.Not.Contain(new KeyCombination(InputKey.F2).ToString()));
            }
        });

        [Test]
        public void TestDebugVersionedDatabasesRemoved() => RunTestWithRealm((realm, storage) =>
        {
            createOfficialLibrary(1);
            prepare(realm, storage);
            realm.Dispose();

            string dataPath = storage.GetFullPath(".");
            string[] replaced = { "client_52.realm", "client_53.realm.lock", "client_newer_version.realm" };
            string[] kept = { "client_1734000000_corrupt.realm", "online.db", "game.ini" };

            foreach (string name in replaced.Concat(kept))
                File.WriteAllText(Path.Combine(dataPath, name), string.Empty);
            Directory.CreateDirectory(Path.Combine(dataPath, "client_53.realm.management"));

            Assert.That(OfficialSyncApplier.ApplyPending(storage), Is.Not.Null);

            Assert.That(OfficialSyncApplier.GetDatabaseEntries(dataPath).Select(Path.GetFileName), Is.EqualTo(new[] { OsuGameBase.CLIENT_DATABASE_FILENAME }));

            foreach (string name in kept)
                Assert.That(File.Exists(Path.Combine(dataPath, name)), Is.True, name);

            restart(storage, out _).Dispose();
        });

        [Test]
        public void TestOfficialFolderUnchanged() => RunTestWithRealm((realm, storage) =>
        {
            createOfficialLibrary(2);
            addForkMap(realm, storage);

            var before = snapshot(officialPath);

            prepare(realm, storage);
            realm.Dispose();
            restart(storage, out _).Dispose();

            Assert.That(snapshot(officialPath), Is.EquivalentTo(before));
        });

        /// <summary>
        /// The start of <see cref="OsuGameBase"/>: apply, open the database, finish.
        /// </summary>
        private static RealmAccess restart(Storage storage, out OfficialSyncApplier? sync)
        {
            sync = OfficialSyncApplier.ApplyPending(storage);
            var realm = new RealmAccess(storage, OsuGameBase.CLIENT_DATABASE_FILENAME);
            sync?.Finish(realm);
            return realm;
        }

        private void prepare(RealmAccess realm, OsuStorage storage, bool link = true)
        {
            string forkPath = storage.GetFullPath(".");
            var result = new OfficialSyncPreparer(new OfficialClientLocator(new[] { userStorage }, forkPath), realm, forkPath).Prepare();

            Assert.That(result.Status, Is.EqualTo(OfficialSyncPreparationStatus.Ready), result.Error);

            if (link)
            {
                var linked = new OfficialSyncLinker(forkPath).Link(false);
                Assert.That(linked.Status, Is.EqualTo(OfficialSyncLinkStatus.Done), linked.Error);
            }
        }

        private static void register(RealmAccess realm)
            => new RealmKeyBindingStore(realm, new ReadableKeyCombinationProvider()).Register(new GlobalActionContainer(null), Enumerable.Empty<RulesetInfo>());

        /// <summary>
        /// Creates an official database with beatmap sets in its own folder, with every file it references.
        /// </summary>
        /// <returns>The IDs of the beatmap sets.</returns>
        private List<Guid> createOfficialLibrary(int sets, Action<Realms.Realm>? extra = null)
        {
            var officialStorage = new NativeStorage(officialPath);
            List<Guid> ids;

            using (var official = new RealmAccess(officialStorage, OsuGameBase.CLIENT_DATABASE_FILENAME))
            {
                official.Write(r =>
                {
                    var ruleset = CreateRuleset();
                    r.Add(ruleset);

                    for (int i = 0; i < sets; i++)
                        r.Add(CreateBeatmapSet(ruleset));

                    extra?.Invoke(r);
                });

                ids = beatmapSetIds(official);

                foreach (string hash in official.Run(r => r.All<RealmFile>().AsEnumerable().Select(f => f.Hash).ToList()))
                    storeFile(Path.Combine(officialPath, "files"), hash);
            }

            // Only the database and files, like a closed official client.
            foreach (string entry in Directory.EnumerateFileSystemEntries(officialPath).Where(e => Path.GetFileName(e).StartsWith("client.realm.", StringComparison.Ordinal)))
            {
                if (Directory.Exists(entry))
                    Directory.Delete(entry, true);
                else
                    File.Delete(entry);
            }

            return ids;
        }

        /// <summary>
        /// A map made in the fork: in its database, and its files in its <c>files</c> folder.
        /// </summary>
        /// <returns>The hashes of its files.</returns>
        private static List<string> addForkMap(RealmAccess realm, OsuStorage storage)
        {
            var set = CreateBeatmapSet(CreateRuleset());
            var hashes = set.Files.Select(f => f.File.Hash).ToList();

            realm.Write(r =>
            {
                var ruleset = r.All<RulesetInfo>().FirstOrDefault() ?? r.Add(CreateRuleset());
                foreach (var b in set.Beatmaps)
                    b.Ruleset = ruleset;
                r.Add(set);
            });

            foreach (string hash in hashes)
                storeFile(storage.GetFullPath("files"), hash);

            return hashes;
        }

        private static string storeFile(string filesPath, string hash)
        {
            string path = Path.Combine(filesPath, new RealmFileHash(hash).GetStoragePath());
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, hash);
            return path;
        }

        private static string forkFilePath(Storage storage, string hash) => Path.Combine(storage.GetFullPath("files"), new RealmFileHash(hash).GetStoragePath());

        private static List<Guid> beatmapSetIds(RealmAccess realm) => realm.Run(r => r.All<BeatmapSetInfo>().AsEnumerable().Select(s => s.ID).ToList());

        private static string[] bindingsFor(RealmAccess realm, GlobalAction action) => realm.Run(r =>
            r.All<RealmKeyBinding>().Where(b => b.ActionInt == (int)action && b.RulesetName == null).AsEnumerable().Select(b => b.KeyCombinationString).ToArray());

        private static List<string> hashesOf(string databasePath)
        {
            var staged = new NativeStorage(Path.GetDirectoryName(databasePath)!);
            var config = new Realms.RealmConfiguration(databasePath) { IsDynamic = true, IsReadOnly = true };

            var hashes = OfficialClientLocator.RunWithoutSynchronizationContext(() =>
            {
                using (var r = Realms.Realm.GetInstance(config))
                    return r.DynamicApi.All("File").AsEnumerable().Select(f => f.DynamicApi.Get<string>("Hash")).ToList();
            });

            // Opening the copy left realm's lock and management files in the staging folder; they'd make it look different.
            foreach (string entry in Directory.EnumerateFileSystemEntries(staged.GetFullPath(".")).Where(e => e != databasePath && Path.GetFileName(e).StartsWith("client.realm", StringComparison.Ordinal)))
            {
                if (Directory.Exists(entry))
                    Directory.Delete(entry, true);
                else
                    File.Delete(entry);
            }

            return hashes;
        }

        private static void assertNoStaging(Storage storage)
            => Assert.That(Directory.Exists(Path.Combine(storage.GetFullPath("."), OfficialSyncStaging.FOLDER_NAME)), Is.False, "staging folder left behind");

        private static List<string> snapshot(string folder) =>
            new DirectoryInfo(folder).EnumerateFileSystemInfos("*", SearchOption.AllDirectories)
                                     .Select(i => $"{i.FullName} {(i as FileInfo)?.Length} {i.LastWriteTimeUtc.Ticks}")
                                     .ToList();

        private record RealmFileHash(string Hash) : IFileInfo;
    }
}

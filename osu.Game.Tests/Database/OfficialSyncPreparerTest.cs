// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using osu.Framework.Input.Bindings;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.Extensions;
using osu.Game.Input.Bindings;
using osu.Game.IO;
using Realms;
using Realms.Schema;
using FileInfo = System.IO.FileInfo;

namespace osu.Game.Tests.Database
{
    [TestFixture]
    public class OfficialSyncPreparerTest : RealmTest
    {
        private string root = null!;
        private string userStorage = null!;
        private string officialPath = null!;
        private string forkPath = null!;

        private string officialDatabasePath => Path.Combine(officialPath, OsuGameBase.CLIENT_DATABASE_FILENAME);

        [SetUp]
        public void SetUp()
        {
            root = Path.Combine(Path.GetTempPath(), $"osu-mapping-sync-test-{Guid.NewGuid()}");
            userStorage = Path.Combine(root, "share");
            officialPath = Path.Combine(userStorage, OfficialClientLocator.OFFICIAL_FOLDER_NAME);
            forkPath = Path.Combine(userStorage, "osu-mapping");

            Directory.CreateDirectory(userStorage);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        }

        [Test]
        public void TestNoOfficialInstall() => RunTestWithRealm((realm, _) =>
        {
            var result = prepare(realm);

            Assert.That(result.Status, Is.EqualTo(OfficialSyncPreparationStatus.NoOfficialInstall));
            assertNoStaging();
        });

        [Test]
        public void TestNoOfficialDatabase() => RunTestWithRealm((realm, _) =>
        {
            Directory.CreateDirectory(officialPath);

            var result = prepare(realm);

            Assert.That(result.Status, Is.EqualTo(OfficialSyncPreparationStatus.NoOfficialDatabase));
            assertNoStaging();
        });

        [Test]
        public void TestRefusedWhenOfficialSchemaNewer() => RunTestWithRealm((realm, _) =>
        {
            createDynamicOfficialDatabase(OfficialClientLocator.ForkSchemaVersion + 1);

            var result = prepare(realm);

            Assert.That(result.Status, Is.EqualTo(OfficialSyncPreparationStatus.OfficialNewer));
            Assert.That(result.OfficialSchemaVersion, Is.EqualTo((ulong)OfficialClientLocator.ForkSchemaVersion + 1));
            assertNoStaging();
        });

        [Test]
        public void TestBrokenCopy() => RunTestWithRealm((realm, storage) =>
        {
            Directory.CreateDirectory(officialPath);
            File.WriteAllText(officialDatabasePath, "not a realm file");

            var result = prepare(realm);

            Assert.That(result.Status, Is.EqualTo(OfficialSyncPreparationStatus.CopyCheckFailed));
            Assert.That(result.Error, Is.Not.Null);
            assertNoStaging();
        });

        [Test]
        public void TestTruncatedCopy() => RunTestWithRealm((realm, storage) =>
        {
            createOfficialLibrary(realm, storage);

            // Like a copy taken halfway through a write.
            byte[] database = File.ReadAllBytes(officialDatabasePath);
            File.WriteAllBytes(officialDatabasePath, database.Take(database.Length / 2).ToArray());

            var result = prepare(realm);

            Assert.That(result.Status, Is.EqualTo(OfficialSyncPreparationStatus.CopyCheckFailed));
            assertNoStaging();
        });

        [Test]
        public void TestMissingReferencedFile() => RunTestWithRealm((realm, storage) =>
        {
            var hashes = createOfficialLibrary(realm, storage);
            File.Delete(officialFilePath(hashes[3]));

            var result = prepare(realm);

            Assert.That(result.Status, Is.EqualTo(OfficialSyncPreparationStatus.CopyCheckFailed));
            Assert.That(result.MissingFiles, Is.EquivalentTo(new[] { hashes[3] }));
            assertNoStaging();
        });

        [Test]
        public void TestRetryAfterFailedCheck() => RunTestWithRealm((realm, storage) =>
        {
            var hashes = createOfficialLibrary(realm, storage);
            string file = officialFilePath(hashes[0]);
            string aside = Path.Combine(root, "aside");
            File.Move(file, aside);

            Assert.That(prepare(realm).Status, Is.EqualTo(OfficialSyncPreparationStatus.CopyCheckFailed));

            // The official client finished writing.
            File.Move(aside, file);

            Assert.That(prepare(realm).Status, Is.EqualTo(OfficialSyncPreparationStatus.Ready));
            Assert.That(new OfficialSyncStaging(forkPath).IsPrepared, Is.True);
        });

        [Test]
        public void TestGoodCopy() => RunTestWithRealm((realm, storage) =>
        {
            var hashes = createOfficialLibrary(realm, storage);

            var result = prepare(realm);

            Assert.That(result.Status, Is.EqualTo(OfficialSyncPreparationStatus.Ready));
            Assert.That(result.ReferencedFileCount, Is.EqualTo(hashes.Count));

            var staging = new OfficialSyncStaging(forkPath);
            Assert.That(staging.IsPrepared, Is.True);
            Assert.That(staging.IsComplete, Is.False, "files not linked yet");

            // Only the three staging files: realm's lock and management files from the check are gone.
            Assert.That(Directory.GetFileSystemEntries(staging.Path).Select(Path.GetFileName),
                Is.EquivalentTo(new[] { OsuGameBase.CLIENT_DATABASE_FILENAME, "key-bindings.json", "manifest.json" }));

            Assert.That(File.ReadAllBytes(staging.DatabasePath), Is.EqualTo(File.ReadAllBytes(officialDatabasePath)));

            var manifest = staging.LoadManifest();
            Assert.That(manifest?.OfficialDataPath, Is.EqualTo(officialPath));
            Assert.That(manifest?.OfficialSchemaVersion, Is.EqualTo((ulong)OfficialClientLocator.ForkSchemaVersion));
            Assert.That(manifest?.ReferencedFileCount, Is.EqualTo(hashes.Count));
        });

        [Test]
        public void TestGoodCopyReplacesEarlierStaging() => RunTestWithRealm((realm, storage) =>
        {
            createOfficialLibrary(realm, storage);

            var staging = new OfficialSyncStaging(forkPath);
            Directory.CreateDirectory(staging.Path);
            File.WriteAllText(Path.Combine(staging.Path, "leftover"), string.Empty);

            Assert.That(prepare(realm).Status, Is.EqualTo(OfficialSyncPreparationStatus.Ready));
            Assert.That(File.Exists(Path.Combine(staging.Path, "leftover")), Is.False);
        });

        [Test]
        public void TestFailureRemovesEarlierStaging() => RunTestWithRealm((realm, storage) =>
        {
            createOfficialLibrary(realm, storage);
            Assert.That(prepare(realm).Status, Is.EqualTo(OfficialSyncPreparationStatus.Ready));

            File.WriteAllText(officialDatabasePath, "not a realm file");

            Assert.That(prepare(realm).Status, Is.EqualTo(OfficialSyncPreparationStatus.CopyCheckFailed));
            assertNoStaging();
        });

        [Test]
        public void TestCancelled() => RunTestWithRealm((realm, storage) =>
        {
            createOfficialLibrary(realm, storage);

            Assert.Throws<OperationCanceledException>(() => prepare(realm, new CancellationToken(true)));
            assertNoStaging();
        });

        [Test]
        public void TestOfficialFolderUnchanged() => RunTestWithRealm((realm, storage) =>
        {
            createOfficialLibrary(realm, storage);

            var before = snapshot(officialPath);
            Assert.That(prepare(realm).Status, Is.EqualTo(OfficialSyncPreparationStatus.Ready));
            var after = snapshot(officialPath);

            Assert.That(after, Is.EquivalentTo(before));
        });

        [Test]
        public void TestForkKeyBindingsSaved() => RunTestWithRealm((realm, storage) =>
        {
            createOfficialLibrary(realm, storage);

            realm.Write(r =>
            {
                // A rebound fork action, a fork action in a ruleset variant, and an official action (not saved).
                r.Add(new RealmKeyBinding(GlobalAction.EditorCloneTimingPointToCurrentTime, new KeyCombination(InputKey.Shift, InputKey.T)));
                r.Add(new RealmKeyBinding(1001, new KeyCombination(InputKey.Control, InputKey.K), "osu", 2));
                r.Add(new RealmKeyBinding(GlobalAction.Back, new KeyCombination(InputKey.Escape)));
            });

            var result = prepare(realm);

            Assert.That(result.Status, Is.EqualTo(OfficialSyncPreparationStatus.Ready));
            Assert.That(result.SavedKeyBindingCount, Is.EqualTo(2));

            Assert.That(new OfficialSyncStaging(forkPath).LoadKeyBindings(), Is.EquivalentTo(new[]
            {
                new SavedKeyBinding((int)GlobalAction.EditorCloneTimingPointToCurrentTime, new KeyCombination(InputKey.Shift, InputKey.T).ToString(), null, null),
                new SavedKeyBinding(1001, new KeyCombination(InputKey.Control, InputKey.K).ToString(), "osu", 2),
            }));
        });

        [Test]
        public void TestNoForkKeyBindings() => RunTestWithRealm((realm, storage) =>
        {
            createOfficialLibrary(realm, storage);

            Assert.That(prepare(realm).Status, Is.EqualTo(OfficialSyncPreparationStatus.Ready));
            Assert.That(new OfficialSyncStaging(forkPath).LoadKeyBindings(), Is.Empty);
        });

        private OfficialSyncPreparationResult prepare(RealmAccess realm, CancellationToken cancellationToken = default)
            => new OfficialSyncPreparer(new OfficialClientLocator(new[] { userStorage }, forkPath), realm, forkPath).Prepare(cancellationToken: cancellationToken);

        private void assertNoStaging() => Assert.That(Directory.Exists(Path.Combine(forkPath, OfficialSyncStaging.FOLDER_NAME)), Is.False, "staging folder left behind");

        /// <summary>
        /// Writes beatmap sets to the test database and copies it to the official folder, with every file it references.
        /// </summary>
        /// <returns>The referenced file hashes.</returns>
        private List<string> createOfficialLibrary(RealmAccess realm, OsuStorage storage)
        {
            realm.Write(r =>
            {
                var ruleset = CreateRuleset();
                r.Add(ruleset);
                r.Add(CreateBeatmapSet(ruleset));
                r.Add(CreateBeatmapSet(ruleset));
            });

            var hashes = realm.Run(r => r.All<BeatmapSetInfo>().AsEnumerable().SelectMany(s => s.Files).Select(f => f.File.Hash).Distinct().ToList());

            Directory.CreateDirectory(officialPath);

            using (var source = OfficialInstall.OpenShared(storage.GetFullPath(realm.Filename)))
            using (var destination = File.Create(officialDatabasePath))
                source.CopyTo(destination);

            foreach (string hash in hashes)
            {
                string path = officialFilePath(hash);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, hash);
            }

            return hashes;
        }

        private string officialFilePath(string hash) => Path.Combine(officialPath, "files", new RealmFileHash(hash).GetStoragePath());

        private void createDynamicOfficialDatabase(int schemaVersion)
        {
            Directory.CreateDirectory(officialPath);

            var config = new RealmConfiguration(officialDatabasePath)
            {
                IsDynamic = true,
                Schema = new RealmSchema.Builder
                {
                    new ObjectSchema.Builder("Thing") { Property.Primitive("Value", RealmValueType.Int) }
                }.Build(),
                SchemaVersion = (ulong)schemaVersion,
            };

            OfficialClientLocator.RunWithoutSynchronizationContext(() =>
            {
                using (Realm.GetInstance(config))
                {
                }

                return 0;
            });
        }

        // Folders by path only: on Windows, their listed times can change right after their files are written.
        private static List<string> snapshot(string folder) =>
            new DirectoryInfo(folder).EnumerateFileSystemInfos("*", SearchOption.AllDirectories)
                                     .Select(i => i is FileInfo f ? $"{f.FullName} {f.Length} {f.LastWriteTimeUtc.Ticks}" : i.FullName)
                                     .ToList();

        private record RealmFileHash(string Hash) : IFileInfo;
    }
}

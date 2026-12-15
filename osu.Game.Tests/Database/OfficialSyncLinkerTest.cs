// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using osu.Framework.Extensions;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.Extensions;
using osu.Game.IO;
using FileInfo = System.IO.FileInfo;

namespace osu.Game.Tests.Database
{
    [TestFixture]
    public class OfficialSyncLinkerTest : RealmTest
    {
        private string root = null!;
        private string userStorage = null!;
        private string officialPath = null!;
        private string forkPath = null!;

        private string officialFilesPath => Path.Combine(officialPath, "files");
        private string forkFilesPath => Path.Combine(forkPath, "files");

        [SetUp]
        public void SetUp()
        {
            root = Path.Combine(Path.GetTempPath(), $"osu-mapping-link-test-{Guid.NewGuid()}");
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
        public void TestNotPrepared()
        {
            var result = new OfficialSyncLinker(forkPath).Link(false);

            Assert.That(result.Status, Is.EqualTo(OfficialSyncLinkStatus.NotPrepared));
            Assert.That(Directory.Exists(forkFilesPath), Is.False);
        }

        [Test]
        public void TestLink() => RunTestWithRealm((realm, storage) =>
        {
            var hashes = createOfficialLibrary(realm, storage);
            var progress = new List<OfficialSyncLinkProgress>();

            prepare(realm);
            var result = new OfficialSyncLinker(forkPath).Link(false, new SynchronousProgress(progress.Add));

            Assert.That(result.Status, Is.EqualTo(OfficialSyncLinkStatus.Done), result.Error);
            Assert.That(result.Linked, Is.EqualTo(hashes.Count));
            Assert.That(result.Copied, Is.Zero);
            Assert.That(result.Skipped, Is.Zero);

            foreach (string hash in hashes)
            {
                Assert.That(File.ReadAllText(forkFilePath(hash)), Is.EqualTo(File.ReadAllText(officialFilePath(hash))));
                Assert.That(HardLinkHelper.GetFileLinkCount(forkFilePath(hash)), Is.EqualTo(2), "a hard link, not a copy");
            }

            var last = progress.Last();
            Assert.That(last.Files, Is.EqualTo(hashes.Count));
            Assert.That(last.TotalFiles, Is.EqualTo(hashes.Count));
            Assert.That(last.Bytes, Is.EqualTo(last.TotalBytes));
            Assert.That(last.TotalBytes, Is.GreaterThan(0));

            var staging = new OfficialSyncStaging(forkPath);
            Assert.That(staging.IsComplete, Is.True);
            Assert.That(staging.LoadFilesLinked()?.Linked, Is.EqualTo(hashes.Count));
        });

        [Test]
        public void TestOnlyStoredFilesLinked() => RunTestWithRealm((realm, storage) =>
        {
            var hashes = createOfficialLibrary(realm, storage);

            // Not named like a stored file (e.g. a half-written one): left alone.
            writeFile(Path.Combine(officialFilesPath, "a", "ab", "something.tmp"), "half");

            prepare(realm);

            Assert.That(new OfficialSyncLinker(forkPath).Link(false).Status, Is.EqualTo(OfficialSyncLinkStatus.Done));
            Assert.That(Directory.EnumerateFiles(forkFilesPath, "*", SearchOption.AllDirectories).Select(Path.GetFileName), Is.EquivalentTo(hashes));
        });

        [Test]
        public void TestSkipsFilesAlreadyThere() => RunTestWithRealm((realm, storage) =>
        {
            var hashes = createOfficialLibrary(realm, storage);
            string copied = addOfficialFile("already copied");
            string damaged = addOfficialFile("official content");

            prepare(realm);

            // The same content, but not a link (another modification time): hashed, and skipped.
            writeFile(forkFilePath(copied), "already copied");
            File.SetLastWriteTimeUtc(forkFilePath(copied), new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));

            // The name of a stored file, but other content: replaced.
            writeFile(forkFilePath(damaged), "something else");

            var linker = new OfficialSyncLinker(forkPath);
            var first = linker.Link(false);

            Assert.That(first.Status, Is.EqualTo(OfficialSyncLinkStatus.Done));
            Assert.That(first.Skipped, Is.EqualTo(1));
            Assert.That(first.Linked, Is.EqualTo(hashes.Count + 1));
            Assert.That(HardLinkHelper.GetFileLinkCount(forkFilePath(copied)), Is.EqualTo(1), "the fork's own copy stays");
            Assert.That(File.ReadAllText(forkFilePath(damaged)), Is.EqualTo("official content"));

            // Linking again (e.g. after a cancelled restart): everything is there already.
            var second = linker.Link(false);

            Assert.That(second.Status, Is.EqualTo(OfficialSyncLinkStatus.Done));
            Assert.That(second.Skipped, Is.EqualTo(hashes.Count + 2));
            Assert.That(second.Linked, Is.Zero);
        });

        [Test]
        public void TestCopyFallback() => RunTestWithRealm((realm, storage) =>
        {
            var hashes = createOfficialLibrary(realm, storage);

            prepare(realm);

            // As if the official library were on another drive.
            var linker = new OfficialSyncLinker(forkPath, noHardLinks);
            var result = linker.Link(true);

            Assert.That(result.Status, Is.EqualTo(OfficialSyncLinkStatus.Done), result.Error);
            Assert.That(result.Copied, Is.EqualTo(hashes.Count));
            Assert.That(result.Linked, Is.Zero);

            foreach (string hash in hashes)
            {
                Assert.That(File.ReadAllText(forkFilePath(hash)), Is.EqualTo(File.ReadAllText(officialFilePath(hash))));
                Assert.That(HardLinkHelper.GetFileLinkCount(forkFilePath(hash)), Is.EqualTo(1), "a copy");
            }

            Assert.That(new OfficialSyncStaging(forkPath).IsComplete, Is.True);
            Assert.That(Directory.GetFiles(new OfficialSyncStaging(forkPath).Path), Has.None.EndsWith(".tmp"), "temporary copy left behind");

            // The copies count as already there next time, without hashing them again.
            Assert.That(linker.Link(true).Skipped, Is.EqualTo(hashes.Count));
        });

        [Test]
        public void TestCopyRefusedWithoutAgreement() => RunTestWithRealm((realm, storage) =>
        {
            var hashes = createOfficialLibrary(realm, storage);

            prepare(realm);

            // Some files link, then one doesn't: nothing may be copied, and the links made are removed again.
            int links = 0;
            var result = new OfficialSyncLinker(forkPath, (destination, source) => ++links <= 2 && HardLinkHelper.TryCreateHardLink(destination, source)).Link(false);

            Assert.That(result.Status, Is.EqualTo(OfficialSyncLinkStatus.CopyNotAllowed));
            Assert.That(result.Copied, Is.Zero);
            assertNoForkFiles();

            var staging = new OfficialSyncStaging(forkPath);
            Assert.That(staging.IsComplete, Is.False);
            Assert.That(staging.IsPrepared, Is.True, "still prepared: the user may agree to copying");

            // The user agreed.
            Assert.That(new OfficialSyncLinker(forkPath, noHardLinks).Link(true).Copied, Is.EqualTo(hashes.Count));
            Assert.That(staging.IsComplete, Is.True);
        });

        [Test]
        public void TestCancelled() => RunTestWithRealm((realm, storage) =>
        {
            createOfficialLibrary(realm, storage);
            string forkOwn = addOfficialFile("the fork has it already");

            prepare(realm);
            writeFile(forkFilePath(forkOwn), "the fork has it already");

            using (var cancellation = new CancellationTokenSource())
            {
                int links = 0;

                var linker = new OfficialSyncLinker(forkPath, (destination, source) =>
                {
                    if (++links == 3)
                        cancellation.Cancel();

                    return HardLinkHelper.TryCreateHardLink(destination, source);
                });

                Assert.Throws<OperationCanceledException>(() => linker.Link(false, cancellationToken: cancellation.Token));
            }

            // The links made are removed; what the fork had stays.
            Assert.That(Directory.EnumerateFiles(forkFilesPath, "*", SearchOption.AllDirectories).Select(Path.GetFileName), Is.EqualTo(new[] { forkOwn }));
            Assert.That(new OfficialSyncStaging(forkPath).IsComplete, Is.False);
        });

        [Test]
        public void TestFailureLeavesNothing() => RunTestWithRealm((realm, storage) =>
        {
            createOfficialLibrary(realm, storage);
            prepare(realm);

            int links = 0;
            var result = new OfficialSyncLinker(forkPath, (destination, source) =>
            {
                if (++links == 3)
                    throw new IOException("No space left on device");

                return HardLinkHelper.TryCreateHardLink(destination, source);
            }).Link(false);

            Assert.That(result.Status, Is.EqualTo(OfficialSyncLinkStatus.Failed));
            Assert.That(result.Error, Does.Contain("No space left"));
            assertNoForkFiles();
            Assert.That(new OfficialSyncStaging(forkPath).IsComplete, Is.False);
        });

        [Test]
        public void TestNewPreparationNeedsNewLinking() => RunTestWithRealm((realm, storage) =>
        {
            createOfficialLibrary(realm, storage);
            prepare(realm);

            Assert.That(new OfficialSyncLinker(forkPath).Link(false).Status, Is.EqualTo(OfficialSyncLinkStatus.Done));

            // Prepared again (e.g. the user started the sync again): the official library may have changed since.
            prepare(realm);

            Assert.That(new OfficialSyncStaging(forkPath).IsComplete, Is.False);
        });

        [Test]
        public void TestOfficialFolderUnchanged() => RunTestWithRealm((realm, storage) =>
        {
            createOfficialLibrary(realm, storage);
            addOfficialFile("one more");

            var before = snapshot(officialPath);

            prepare(realm);
            Assert.That(new OfficialSyncLinker(forkPath).Link(false).Status, Is.EqualTo(OfficialSyncLinkStatus.Done));

            // Copies and a cancelled run too.
            Directory.Delete(forkFilesPath, true);
            Assert.That(new OfficialSyncLinker(forkPath, noHardLinks).Link(true).Status, Is.EqualTo(OfficialSyncLinkStatus.Done));
            Assert.Throws<OperationCanceledException>(() => new OfficialSyncLinker(forkPath).Link(false, cancellationToken: new CancellationToken(true)));

            Assert.That(snapshot(officialPath), Is.EquivalentTo(before));
        });

        private static bool noHardLinks(string destination, string source) => false;

        private void prepare(RealmAccess realm)
        {
            var result = new OfficialSyncPreparer(new OfficialClientLocator(new[] { userStorage }, forkPath), realm, forkPath).Prepare();
            Assert.That(result.Status, Is.EqualTo(OfficialSyncPreparationStatus.Ready), result.Error);
        }

        private void assertNoForkFiles()
            => Assert.That(Directory.Exists(forkFilesPath) ? Directory.EnumerateFiles(forkFilesPath, "*", SearchOption.AllDirectories) : Enumerable.Empty<string>(), Is.Empty);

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
            using (var destination = File.Create(Path.Combine(officialPath, OsuGameBase.CLIENT_DATABASE_FILENAME)))
                source.CopyTo(destination);

            foreach (string hash in hashes)
                writeFile(officialFilePath(hash), hash);

            return hashes;
        }

        /// <summary>
        /// A stored file in the official folder whose name is the hash of its content (not in the official database).
        /// </summary>
        private string addOfficialFile(string content)
        {
            string hash = content.ComputeSHA2Hash();
            writeFile(officialFilePath(hash), content);
            return hash;
        }

        private static void writeFile(string path, string content)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content);
        }

        private string officialFilePath(string hash) => Path.Combine(officialFilesPath, new RealmFileHash(hash).GetStoragePath());

        private string forkFilePath(string hash) => Path.Combine(forkFilesPath, new RealmFileHash(hash).GetStoragePath());

        // Folders by path only: on Windows, their listed times can change right after their files are written.
        private static List<string> snapshot(string folder) =>
            new DirectoryInfo(folder).EnumerateFileSystemInfos("*", SearchOption.AllDirectories)
                                     .Select(i => i is FileInfo f ? $"{f.FullName} {f.Length} {f.LastWriteTimeUtc.Ticks}" : i.FullName)
                                     .ToList();

        private record RealmFileHash(string Hash) : IFileInfo;

        /// <summary>
        /// Unlike <see cref="Progress{T}"/>, reports right away on the calling thread.
        /// </summary>
        private class SynchronousProgress : IProgress<OfficialSyncLinkProgress>
        {
            private readonly Action<OfficialSyncLinkProgress> report;

            public SynchronousProgress(Action<OfficialSyncLinkProgress> report)
            {
                this.report = report;
            }

            public void Report(OfficialSyncLinkProgress value) => report(value);
        }
    }
}

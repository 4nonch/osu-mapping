// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using osu.Game.Database;
using osu.Game.IO;
using Realms;
using Realms.Schema;
using FileInfo = System.IO.FileInfo;

namespace osu.Game.Tests.Database
{
    [TestFixture]
    public class OfficialClientLocatorTest : RealmTest
    {
        private string root = null!;
        private string userStorage = null!;
        private string officialPath = null!;
        private string forkPath = null!;

        [SetUp]
        public void SetUp()
        {
            root = Path.Combine(Path.GetTempPath(), $"osu-mapping-locator-test-{Guid.NewGuid()}");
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
        public void TestNoInstallFound()
        {
            Assert.That(createLocator().Locate(), Is.Null);
        }

        [Test]
        public void TestNoInstallInAnyUserStoragePath()
        {
            string other = Path.Combine(root, "other");
            Directory.CreateDirectory(other);

            Assert.That(new OfficialClientLocator(new[] { other, userStorage }, forkPath).Locate(), Is.Null);
        }

        [Test]
        public void TestFirstUserStoragePathWithFolderIsUsed()
        {
            string other = Path.Combine(root, "other");
            Directory.CreateDirectory(other);
            createOfficialDatabase(officialPath, OfficialClientLocator.ForkSchemaVersion);

            var install = new OfficialClientLocator(new[] { other, userStorage }, forkPath).Locate();

            Assert.That(install?.DataPath, Is.EqualTo(officialPath));
        }

        [Test]
        public void TestDefaultFolder()
        {
            createOfficialDatabase(officialPath, OfficialClientLocator.ForkSchemaVersion);

            var install = createLocator().Locate();

            Assert.That(install, Is.Not.Null);
            Assert.That(install!.DefaultPath, Is.EqualTo(officialPath));
            Assert.That(install.DataPath, Is.EqualTo(officialPath));
            Assert.That(install.IsMoved, Is.False);
            Assert.That(install.HasDatabase, Is.True);
        }

        [Test]
        public void TestFolderWithoutDatabase()
        {
            Directory.CreateDirectory(officialPath);

            var install = createLocator().Locate();
            Assert.That(install?.HasDatabase, Is.False);

            var report = createLocator().Inspect(install!);
            Assert.That(report.OfficialSchemaVersion, Is.Null);
            Assert.That(report.SchemaComparison, Is.EqualTo(SchemaComparison.Unknown));
            Assert.That(report.CanSync, Is.False);
        }

        [Test]
        public void TestMovedFolder()
        {
            string movedPath = Path.Combine(root, "other drive", "osu library");
            Directory.CreateDirectory(officialPath);
            // The format the framework's IniConfigManager writes.
            File.WriteAllText(Path.Combine(officialPath, "storage.ini"), $"FullPath = {movedPath}\n");
            createOfficialDatabase(movedPath, OfficialClientLocator.ForkSchemaVersion);

            var install = createLocator().Locate();

            Assert.That(install, Is.Not.Null);
            Assert.That(install!.DefaultPath, Is.EqualTo(officialPath));
            Assert.That(install.DataPath, Is.EqualTo(movedPath));
            Assert.That(install.IsMoved, Is.True);
            Assert.That(install.HasDatabase, Is.True);
        }

        [Test]
        public void TestMovedFolderMissing()
        {
            string movedPath = Path.Combine(root, "removed drive");
            Directory.CreateDirectory(officialPath);
            File.WriteAllText(Path.Combine(officialPath, "storage.ini"), $"FullPath = {movedPath}\n");

            var install = createLocator().Locate();

            Assert.That(install?.DataPath, Is.EqualTo(movedPath));
            Assert.That(install!.DataPathExists, Is.False);
            Assert.That(install.HasDatabase, Is.False);
        }

        [Test]
        public void TestEmptyStorageIniPathUsesDefault()
        {
            createOfficialDatabase(officialPath, OfficialClientLocator.ForkSchemaVersion);
            File.WriteAllText(Path.Combine(officialPath, "storage.ini"), "FullPath = \n");

            Assert.That(createLocator().Locate()?.DataPath, Is.EqualTo(officialPath));
        }

        [TestCase(-1, SchemaComparison.OfficialOlder, true)]
        [TestCase(0, SchemaComparison.Same, true)]
        [TestCase(1, SchemaComparison.OfficialNewer, false)]
        public void TestSchemaVersion(int offset, SchemaComparison expected, bool canSync)
        {
            int version = OfficialClientLocator.ForkSchemaVersion + offset;
            createOfficialDatabase(officialPath, version);

            var report = inspect();

            Assert.That(report.OfficialSchemaVersion?.Version, Is.EqualTo((ulong)version));
            Assert.That(report.SchemaComparison, Is.EqualTo(expected));
            Assert.That(report.CanSync, Is.EqualTo(canSync));
        }

        [Test]
        public void TestUnreadableDatabase()
        {
            Directory.CreateDirectory(officialPath);
            File.WriteAllText(Path.Combine(officialPath, OsuGameBase.CLIENT_DATABASE_FILENAME), "not a realm file");

            var report = inspect();

            Assert.That(report.OfficialSchemaVersion?.Version, Is.Null);
            Assert.That(report.OfficialSchemaVersion?.Error, Is.Not.Null);
            Assert.That(report.SchemaComparison, Is.EqualTo(SchemaComparison.Unknown));
            Assert.That(report.CanSync, Is.False);
        }

        [Test]
        public void TestForkSchemaVersionMatchesRealmAccess()
        {
            // Checks both reflection reads against a database the fork's own RealmAccess creates.
            RunTestWithRealm((realm, storage) =>
            {
                realm.Run(_ => { });

                string copy = Path.Combine(root, "fork copy.realm");
                using (var source = OfficialInstall.OpenShared(storage.GetFullPath(realm.Filename)))
                using (var destination = File.Create(copy))
                    source.CopyTo(destination);

                Assert.That(OfficialClientLocator.ReadSchemaVersion(copy), Is.EqualTo((ulong)OfficialClientLocator.ForkSchemaVersion));
                Assert.That(OfficialClientLocator.ForkSchemaVersion, Is.GreaterThanOrEqualTo(53));
            });
        }

        [Test]
        public void TestSizes()
        {
            createOfficialDatabase(officialPath, OfficialClientLocator.ForkSchemaVersion);
            createOfficialFile("a/ab/abc", 100);
            createOfficialFile("d/de/def", 250);

            var report = inspect();

            Assert.That(report.DatabaseSize, Is.EqualTo(new FileInfo(Path.Combine(officialPath, OsuGameBase.CLIENT_DATABASE_FILENAME)).Length));
            Assert.That(report.DatabaseSize, Is.GreaterThan(0));
            Assert.That(report.FilesSize, Is.EqualTo(350));
            Assert.That(report.FileCount, Is.EqualTo(2));
            Assert.That(report.ForkFreeSpace, Is.GreaterThan(0));
        }

        [Test]
        public void TestHardLinksAvailable()
        {
            string linkTestA = Directory.CreateDirectory(Path.Combine(root, "link test a")).FullName;
            string linkTestB = Directory.CreateDirectory(Path.Combine(root, "link test b")).FullName;

            if (!HardLinkHelper.CheckAvailability(linkTestA, linkTestB))
                Assert.Ignore("Hard links aren't available on this platform.");

            createOfficialDatabase(officialPath, OfficialClientLocator.ForkSchemaVersion);
            string officialFile = createOfficialFile("a/ab/abc", 10);

            var report = inspect();

            Assert.That(report.HardLinksAvailable, Is.True);
            Assert.That(HardLinkHelper.GetFileLinkCount(officialFile), Is.EqualTo(1), "test link was left behind");
            Assert.That(Directory.GetFileSystemEntries(forkPath), Is.Empty, "test link was left behind");
        }

        [Test]
        public void TestHardLinksUnavailable()
        {
            createOfficialDatabase(officialPath, OfficialClientLocator.ForkSchemaVersion);
            createOfficialFile("a/ab/abc", 10);

            var report = new OfficialClientLocator(new[] { userStorage }, forkPath, (_, _) => false).Inspect(createLocator().Locate()!);

            Assert.That(report.HardLinksAvailable, Is.False);
        }

        [Test]
        public void TestHardLinksUnknownWithoutFiles()
        {
            createOfficialDatabase(officialPath, OfficialClientLocator.ForkSchemaVersion);

            Assert.That(inspect().HardLinksAvailable, Is.Null);
        }

        [Test]
        public void TestOfficialFolderUnchanged()
        {
            createOfficialDatabase(officialPath, OfficialClientLocator.ForkSchemaVersion);
            createOfficialFile("a/ab/abc", 10);
            File.WriteAllText(Path.Combine(officialPath, "storage.ini"), "FullPath = \n");

            var before = snapshot(officialPath);
            inspect();
            var after = snapshot(officialPath);

            Assert.That(after, Is.EquivalentTo(before));
        }

        private OfficialClientLocator createLocator() => new OfficialClientLocator(new[] { userStorage }, forkPath);

        private OfficialInstallReport inspect() => createLocator().Inspect(createLocator().Locate()!);

        private string createOfficialFile(string relativePath, int size)
        {
            string path = Path.Combine(officialPath, "files", relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, new byte[size]);
            return path;
        }

        private static void createOfficialDatabase(string folder, int schemaVersion)
        {
            Directory.CreateDirectory(folder);

            var schema = new RealmSchema.Builder
            {
                new ObjectSchema.Builder("Thing") { Property.Primitive("Value", RealmValueType.Int) }
            }.Build();

            var config = new RealmConfiguration(Path.Combine(folder, OsuGameBase.CLIENT_DATABASE_FILENAME))
            {
                IsDynamic = true,
                Schema = schema,
                SchemaVersion = (ulong)schemaVersion,
            };

            OfficialClientLocator.RunWithoutSynchronizationContext(() =>
            {
                using (Realm.GetInstance(config))
                {
                }

                return 0;
            });

            // Leave only the database, like a closed official client.
            foreach (string entry in Directory.GetFileSystemEntries(folder).Where(e => Path.GetFileName(e) != OsuGameBase.CLIENT_DATABASE_FILENAME))
            {
                if (Directory.Exists(entry))
                    Directory.Delete(entry, true);
                else
                    File.Delete(entry);
            }
        }

        /// <summary>
        /// Every file and folder with its size and modification time.
        /// </summary>
        private static List<string> snapshot(string folder) =>
            new DirectoryInfo(folder).EnumerateFileSystemInfos("*", SearchOption.AllDirectories)
                                     .Select(i => $"{i.FullName} {(i as FileInfo)?.Length} {i.LastWriteTimeUtc.Ticks}")
                                     .ToList();
    }
}

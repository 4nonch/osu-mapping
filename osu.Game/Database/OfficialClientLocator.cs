// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using osu.Framework.Platform;
using osu.Game.IO;
using Realms;
using FileInfo = System.IO.FileInfo;

namespace osu.Game.Database
{
    /// <summary>
    /// Finds the official osu!lazer client's data and checks whether it can be synced into this client.
    /// Read-only towards the official folder: nothing there is written, moved, or opened in place.
    /// The database is only ever read from a copy.
    /// </summary>
    public class OfficialClientLocator
    {
        /// <summary>
        /// The official client's data folder name inside the user storage folder (<c>~/.local/share</c>, <c>%AppData%</c>, …).
        /// </summary>
        public const string OFFICIAL_FOLDER_NAME = @"osu";

        private const string storage_config_filename = @"storage.ini";
        private const string storage_config_path_key = @"FullPath";

        /// <summary>
        /// The realm schema version this client uses.
        /// </summary>
        public static int ForkSchemaVersion { get; } = readForkSchemaVersion();

        private readonly IReadOnlyList<string> userStoragePaths;
        private readonly string forkDataPath;
        private readonly Func<string, string, bool> tryCreateHardLink;

        /// <param name="userStoragePaths">The folders the official client looks for its data folder in, in order (<see cref="GameHost.UserStoragePaths"/>).</param>
        /// <param name="forkDataPath">This client's data folder.</param>
        /// <param name="tryCreateHardLink">Creates a hard link (destination, source). Replaceable for tests.</param>
        public OfficialClientLocator(IEnumerable<string> userStoragePaths, string forkDataPath, Func<string, string, bool>? tryCreateHardLink = null)
        {
            this.userStoragePaths = userStoragePaths.ToArray();
            this.forkDataPath = forkDataPath;
            this.tryCreateHardLink = tryCreateHardLink ?? HardLinkHelper.TryCreateHardLink;
        }

        /// <summary>
        /// Creates a locator for the running game: the official folder is searched for the way the framework searches for this client's own.
        /// </summary>
        public static OfficialClientLocator ForGame(GameHost host, Storage forkStorage)
            => new OfficialClientLocator(host.UserStoragePaths, forkStorage.GetFullPath("."));

        /// <summary>
        /// Finds the official client's data folder, following its <c>storage.ini</c> if the user moved the library.
        /// </summary>
        /// <returns>The install, or <c>null</c> if there is no official data folder.</returns>
        public OfficialInstall? Locate()
        {
            // Like the framework's default game storage: the first user storage path that already has the folder.
            string? defaultPath = userStoragePaths.Select(p => Path.Combine(p, OFFICIAL_FOLDER_NAME)).FirstOrDefault(Directory.Exists);

            if (defaultPath == null)
                return null;

            string? customPath = readCustomStoragePath(defaultPath);

            return new OfficialInstall(defaultPath, string.IsNullOrEmpty(customPath) ? defaultPath : customPath);
        }

        /// <summary>
        /// Checks the install: database schema version (read from a copy), sizes, hard link availability and free space.
        /// Reads the whole <c>files</c> folder listing, so it may take a few seconds on large libraries.
        /// </summary>
        public OfficialInstallReport Inspect(OfficialInstall install, CancellationToken cancellationToken = default)
        {
            var report = new OfficialInstallReport(install);

            if (install.HasDatabase)
            {
                report.DatabaseSize = new FileInfo(install.DatabasePath).Length;
                report.OfficialSchemaVersion = readOfficialSchemaVersion(install);
            }

            cancellationToken.ThrowIfCancellationRequested();

            if (Directory.Exists(install.FilesPath))
            {
                foreach (var file in new DirectoryInfo(install.FilesPath).EnumerateFiles("*", SearchOption.AllDirectories))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    report.FilesSize += file.Length;
                    report.FileCount++;
                }
            }

            report.HardLinksAvailable = checkHardLinks(install);
            report.ForkFreeSpace = getFreeSpace(forkDataPath);

            return report;
        }

        /// <summary>
        /// Reads the schema version of a realm file. Only call this on a copy: realm creates lock files next to it.
        /// </summary>
        public static ulong ReadSchemaVersion(string realmCopyPath)
        {
            var config = new RealmConfiguration(realmCopyPath)
            {
                // Dynamic and read-only: no schema checks, no migration, nothing written to the file.
                IsDynamic = true,
                IsReadOnly = true,
            };

            return RunWithoutSynchronizationContext(() =>
            {
                using (var realm = Realm.GetInstance(config))
                {
                    // Realm has no public way to read the stored version (read-only dynamic realms ignore the configured one).
                    // Covered by OfficialClientLocatorTest, which fails if a Realm update changes this.
                    object handle = typeof(Realm).GetField(@"SharedRealmHandle", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(realm)!;
                    return (ulong)handle.GetType().GetMethod(@"GetSchemaVersion", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(handle, null)!;
                }
            });
        }

        /// <summary>
        /// Runs <paramref name="action"/> with no <see cref="SynchronizationContext"/>.
        /// A realm opened under one (the game's update thread, NUnit's test thread) posts callbacks to it that can run
        /// after the realm is closed and crash the process (realm-core assertion "!realm.is_in_transaction()").
        /// </summary>
        internal static T RunWithoutSynchronizationContext<T>(Func<T> action)
        {
            var previous = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(null);

            try
            {
                return action();
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(previous);
            }
        }

        private static int readForkSchemaVersion()
        {
            // Private in RealmAccess; read here so the official file stays unchanged.
            var field = typeof(RealmAccess).GetField(@"schema_version", BindingFlags.NonPublic | BindingFlags.Static)
                        ?? throw new InvalidOperationException($"{nameof(RealmAccess)}.schema_version not found.");

            return (int)field.GetRawConstantValue()!;
        }

        private static string? readCustomStoragePath(string defaultPath)
        {
            string configPath = Path.Combine(defaultPath, storage_config_filename);

            if (!File.Exists(configPath))
                return null;

            // Parsed by hand rather than with StorageConfigManager, which could write the file.
            // Same format as the framework's IniConfigManager: "key = value" per line.
            foreach (string line in readAllLinesShared(configPath))
            {
                int equals = line.IndexOf('=');

                if (equals < 0)
                    continue;

                if (line[..equals].Trim() == storage_config_path_key)
                    return line[(equals + 1)..].Trim();
            }

            return null;
        }

        private static IEnumerable<string> readAllLinesShared(string path)
        {
            using (var stream = OfficialInstall.OpenShared(path))
            using (var reader = new StreamReader(stream))
            {
                while (reader.ReadLine() is string line)
                    yield return line;
            }
        }

        private static OfficialSchemaVersion readOfficialSchemaVersion(OfficialInstall install)
        {
            string tempDirectory = Path.Combine(Path.GetTempPath(), $"osu-mapping-official-{Guid.NewGuid()}");

            try
            {
                Directory.CreateDirectory(tempDirectory);

                string copyPath = Path.Combine(tempDirectory, OsuGameBase.CLIENT_DATABASE_FILENAME);
                install.CopyDatabaseTo(copyPath);

                return new OfficialSchemaVersion(ReadSchemaVersion(copyPath), null);
            }
            catch (Exception e)
            {
                return new OfficialSchemaVersion(null, e);
            }
            finally
            {
                try
                {
                    Directory.Delete(tempDirectory, true);
                }
                catch
                {
                }
            }
        }

        private bool? checkHardLinks(OfficialInstall install)
        {
            if (!Directory.Exists(install.FilesPath))
                return null;

            // Link an existing official file into this client's folder, then remove the link.
            // Unlike HardLinkHelper.CheckAvailability, this creates nothing in the official folder.
            string? source = Directory.EnumerateFiles(install.FilesPath, "*", SearchOption.AllDirectories).FirstOrDefault();

            if (source == null)
                return null;

            string destination = Path.Combine(forkDataPath, $"_official_hard_link_test_{Guid.NewGuid()}");

            try
            {
                Directory.CreateDirectory(forkDataPath);
                return tryCreateHardLink(destination, source);
            }
            catch
            {
                return false;
            }
            finally
            {
                try
                {
                    File.Delete(destination);
                }
                catch
                {
                }
            }
        }

        private static long? getFreeSpace(string path)
        {
            try
            {
                Directory.CreateDirectory(path);
                return new DriveInfo(Path.GetFullPath(path)).AvailableFreeSpace;
            }
            catch
            {
                return null;
            }
        }
    }

    /// <summary>
    /// The official client's data folders.
    /// </summary>
    /// <param name="DefaultPath">The default data folder, which holds <c>storage.ini</c>.</param>
    /// <param name="DataPath">Where the library is: <paramref name="DefaultPath"/>, or the folder <c>storage.ini</c> points to.
    /// The settings files (<c>game.ini</c>, <c>framework.ini</c>, <c>input.json</c>) are here too: the framework reads and writes them through the
    /// game's storage, which follows <c>storage.ini</c>.</param>
    public record OfficialInstall(string DefaultPath, string DataPath)
    {
        public bool IsMoved => DataPath != DefaultPath;

        /// <summary>
        /// Whether <see cref="DataPath"/> exists. It may not, if <c>storage.ini</c> points to a removed drive.
        /// </summary>
        public bool DataPathExists => Directory.Exists(DataPath);

        public string DatabasePath => Path.Combine(DataPath, OsuGameBase.CLIENT_DATABASE_FILENAME);

        public string FilesPath => Path.Combine(DataPath, @"files");

        public bool HasDatabase => File.Exists(DatabasePath);

        /// <summary>
        /// Copies the official database to <paramref name="destinationPath"/>, overwriting it.
        /// Works while the official client is running; the copy may then be inconsistent, so check it before use.
        /// </summary>
        public void CopyDatabaseTo(string destinationPath) => CopyShared(DatabasePath, destinationPath);

        /// <summary>
        /// Copies a file of the official client to <paramref name="destinationPath"/>, overwriting it.
        /// The source is only read, without blocking the official client from using it.
        /// </summary>
        internal static void CopyShared(string sourcePath, string destinationPath)
        {
            using (var source = OpenShared(sourcePath))
            using (var destination = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None))
                source.CopyTo(destination);
        }

        /// <summary>
        /// Opens a file for reading only, without blocking other programs (the official client) from using it.
        /// </summary>
        internal static FileStream OpenShared(string path) => new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
    }

    /// <param name="Version">The official database's schema version, or <c>null</c> if it couldn't be read.</param>
    /// <param name="Error">Why it couldn't be read.</param>
    public record OfficialSchemaVersion(ulong? Version, Exception? Error);

    public enum SchemaComparison
    {
        /// <summary>
        /// No database, or its version couldn't be read.
        /// </summary>
        Unknown,

        /// <summary>
        /// The official database is older than this client's: this client migrates it on start.
        /// </summary>
        OfficialOlder,

        Same,

        /// <summary>
        /// The official database is newer than this client's: this client can't open it. Sync must refuse.
        /// </summary>
        OfficialNewer,
    }

    public class OfficialInstallReport
    {
        public OfficialInstall Install { get; }

        /// <summary>
        /// <c>null</c> if there is no database.
        /// </summary>
        public OfficialSchemaVersion? OfficialSchemaVersion { get; internal set; }

        public int ForkSchemaVersion => OfficialClientLocator.ForkSchemaVersion;

        public SchemaComparison SchemaComparison
        {
            get
            {
                if (OfficialSchemaVersion?.Version is not ulong official)
                    return SchemaComparison.Unknown;

                ulong fork = (ulong)ForkSchemaVersion;

                if (official > fork) return SchemaComparison.OfficialNewer;
                if (official < fork) return SchemaComparison.OfficialOlder;

                return SchemaComparison.Same;
            }
        }

        /// <summary>
        /// Size of <c>client.realm</c> in bytes.
        /// </summary>
        public long DatabaseSize { get; internal set; }

        /// <summary>
        /// Total size of the <c>files</c> folder in bytes.
        /// </summary>
        public long FilesSize { get; internal set; }

        public int FileCount { get; internal set; }

        /// <summary>
        /// Whether official files can be hard-linked into this client's folder.
        /// <c>null</c> if there are no official files to test with.
        /// </summary>
        public bool? HardLinksAvailable { get; internal set; }

        /// <summary>
        /// Free space on this client's drive in bytes, or <c>null</c> if unknown.
        /// </summary>
        public long? ForkFreeSpace { get; internal set; }

        /// <summary>
        /// Whether the database can be synced: it exists and isn't newer than this client's.
        /// </summary>
        public bool CanSync => SchemaComparison is SchemaComparison.Same or SchemaComparison.OfficialOlder;

        public OfficialInstallReport(OfficialInstall install)
        {
            Install = install;
        }
    }
}

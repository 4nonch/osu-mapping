// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using osu.Framework.Extensions;
using osu.Framework.Logging;
using osu.Game.IO;
using FileInfo = System.IO.FileInfo;

namespace osu.Game.Database
{
    /// <summary>
    /// Puts the official client's stored files into this client's <c>files</c> folder, after <see cref="OfficialSyncPreparer"/>
    /// and before the restart: hard links, or copies if links aren't possible and the user agreed.
    /// Files linked here aren't used by this client's current database; the new one (swapped in at the next start) uses them.
    /// Nothing in the official folder is written, moved or opened for writing: a hard link is a new name in this client's folder.
    /// Goes through the whole official <c>files</c> folder: run it off the update thread.
    /// </summary>
    public class OfficialSyncLinker
    {
        private const string files_folder = @"files";
        private const string copy_temp_filename = @"copying.tmp";

        /// <summary>
        /// Report progress at most once per this many files.
        /// </summary>
        private const int progress_interval = 64;

        /// <summary>
        /// Names of stored files: SHA-256 hashes (<see cref="RealmFileStore"/>). Nothing else is linked.
        /// </summary>
        private static readonly Regex stored_file_name = new Regex(@"^[0-9a-f]{64}$", RegexOptions.Compiled);

        private readonly string forkFilesPath;
        private readonly Func<string, string, bool> tryCreateHardLink;

        public OfficialSyncStaging Staging { get; }

        /// <param name="forkDataPath">This client's data folder, with a prepared staging folder in it.</param>
        /// <param name="tryCreateHardLink">Creates a hard link (destination, source). Replaceable for tests.</param>
        public OfficialSyncLinker(string forkDataPath, Func<string, string, bool>? tryCreateHardLink = null)
        {
            forkFilesPath = Path.Combine(forkDataPath, files_folder);
            this.tryCreateHardLink = tryCreateHardLink ?? HardLinkHelper.TryCreateHardLink;
            Staging = new OfficialSyncStaging(forkDataPath);
        }

        /// <summary>
        /// Links every stored file of the official <c>files</c> folder (the one the prepared database was copied from) into this
        /// client's <c>files</c> folder, at the same path. Files already there with the same content are skipped.
        /// On success the staging folder is complete and the sync is applied at the next start.
        /// On any other result, cancellation or error, the files this call added are removed again and the sync isn't applied
        /// (a prepared staging folder stays: calling this again is fine).
        /// </summary>
        /// <param name="allowCopy">
        /// Whether to copy files that can't be linked (another drive). Pass <c>true</c> only after the user agreed to the size
        /// (<see cref="OfficialInstallReport.FilesSize"/>); otherwise the first file that can't be linked stops it with
        /// <see cref="OfficialSyncLinkStatus.CopyNotAllowed"/>.
        /// </param>
        /// <param name="progress">Receives progress now and then, on the calling thread.</param>
        /// <param name="cancellationToken">Stops it; throws <see cref="OperationCanceledException"/>.</param>
        public OfficialSyncLinkResult Link(bool allowCopy, IProgress<OfficialSyncLinkProgress>? progress = null, CancellationToken cancellationToken = default)
        {
            if (!Staging.IsPrepared)
                return new OfficialSyncLinkResult(OfficialSyncLinkStatus.NotPrepared);

            // A new run: the sync isn't complete until this one finishes.
            File.Delete(Staging.FilesLinkedPath);

            var manifest = Staging.LoadManifest();

            if (manifest == null)
                return new OfficialSyncLinkResult(OfficialSyncLinkStatus.NotPrepared);

            string officialFilesPath = Path.Combine(manifest.OfficialDataPath, files_folder);

            var run = new LinkRun(this, allowCopy, progress, cancellationToken);
            bool succeeded = false;

            try
            {
                var result = run.Execute(officialFilesPath, manifest.ReferencedFileCount);
                succeeded = result.Status == OfficialSyncLinkStatus.Done;

                if (succeeded)
                    Staging.SaveFilesLinked(new OfficialSyncFilesLinked(result.Linked, result.Copied, result.Skipped, DateTimeOffset.Now));

                Logger.Log($"Official sync files: {result.Status}, {result.Linked} linked, {result.Copied} copied, {result.Skipped} already there"
                           + (result.Error != null ? $" ({result.Error})" : string.Empty), LoggingTarget.Database);

                return result;
            }
            catch (OperationCanceledException)
            {
                Logger.Log("Linking the official files was cancelled.", LoggingTarget.Database);
                throw;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                var result = run.Result(OfficialSyncLinkStatus.Failed, e.Message);
                Logger.Log($"Linking the official files failed: {e.Message}", LoggingTarget.Database);
                return result;
            }
            finally
            {
                deleteCopyTemp();

                if (!succeeded)
                    run.RemoveAdded();
            }
        }

        private string copyTempPath => Path.Combine(Staging.Path, copy_temp_filename);

        private void deleteCopyTemp()
        {
            try
            {
                File.Delete(copyTempPath);
            }
            catch
            {
            }
        }

        /// <summary>
        /// Same layout as <c>ModelExtensions.GetStoragePath</c>.
        /// </summary>
        private static string getStoragePath(string hash) => Path.Combine(hash.Remove(1), hash.Remove(2), hash);

        /// <summary>
        /// Whether two paths are very likely the same stored file: a hard link (one file, so the same size and modification time),
        /// or an earlier copy (copied with the source's modification time). Saves hashing gigabytes on every sync.
        /// </summary>
        private static bool looksSame(FileInfo a, FileInfo b) => a.Length == b.Length && a.LastWriteTimeUtc == b.LastWriteTimeUtc;

        private static bool hasHash(string path, string hash)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                return stream.ComputeSHA2Hash() == hash;
        }

        private class LinkRun
        {
            private readonly OfficialSyncLinker linker;
            private readonly bool allowCopy;
            private readonly IProgress<OfficialSyncLinkProgress>? progress;
            private readonly CancellationToken cancellationToken;

            /// <summary>
            /// Files this run put where there was none, removed again if it doesn't finish.
            /// </summary>
            private readonly List<string> added = new List<string>();

            private int linked;
            private int copied;
            private int skipped;

            public LinkRun(OfficialSyncLinker linker, bool allowCopy, IProgress<OfficialSyncLinkProgress>? progress, CancellationToken cancellationToken)
            {
                this.linker = linker;
                this.allowCopy = allowCopy;
                this.progress = progress;
                this.cancellationToken = cancellationToken;
            }

            public OfficialSyncLinkResult Result(OfficialSyncLinkStatus status, string? error = null)
                => new OfficialSyncLinkResult(status, linked, copied, skipped, error);

            public OfficialSyncLinkResult Execute(string officialFilesPath, int referencedFileCount)
            {
                if (!Directory.Exists(officialFilesPath))
                {
                    return referencedFileCount == 0
                        ? Result(OfficialSyncLinkStatus.Done)
                        : Result(OfficialSyncLinkStatus.Failed, $"The official files folder {officialFilesPath} is gone.");
                }

                var sources = new DirectoryInfo(officialFilesPath)
                              .EnumerateFiles("*", SearchOption.AllDirectories)
                              .Where(f => stored_file_name.IsMatch(f.Name))
                              .ToList();

                long totalBytes = sources.Sum(f => f.Length);
                long doneBytes = 0;

                progress?.Report(new OfficialSyncLinkProgress(0, sources.Count, 0, totalBytes));

                for (int i = 0; i < sources.Count; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    var source = sources[i];

                    if (!place(source))
                        return Result(OfficialSyncLinkStatus.CopyNotAllowed, $"{source.FullName} can't be hard-linked into {linker.forkFilesPath}.");

                    doneBytes += source.Length;

                    if ((i + 1) % progress_interval == 0 || i + 1 == sources.Count)
                        progress?.Report(new OfficialSyncLinkProgress(i + 1, sources.Count, doneBytes, totalBytes));
                }

                return Result(OfficialSyncLinkStatus.Done);
            }

            /// <summary>
            /// Puts one official file into this client's folder.
            /// </summary>
            /// <returns><c>false</c> if it needs copying and copying isn't allowed.</returns>
            private bool place(FileInfo source)
            {
                string hash = source.Name;
                string destination = Path.Combine(linker.forkFilesPath, getStoragePath(hash));

                if (isAlreadyThere(source, destination))
                {
                    skipped++;
                    return true;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);

                if (linker.tryCreateHardLink(destination, source.FullName))
                {
                    added.Add(destination);
                    linked++;
                    return true;
                }

                // This client may have stored the same file meanwhile.
                if (isAlreadyThere(source, destination))
                {
                    skipped++;
                    return true;
                }

                if (!allowCopy)
                    return false;

                copy(source, destination);
                added.Add(destination);
                copied++;
                return true;
            }

            /// <summary>
            /// Whether this client already has the file with the same content. A file with the hash's name but other content
            /// (damaged; this client's own) is deleted, so it gets replaced.
            /// </summary>
            private bool isAlreadyThere(FileInfo source, string destination)
            {
                var existing = new FileInfo(destination);

                if (!existing.Exists)
                    return false;

                if (looksSame(source, existing) || hasHash(destination, source.Name))
                    return true;

                Logger.Log($"Replacing {source.Name} in this client's files: its content doesn't match its name.", LoggingTarget.Database);
                File.Delete(destination);
                return false;
            }

            /// <summary>
            /// Copies through a temporary file in the staging folder (same drive as <paramref name="destination"/>), so a stored
            /// file is never seen half-written. The copy gets the source's modification time (see <see cref="looksSame"/>).
            /// </summary>
            private void copy(FileInfo source, string destination)
            {
                string temp = linker.copyTempPath;

                File.Copy(source.FullName, temp, true);
                File.SetLastWriteTimeUtc(temp, source.LastWriteTimeUtc);
                File.Move(temp, destination);
            }

            public void RemoveAdded()
            {
                foreach (string path in added)
                {
                    try
                    {
                        File.Delete(path);
                    }
                    catch (Exception e)
                    {
                        Logger.Log($"Couldn't remove {path}: {e.Message}", LoggingTarget.Database);
                    }
                }

                added.Clear();
            }
        }
    }

    public enum OfficialSyncLinkStatus
    {
        /// <summary>
        /// Every official file is in this client's folder; the staging folder is complete. Restart to apply
        /// (<see cref="OfficialSyncApplier.RequestRestart"/>).
        /// </summary>
        Done,

        /// <summary>
        /// There's no prepared staging folder: run <see cref="OfficialSyncPreparer"/> first.
        /// </summary>
        NotPrepared,

        /// <summary>
        /// Hard links aren't possible (the official library is on another drive) and copying wasn't allowed.
        /// Ask the user (show the size and free space), then link again with copying allowed, or cancel.
        /// </summary>
        CopyNotAllowed,

        /// <summary>
        /// A file couldn't be read or written (e.g. the drive is full). <see cref="OfficialSyncLinkResult.Error"/> says which, for the log.
        /// </summary>
        Failed,
    }

    /// <param name="Status">The outcome.</param>
    /// <param name="Linked">How many files were hard-linked.</param>
    /// <param name="Copied">How many files were copied.</param>
    /// <param name="Skipped">How many files this client already had.</param>
    /// <param name="Error">What went wrong, for the log.</param>
    public record OfficialSyncLinkResult(OfficialSyncLinkStatus Status, int Linked = 0, int Copied = 0, int Skipped = 0, string? Error = null);

    /// <param name="Files">Files done so far.</param>
    /// <param name="TotalFiles">Files in the official <c>files</c> folder.</param>
    /// <param name="Bytes">Size of the files done so far.</param>
    /// <param name="TotalBytes">Size of all of them.</param>
    public record OfficialSyncLinkProgress(int Files, int TotalFiles, long Bytes, long TotalBytes)
    {
        public float Fraction => TotalFiles == 0 ? 1 : (float)Files / TotalFiles;
    }
}

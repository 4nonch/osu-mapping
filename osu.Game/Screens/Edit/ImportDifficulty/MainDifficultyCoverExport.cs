// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using osu.Framework.Platform;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.Extensions;
using osu.Game.IO;
using osu.Game.IO.Archives;
using osu.Game.Models;
using osu.Game.Utils;
using SharpCompress.Common;
using SharpCompress.Writers;
using SharpCompress.Writers.Zip;

namespace osu.Game.Screens.Edit.ImportDifficulty
{
    /// <summary>
    /// Makes a difficulty of a published set its cover, which the website and song select take from the difficulty with the lowest beatmap ID.
    /// Reordering can't change that, so instead an .osz for the official client is built in which the lowest beatmap ID holds the chosen difficulty.
    /// </summary>
    /// <remarks>
    /// <para>
    /// On import of a changed set, the official client looks beatmap IDs up online by checksum, then by filename,
    /// and the server rejects a .osu file whose filename belongs to another beatmap ID. So the .osz contains:
    /// </para>
    /// <list type="bullet">
    /// <item>every file of the set, byte for byte (so unchanged difficulties keep their checksums), in the set's order, except:</item>
    /// <item>the file of the lowest-ID difficulty, which keeps its filename but holds the chosen difficulty's content, with only the difficulty name and beatmap ID changed to the lowest-ID difficulty's;</item>
    /// <item>the chosen difficulty's own file, which is left out (once submitted, its beatmap ID, if any, is deleted);</item>
    /// <item>and a new file, a copy of the lowest-ID difficulty named "&lt;name&gt; (new)" without a beatmap ID, which the submission creates as a new difficulty.</item>
    /// </list>
    /// <para>
    /// The .osz is built from the stored files rather than with <see cref="LegacyBeatmapExporter"/>, which re-encodes the .osu files. Nothing in the database changes.
    /// </para>
    /// </remarks>
    public class MainDifficultyCoverExport
    {
        public const string NEW_DIFFICULTY_SUFFIX = @" (new)";

        private const string extension = @".osz";

        private static readonly byte[] utf8_bom = { 0xEF, 0xBB, 0xBF };

        private static readonly Encoding strict_utf8 = new UTF8Encoding(false, true);

        /// <summary>
        /// The difficulty which becomes the cover.
        /// </summary>
        public BeatmapInfo Chosen { get; }

        /// <summary>
        /// The difficulty with the set's lowest beatmap ID, whose ID the chosen difficulty takes over.
        /// </summary>
        public BeatmapInfo Lowest { get; }

        /// <summary>
        /// The name of the copy of <see cref="Lowest"/>.
        /// </summary>
        public string NewDifficultyName { get; }

        /// <summary>
        /// The filename of the copy of <see cref="Lowest"/>.
        /// </summary>
        public string NewFilename { get; }

        /// <summary>
        /// Where <see cref="Export"/> writes the .osz.
        /// </summary>
        public Storage ExportStorage { get; }

        private readonly BeatmapSetInfo set;
        private readonly Storage files;
        private readonly string lowestFilename;
        private readonly string chosenFilename;
        private readonly byte[] lowestContent;
        private readonly byte[] newDifficultyContent;

        private MainDifficultyCoverExport(Storage storage, BeatmapSetInfo set, BeatmapInfo chosen, BeatmapInfo lowest, string newDifficultyName, string newFilename,
                                          byte[] lowestContent, byte[] newDifficultyContent)
        {
            this.set = set;
            Chosen = chosen;
            Lowest = lowest;
            NewDifficultyName = newDifficultyName;
            NewFilename = newFilename;
            this.lowestContent = lowestContent;
            this.newDifficultyContent = newDifficultyContent;

            lowestFilename = lowest.File!.Filename;
            chosenFilename = chosen.File!.Filename;
            files = storage.GetStorageForDirectory(@"files");
            ExportStorage = (storage as OsuStorage)?.GetExportStorage() ?? storage.GetStorageForDirectory(@"exports");
        }

        /// <summary>
        /// Check whether the difficulty with ID <paramref name="chosenID"/> can become the cover of its published set, and prepare the .osz if so.
        /// </summary>
        /// <param name="realm">The database, which is only read.</param>
        /// <param name="storage">The game's storage, containing the set's files and the exports.</param>
        /// <param name="chosenID">The ID of the difficulty to become the cover.</param>
        /// <param name="refusal">Why the difficulty can't become the cover, if it can't.</param>
        /// <returns>The prepared export, or <c>null</c> if the difficulty can't become the cover.</returns>
        public static MainDifficultyCoverExport? Prepare(RealmAccess realm, Storage storage, Guid chosenID, out string? refusal)
        {
            // detaching the difficulty rather than the set includes the set's files.
            var chosen = realm.Run(r => r.Find<BeatmapInfo>(chosenID)?.Detach());

            if (chosen?.BeatmapSet == null)
            {
                refusal = "The difficulty could not be found. Save it first.";
                return null;
            }

            var set = chosen.BeatmapSet;

            if (!MainDifficulty.IsPublished(set))
            {
                refusal = "The set hasn't been uploaded yet, so the main difficulty can simply be moved to the front of the set.";
                return null;
            }

            var duplicateID = set.Beatmaps.Where(b => b.OnlineID > 0).GroupBy(b => b.OnlineID).FirstOrDefault(g => g.Count() > 1);

            if (duplicateID != null)
            {
                refusal = $"{string.Join(" and ", duplicateID.Select(b => $"\"{b.DifficultyName}\""))} have the same beatmap ID ({duplicateID.Key}). "
                          + "This client's copy of the set is out of sync with the upload: synchronize with the official client first.";
                return null;
            }

            var lowest = MainDifficulty.GetLowestOnlineID(set)!;

            if (lowest.ID == chosen.ID)
            {
                refusal = $"\"{chosen.DifficultyName}\" already has the lowest beatmap ID, so it already is the set's cover.";
                return null;
            }

            foreach (var beatmap in set.Beatmaps.Where(b => b.OnlineID > 0))
            {
                string expectedFilename = CreateFilename(beatmap.Metadata, beatmap.DifficultyName);

                if (!string.Equals(beatmap.File?.Filename, expectedFilename, StringComparison.OrdinalIgnoreCase))
                {
                    refusal = $"The file of \"{beatmap.DifficultyName}\" ({beatmap.OnlineID}) is \"{beatmap.File?.Filename}\" rather than \"{expectedFilename}\", "
                              + "so this client's copy of the set is out of sync with the upload. Synchronize with the official client first.";
                    return null;
                }
            }

            if (chosen.File == null)
            {
                refusal = $"\"{chosen.DifficultyName}\" has no saved file. Save it first.";
                return null;
            }

            string background = chosen.Metadata.BackgroundFile;

            if (string.IsNullOrEmpty(background) || !set.Files.Any(f => string.Equals(f.Filename, background, StringComparison.OrdinalIgnoreCase)))
            {
                refusal = string.IsNullOrEmpty(background)
                    ? $"\"{chosen.DifficultyName}\" has no background, so it would not show as the cover."
                    : $"The background of \"{chosen.DifficultyName}\" (\"{background}\") is missing from the set, so it would not show as the cover.";
                return null;
            }

            string newDifficultyName = lowest.DifficultyName + NEW_DIFFICULTY_SUFFIX;

            if (set.Beatmaps.Any(b => string.Equals(b.DifficultyName, newDifficultyName, StringComparison.OrdinalIgnoreCase)))
            {
                refusal = $"The set already has a difficulty named \"{newDifficultyName}\", the name the copy of \"{lowest.DifficultyName}\" would get. Rename or delete it first.";
                return null;
            }

            string newFilename = createNewFilename(lowest, newDifficultyName);

            if (set.Files.Any(f => string.Equals(f.Filename, newFilename, StringComparison.OrdinalIgnoreCase)))
            {
                refusal = $"The set already has a file named \"{newFilename}\", the file the copy of \"{lowest.DifficultyName}\" would get. Delete it first.";
                return null;
            }

            var fileStorage = storage.GetStorageForDirectory(@"files");

            if (set.Files.FirstOrDefault(f => !fileStorage.Exists(f.File.GetStoragePath())) is RealmNamedFileUsage missing)
            {
                refusal = $"The file \"{missing.Filename}\" of the set is missing from this client's storage.";
                return null;
            }

            byte[] lowestContent, newDifficultyContent;

            try
            {
                var chosenText = OsuText.Read(fileStorage, chosen.File);
                var lowestText = OsuText.Read(fileStorage, lowest.File!);

                // the chosen difficulty's content, under the lowest difficulty's name and ID.
                lowestContent = chosenText.WithMetadata(@"Version", lowest.DifficultyName)
                                          .WithMetadata(@"BeatmapID", lowest.OnlineID.ToString(CultureInfo.InvariantCulture))
                                          .GetBytes();

                // the copy of the lowest difficulty, which the submission creates as a new difficulty.
                newDifficultyContent = lowestText.WithMetadata(@"Version", newDifficultyName)
                                                 .WithMetadata(@"BeatmapID", null)
                                                 .GetBytes();
            }
            catch (InvalidDataException e)
            {
                refusal = e.Message;
                return null;
            }

            refusal = null;
            return new MainDifficultyCoverExport(storage, set, chosen, lowest, newDifficultyName, newFilename, lowestContent, newDifficultyContent);
        }

        /// <summary>
        /// The filename lazer gives the .osu file of a difficulty named <paramref name="difficultyName"/> with metadata <paramref name="metadata"/>.
        /// </summary>
        /// <remarks>
        /// Mirrors <c>createBeatmapFilenameFromMetadata</c> in <see cref="BeatmapManager"/>.
        /// </remarks>
        public static string CreateFilename(BeatmapMetadata metadata, string difficultyName)
            => $"{metadata.Artist} - {metadata.Title} ({metadata.Author.Username}) [{difficultyName}].osu".GetValidFilename();

        /// <summary>
        /// Write the .osz to <see cref="ExportStorage"/>, as "&lt;set&gt; (cover).osz" or a variant of it if that exists.
        /// </summary>
        /// <returns>The filename of the .osz in <see cref="ExportStorage"/>.</returns>
        public string Export()
        {
            string name = $"{set.GetDisplayString()} (cover)".GetValidFilename();

            if (name.Length > LegacyExporter<BeatmapSetInfo>.MAX_FILENAME_LENGTH - extension.Length)
                name = name.Remove(LegacyExporter<BeatmapSetInfo>.MAX_FILENAME_LENGTH - extension.Length);

            var existing = ExportStorage.GetFiles(string.Empty, $"{name}*{extension}").Concat(ExportStorage.GetDirectories(string.Empty));
            string filename = NamingUtils.GetNextBestFilename(existing, name + extension);

            try
            {
                using (var stream = ExportStorage.CreateFileSafely(filename))
                    WriteTo(stream);
            }
            catch
            {
                ExportStorage.Delete(filename);
                throw;
            }

            return filename;
        }

        /// <summary>
        /// Write the .osz to <paramref name="output"/>.
        /// </summary>
        public void WriteTo(Stream output)
        {
            // as the official client's exports.
            var options = new ZipWriterOptions(CompressionType.Deflate) { ArchiveEncoding = ZipArchiveReader.DEFAULT_ENCODING };
            var written = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            using (var writer = new ZipWriter(output, options))
            {
                foreach (var file in set.Files)
                {
                    if (file.Filename == chosenFilename)
                        continue;

                    if (!written.Add(file.Filename))
                        throw new InvalidOperationException($"The set has more than one file named \"{file.Filename}\".");

                    if (file.Filename == lowestFilename)
                    {
                        using (var content = new MemoryStream(lowestContent))
                            writer.Write(file.Filename, content);

                        continue;
                    }

                    using (var content = files.GetStream(file.File.GetStoragePath()) ?? throw new FileNotFoundException($"The file \"{file.Filename}\" is missing from storage."))
                        writer.Write(file.Filename, content);
                }

                using (var content = new MemoryStream(newDifficultyContent))
                    writer.Write(NewFilename, content);
            }
        }

        /// <summary>
        /// The lowest difficulty's filename, with its difficulty name replaced by <paramref name="newDifficultyName"/>.
        /// </summary>
        private static string createNewFilename(BeatmapInfo lowest, string newDifficultyName)
        {
            string filename = lowest.File!.Filename;
            string suffix = $"[{lowest.DifficultyName}].osu";

            if (filename.EndsWith(suffix, StringComparison.Ordinal))
                return filename[..^suffix.Length] + $"[{newDifficultyName}].osu";

            // characters which aren't valid in filenames were left out of the stored filename.
            return CreateFilename(lowest.Metadata, newDifficultyName);
        }

        /// <summary>
        /// The text of a .osu file, edited without re-encoding it: line endings, the byte order mark and everything else is kept as it is.
        /// </summary>
        internal readonly struct OsuText
        {
            private readonly bool hasBom;
            private readonly string text;

            private OsuText(bool hasBom, string text)
            {
                this.hasBom = hasBom;
                this.text = text;
            }

            public static OsuText Read(Storage files, RealmNamedFileUsage file)
            {
                byte[] bytes;

                using (var stream = files.GetStream(file.File.GetStoragePath()) ?? throw new InvalidDataException($"The file \"{file.Filename}\" is missing from this client's storage."))
                using (var memory = new MemoryStream())
                {
                    stream.CopyTo(memory);
                    bytes = memory.ToArray();
                }

                return Parse(bytes, file.Filename);
            }

            public static OsuText Parse(byte[] bytes, string filename)
            {
                bool hasBom = bytes.AsSpan().StartsWith(utf8_bom);

                try
                {
                    return new OsuText(hasBom, strict_utf8.GetString(bytes, hasBom ? utf8_bom.Length : 0, bytes.Length - (hasBom ? utf8_bom.Length : 0)));
                }
                catch (DecoderFallbackException)
                {
                    throw new InvalidDataException($"\"{filename}\" is not UTF-8 text. Save the difficulty in the official client first.");
                }
            }

            public byte[] GetBytes()
            {
                byte[] content = strict_utf8.GetBytes(text);
                return hasBom ? utf8_bom.Concat(content).ToArray() : content;
            }

            public override string ToString() => text;

            /// <summary>
            /// Set the first <paramref name="key"/> of the [Metadata] section to <paramref name="value"/>, or with a <c>null</c> <paramref name="value"/>, remove its line.
            /// The spacing after the colon and the line ending are kept. A missing key is added after the last line of the section.
            /// </summary>
            public OsuText WithMetadata(string key, string? value)
            {
                var lines = splitLines(text);
                string? section = null;
                int lastMetadataLine = -1;

                for (int i = 0; i < lines.Count; i++)
                {
                    var (content, ending) = lines[i];
                    string trimmed = content.Trim();

                    if (trimmed.StartsWith('[') && trimmed.EndsWith(']'))
                    {
                        section = trimmed;
                        continue;
                    }

                    if (section != @"[Metadata]" || trimmed.Length == 0)
                        continue;

                    lastMetadataLine = i;

                    int colon = trimmed.IndexOf(':');

                    if (colon < 0 || trimmed[..colon].Trim() != key)
                        continue;

                    if (value == null)
                    {
                        lines.RemoveAt(i);
                        return new OsuText(hasBom, joinLines(lines));
                    }

                    string afterColon = content[(content.IndexOf(':') + 1)..];
                    string spacing = afterColon[..(afterColon.Length - afterColon.TrimStart(' ', '\t').Length)];

                    lines[i] = ($"{key}:{spacing}{value}", ending);
                    return new OsuText(hasBom, joinLines(lines));
                }

                if (value == null)
                    return this;

                if (lastMetadataLine < 0)
                    throw new InvalidDataException("The difficulty's file has no [Metadata] section.");

                if (key == @"Version")
                    throw new InvalidDataException("The difficulty's file has no Version in its [Metadata] section.");

                var (lastContent, lastEnding) = lines[lastMetadataLine];
                string newEnding = lastEnding.Length > 0 ? lastEnding : lines.Select(l => l.Ending).FirstOrDefault(e => e.Length > 0) ?? "\r\n";

                lines[lastMetadataLine] = (lastContent, newEnding);
                lines.Insert(lastMetadataLine + 1, ($"{key}:{value}", lastEnding));
                return new OsuText(hasBom, joinLines(lines));
            }

            private static List<(string Content, string Ending)> splitLines(string text)
            {
                var lines = new List<(string, string)>();
                int start = 0;

                while (start < text.Length)
                {
                    int end = text.IndexOfAny(new[] { '\r', '\n' }, start);

                    if (end < 0)
                    {
                        lines.Add((text[start..], string.Empty));
                        break;
                    }

                    int endingLength = text[end] == '\r' && end + 1 < text.Length && text[end + 1] == '\n' ? 2 : 1;
                    lines.Add((text[start..end], text.Substring(end, endingLength)));
                    start = end + endingLength;
                }

                return lines;
            }

            private static string joinLines(IEnumerable<(string Content, string Ending)> lines)
                => string.Concat(lines.Select(l => l.Content + l.Ending));
        }
    }
}

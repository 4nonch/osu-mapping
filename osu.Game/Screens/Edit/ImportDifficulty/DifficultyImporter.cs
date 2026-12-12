// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using osu.Game.Audio;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Formats;
using osu.Game.Beatmaps.Legacy;
using osu.Game.Database;
using osu.Game.Extensions;
using osu.Game.Models;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Legacy;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Storyboards;
using osu.Game.Utils;
using static osu.Game.Screens.Edit.ImportDifficulty.BeatmapFileReferences;

namespace osu.Game.Screens.Edit.ImportDifficulty
{
    /// <summary>
    /// Copies a difficulty from another beatmap set into a target beatmap set, along with every file it references.
    /// </summary>
    /// <remarks>
    /// The source beatmap set is never modified, and existing difficulties of the target set must keep resolving to the same files:
    /// clashing filename-referenced files (keysounds, audio, background, video, storyboard samples) reuse an identical file of the target set or are renamed,
    /// and clashing convention-named beatmap hitsounds (e.g. <c>soft-hitnormal2.wav</c>) are moved to a free custom sample index.
    /// </remarks>
    public static class DifficultyImporter
    {
        /// <summary>
        /// Convention-named beatmap hitsound files carrying a custom sample index (e.g. "soft-hitnormal2.wav").
        /// </summary>
        private static readonly Regex indexed_sample_name = new Regex(@"^(?:taiko-)?[a-z]+-[a-z]+(?<index>\d+)(?:\.[a-z0-9]+)?$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>
        /// Import <paramref name="sourceBeatmapInfo"/> (from another beatmap set) into the detached <paramref name="targetSet"/>, which is updated to contain the new difficulty and files.
        /// Must be called from the update thread.
        /// </summary>
        public static DifficultyImportResult Import(BeatmapManager beatmaps, RealmAccess realm, BeatmapSetInfo targetSet, BeatmapInfo sourceBeatmapInfo)
        {
            if (sourceBeatmapInfo.BeatmapSet == null || sourceBeatmapInfo.BeatmapSet.ID == targetSet.ID)
                throw new ArgumentException("The source difficulty must belong to a different beatmap set.", nameof(sourceBeatmapInfo));

            var sourceWorking = beatmaps.GetWorkingBeatmap(sourceBeatmapInfo, true);

            try
            {
                return new ImportOperation(beatmaps, realm, targetSet, sourceWorking).Run();
            }
            finally
            {
                // node sample lists of the source's cached beatmap may be shared with (and modified through) the converted copy.
                ((IWorkingBeatmapCache)beatmaps).Invalidate(sourceWorking.BeatmapInfo);
            }
        }

        private static IEnumerable<int> getUsedSampleIndices(IBeatmap beatmap)
        {
            var indices = EnumerateRecursively(beatmap.HitObjects).SelectMany(GetAllSamples).Select(GetSampleIndex);

            if (beatmap.ControlPointInfo is LegacyControlPointInfo legacyControlPoints)
                indices = indices.Concat(legacyControlPoints.SamplePoints.OfType<LegacyBeatmapDecoder.LegacySampleControlPoint>().Select(p => p.CustomSampleBank));

            return indices;
        }

        private class ImportOperation
        {
            private readonly BeatmapManager beatmaps;
            private readonly RealmAccess realm;
            private readonly BeatmapSetInfo targetSet;
            private readonly WorkingBeatmap sourceWorking;
            private readonly BeatmapSetInfo sourceSet;

            private readonly DifficultyImportResult result = new DifficultyImportResult();

            /// <summary>
            /// Files of the source set, keyed by normalised filename.
            /// </summary>
            private readonly Dictionary<string, RealmNamedFileUsage> sourceFiles = new Dictionary<string, RealmNamedFileUsage>();

            /// <summary>
            /// Files of the target set, including files planned to be copied, keyed by normalised filename.
            /// </summary>
            private readonly Dictionary<string, (string Filename, string Hash)> targetFiles = new Dictionary<string, (string, string)>();

            private readonly List<(RealmNamedFileUsage Source, string TargetFilename)> plannedCopies = new List<(RealmNamedFileUsage, string)>();

            /// <summary>
            /// Target filename of each source file which was already placed, keyed by normalised source filename.
            /// </summary>
            private readonly Dictionary<string, string> placedFiles = new Dictionary<string, string>();

            private readonly string sampleLookupPrefix;

            public ImportOperation(BeatmapManager beatmaps, RealmAccess realm, BeatmapSetInfo targetSet, WorkingBeatmap sourceWorking)
            {
                this.beatmaps = beatmaps;
                this.realm = realm;
                this.targetSet = targetSet;
                this.sourceWorking = sourceWorking;

                sourceSet = sourceWorking.BeatmapSetInfo;

                foreach (var file in sourceSet.Files)
                    sourceFiles[Normalise(file.Filename)] = file;

                foreach (var file in targetSet.Files)
                    targetFiles[Normalise(file.Filename)] = (file.Filename, file.File.Hash);

                sampleLookupPrefix = GetSampleLookupPrefix(sourceWorking.BeatmapInfo.Ruleset);
            }

            public DifficultyImportResult Run()
            {
                var sourceInfo = sourceWorking.BeatmapInfo;

                // the conversion deep-clones control points, so remapping them below can't affect the source.
                IBeatmap beatmap = sourceWorking.GetPlayableBeatmap(sourceInfo.Ruleset).Clone();
                var storyboard = decodeOwnStoryboard();
                var newInfo = createBeatmapInfo(sourceInfo);

                result.SourceDifficultyName = sourceInfo.DifficultyName;
                result.DifficultyName = newInfo.DifficultyName;
                result.SourceHasStoryboardFile = sourceSet.Files.Any(f => f.Filename.EndsWith(@".osb", StringComparison.OrdinalIgnoreCase));

                if (targetSet.Files.Any(f => f.Filename.EndsWith(@".osb", StringComparison.OrdinalIgnoreCase)))
                    result.Warnings.Add("The target beatmap set has a storyboard file (.osb), which will also be shown on the imported difficulty.");

                if (!string.IsNullOrEmpty(newInfo.Metadata.AudioFile))
                    newInfo.Metadata.AudioFile = placeResourceFile(newInfo.Metadata.AudioFile, "audio track");

                if (!string.IsNullOrEmpty(newInfo.Metadata.BackgroundFile))
                    newInfo.Metadata.BackgroundFile = placeResourceFile(newInfo.Metadata.BackgroundFile, "background");

                importStoryboardFiles(storyboard);
                importConventionSamples(beatmap);
                importFileSamples(beatmap);

                var originalFiles = targetSet.Files.ToList();

                try
                {
                    // a single transaction, so that a failure leaves the target set untouched.
                    realm.Realm.Write(r =>
                    {
                        var liveSet = r.Find<BeatmapSetInfo>(targetSet.ID)!;

                        foreach (var (source, targetFilename) in plannedCopies)
                        {
                            using (var stream = sourceWorking.GetStream(source.File.GetStoragePath()))
                            {
                                if (stream == null)
                                {
                                    result.Warnings.Add($"Could not read \"{source.Filename}\" from the source beatmap; it was not copied.");
                                    continue;
                                }

                                beatmaps.AddFile(liveSet, stream, targetFilename, r);
                            }

                            if (string.Equals(source.Filename, targetFilename, StringComparison.OrdinalIgnoreCase))
                                result.CopiedFiles.Add(targetFilename);
                            else
                                result.RenamedFiles.Add((source.Filename, targetFilename));
                        }

                        targetSet.Files.Clear();
                        targetSet.Files.AddRange(liveSet.Files.Detach());

                        // see `BeatmapManager.addDifficultyToSet()`.
                        targetSet.Beatmaps.Add(newInfo);
                        newInfo.BeatmapSet = targetSet;
                        beatmap.BeatmapInfo = newInfo;
                        storyboard.BeatmapInfo = newInfo;

                        beatmaps.Save(newInfo, beatmap, sourceWorking.Skin, storyboard);

                        // if the copy encodes identically to the source, saving moved the source's local scores to it. give them back.
                        if (newInfo.Hash == sourceInfo.Hash)
                            r.Find<BeatmapInfo>(sourceInfo.ID)?.UpdateLocalScores(r);
                    });
                }
                catch
                {
                    targetSet.Beatmaps.Remove(newInfo);
                    targetSet.Files.Clear();
                    targetSet.Files.AddRange(originalFiles);
                    throw;
                }

                ((IWorkingBeatmapCache)beatmaps).Invalidate(targetSet);

                result.BeatmapInfo = newInfo;
                result.Beatmap = beatmaps.GetWorkingBeatmap(newInfo);
                return result;
            }

            private BeatmapInfo createBeatmapInfo(BeatmapInfo sourceInfo)
            {
                var newInfo = sourceInfo.Clone();

                newInfo.ID = Guid.NewGuid();
                newInfo.BeatmapSet = null;
                newInfo.DifficultyName = NamingUtils.GetNextBestName(targetSet.Beatmaps.Select(b => b.DifficultyName), sourceInfo.DifficultyName);

                // the clone is shallow.
                newInfo.Metadata = sourceInfo.Metadata.DeepClone();
                newInfo.Difficulty = sourceInfo.Difficulty.Clone();
                newInfo.UserSettings = new BeatmapUserSettings { Offset = sourceInfo.UserSettings?.Offset ?? 0 };

                // the hash is what is used to match .osu files with their corresponding realm beatmaps.
                newInfo.Hash = string.Empty;
                // collections reference the MD5 hash. clearing it prevents saving from moving the source's collection references.
                newInfo.MD5Hash = string.Empty;
                newInfo.ResetOnlineInfo();
                newInfo.LastPlayed = null;
                newInfo.EditorTimestamp = null;
                newInfo.Hidden = false;

                return newInfo;
            }

            private Storyboard decodeOwnStoryboard()
            {
                var storyboard = DecodeOwnStoryboard(sourceWorking);

                if (storyboard == null)
                    result.Warnings.Add("Could not read the source difficulty's storyboard events.");

                return storyboard ?? new Storyboard();
            }

            /// <summary>
            /// Place a file referenced by its exact filename (audio track, background, video), renaming it if it clashes with a different file of the target set.
            /// </summary>
            /// <returns>The filename to reference the file by.</returns>
            private string placeResourceFile(string reference, string description)
            {
                if (!sourceFiles.TryGetValue(Normalise(reference), out var source))
                {
                    result.Warnings.Add($"The {description} \"{reference}\" was not found in the source beatmap.");
                    return reference;
                }

                if (placedFiles.TryGetValue(Normalise(source.Filename), out string? placed))
                    return placed;

                string targetFilename = source.Filename;

                if (targetFiles.TryGetValue(Normalise(source.Filename), out var existing))
                {
                    if (existing.Hash == source.File.Hash)
                    {
                        result.ReusedFiles.Add(existing.Filename);
                        return markPlaced(source, reference);
                    }

                    if (tryReuseIdenticalFile(source, _ => true) is string identical)
                        return identical;

                    targetFilename = getRenamedFilename(source.Filename, f => targetFiles.ContainsKey(Normalise(f)));
                }

                planCopy(source, targetFilename);
                return markPlaced(source, targetFilename);
            }

            #region Storyboard

            private void importStoryboardFiles(Storyboard storyboard)
            {
                foreach (var layer in storyboard.Layers)
                {
                    for (int i = 0; i < layer.Elements.Count; i++)
                    {
                        switch (layer.Elements[i])
                        {
                            case StoryboardVideo video:
                            {
                                string newPath = placeResourceFile(video.Path, "video");

                                if (newPath != video.Path)
                                {
                                    // matches `ResourcesSection.ChangeVideo()`.
                                    if (video.HasCommands)
                                        result.Warnings.Add($"The video was renamed to \"{newPath}\"; its storyboard commands were not kept.");

                                    layer.Elements[i] = new StoryboardVideo(video.Source, newPath, video.StartTime);
                                }

                                break;
                            }

                            case StoryboardAnimation animation:
                                foreach (string frame in GetFramePaths(animation))
                                    placeStoryboardImage(frame);
                                break;

                            case StoryboardSprite sprite:
                                placeStoryboardImage(sprite.Path);
                                break;

                            case StoryboardSampleInfo sample:
                            {
                                string? newPath = placeSampleFile(sample.Path, "storyboard sample");

                                if (newPath != null)
                                    layer.Elements[i] = new StoryboardSampleInfo(sample.Source, newPath, sample.StartTime, sample.Volume);

                                break;
                            }
                        }
                    }
                }
            }

            /// <summary>
            /// Place a storyboard image. Sprites can't be retargeted to another filename, so clashing files are not copied.
            /// </summary>
            private void placeStoryboardImage(string path)
            {
                var source = Resolve(StoryboardImageCandidates(path), sourceFiles.GetValueOrDefault);

                // may be a skin sprite, or simply missing.
                if (source == null || placedFiles.ContainsKey(Normalise(source.Filename)))
                    return;

                if (targetFiles.TryGetValue(Normalise(source.Filename), out var existing))
                {
                    if (existing.Hash == source.File.Hash)
                        result.ReusedFiles.Add(existing.Filename);
                    else
                    {
                        result.Warnings.Add($"The storyboard image \"{source.Filename}\" already exists in the target set with different content. "
                                            + "The existing file was kept and will be used by the imported difficulty.");
                    }

                    markPlaced(source, existing.Filename);
                    return;
                }

                planCopy(source, source.Filename);
                markPlaced(source, source.Filename);
            }

            #endregion

            #region Keysounds and storyboard samples

            private void importFileSamples(IBeatmap beatmap)
            {
                var renames = new Dictionary<string, string>();

                foreach (string reference in GetFileSampleReferences(beatmap))
                {
                    string? newReference = placeSampleFile(reference, "hitsound");

                    if (newReference != null)
                        renames[reference] = newReference;
                }

                if (renames.Count == 0)
                    return;

                foreach (var hitObject in EnumerateRecursively(beatmap.HitObjects))
                {
                    remapSamples(hitObject, sample => sample is ConvertHitObjectParser.FileHitSampleInfo fileSample && renames.TryGetValue(fileSample.Filename, out string? newFilename)
                        ? new ConvertHitObjectParser.FileHitSampleInfo(newFilename, fileSample.Volume)
                        : sample);
                }
            }

            /// <summary>
            /// Place a sample file referenced by filename (keysound or storyboard sample).
            /// </summary>
            /// <returns>The new reference if the original one wouldn't resolve to the placed file in the target set, otherwise <c>null</c>.</returns>
            private string? placeSampleFile(string reference, string description)
            {
                var source = Resolve(FileSampleCandidates(reference), sourceFiles.GetValueOrDefault);

                if (source == null)
                {
                    result.Warnings.Add($"The {description} \"{reference}\" was not found in the source beatmap.");
                    return null;
                }

                if (!placedFiles.TryGetValue(Normalise(source.Filename), out string? placed))
                {
                    // what the reference resolves to in the target set, including planned copies.
                    var existing = Resolve(FileSampleCandidates(reference), lookupTargetFile);

                    if (existing?.Hash == source.File.Hash)
                    {
                        result.ReusedFiles.Add(existing.Value.Filename);
                        placed = markPlaced(source, existing.Value.Filename);
                    }
                    // a new file may only keep its name if it can't change what an existing lookup resolves to:
                    // no file may have the same name ignoring the audio extensions tried as fallbacks, and convention-based hitsound lookups must not be able to pick it up.
                    else if (!hasFileWithStem(source.Filename) && !IsConventionLike(source.Filename))
                    {
                        planCopy(source, source.Filename);
                        placed = markPlaced(source, source.Filename);
                    }
                    else
                    {
                        // otherwise, prefer referencing an identical file under its exact name, unless convention-based hitsound lookups may pick it up.
                        placed = tryReuseIdenticalFile(source, f => !IsConventionLike(f));

                        if (placed == null)
                        {
                            string renamed = getRenamedFilename(source.Filename, hasFileWithStem);
                            planCopy(source, renamed);
                            placed = markPlaced(source, renamed);
                        }
                    }
                }

                return Resolve(FileSampleCandidates(reference), lookupTargetFile)?.Hash == source.File.Hash ? null : placed;
            }

            private bool hasFileWithStem(string filename)
                => SampleCandidates(Path.ChangeExtension(filename, null)).Any(c => targetFiles.ContainsKey(Normalise(c)));

            #endregion

            #region Convention-named beatmap hitsounds

            /// <summary>
            /// Copies the convention-named beatmap hitsounds (e.g. "soft-hitnormal2.wav") used by the imported difficulty,
            /// moving them to a free custom sample index if they clash with the target set.
            /// </summary>
            private void importConventionSamples(IBeatmap beatmap)
            {
                var usedSamples = new SortedDictionary<int, HashSet<(string Bank, string Name)>>();

                foreach (var (bank, name, index) in GetConventionSamples(beatmap))
                {
                    if (!usedSamples.TryGetValue(index, out var set))
                        usedSamples[index] = set = new HashSet<(string, string)>();

                    set.Add((bank, name));
                }

                if (usedSamples.Count == 0)
                    return;

                // a difficulty which can't be read can't be guaranteed to keep resolving to the same files, so the import fails instead.
                var indicesUsedByTarget = targetSet.Beatmaps.SelectMany(b => getUsedSampleIndices(LoadBeatmap(beatmaps.GetWorkingBeatmap(b)))).ToHashSet();

                var unavailableIndices = new HashSet<int>(getUsedSampleIndices(beatmap));
                unavailableIndices.UnionWith(indicesUsedByTarget);

                foreach (var file in targetFiles.Values)
                {
                    var match = indexed_sample_name.Match(Path.GetFileName(file.Filename));
                    if (match.Success && int.TryParse(match.Groups[@"index"].Value, out int index))
                        unavailableIndices.Add(index);
                }

                var remapping = new Dictionary<int, int>();

                foreach (var (index, samples) in usedSamples)
                {
                    var resolved = samples.Select(s => (s.Bank, s.Name, Source: resolveConventionSample(s.Bank, s.Name, index))).ToList();
                    int targetIndex = index;

                    if (canKeepIndex(index, resolved, indicesUsedByTarget))
                    {
                        foreach (var (bank, name, source) in resolved)
                        {
                            if (source == null)
                                continue;

                            var existing = resolveBankSpecificTargetSample(bank, name, index);

                            if (existing != null)
                                result.ReusedFiles.Add(existing.Value.Filename);
                            else
                                planCopy(source, getConventionFilename(bank, name, index, source.Filename));
                        }
                    }
                    else
                    {
                        targetIndex = 2;
                        while (unavailableIndices.Contains(targetIndex))
                            targetIndex++;

                        unavailableIndices.Add(targetIndex);
                        remapping[index] = targetIndex;
                        result.RemappedSampleIndices.Add((index, targetIndex));

                        foreach (var (bank, name, source) in resolved)
                        {
                            if (source != null)
                                planCopy(source, getConventionFilename(bank, name, targetIndex, source.Filename));
                        }
                    }

                    warnAboutUniversalFallbacks(targetIndex, resolved);
                }

                if (remapping.Count == 0)
                    return;

                foreach (var hitObject in EnumerateRecursively(beatmap.HitObjects))
                    remapSamples(hitObject, sample => remapSampleIndex(sample, remapping));

                if (beatmap.ControlPointInfo is LegacyControlPointInfo legacyControlPoints)
                {
                    foreach (var point in legacyControlPoints.SamplePoints.OfType<LegacyBeatmapDecoder.LegacySampleControlPoint>())
                    {
                        if (remapping.TryGetValue(point.CustomSampleBank, out int newIndex))
                            point.CustomSampleBank = newIndex;
                    }
                }
            }

            /// <summary>
            /// Whether the imported difficulty's beatmap hitsounds can stay at <paramref name="index"/>:
            /// once the needed files are copied, they must resolve to the same content as in the source set,
            /// and no existing difficulty of the target set may resolve to a different file than before.
            /// </summary>
            private bool canKeepIndex(int index, List<(string Bank, string Name, RealmNamedFileUsage? Source)> samples, HashSet<int> indicesUsedByTarget)
            {
                foreach (var (bank, name, source) in samples)
                {
                    var existing = resolveBankSpecificTargetSample(bank, name, index);

                    if (existing != null)
                    {
                        // if the source falls back to the user's skin, the target's file must not be used instead.
                        if (existing.Value.Hash != source?.File.Hash)
                            return false;
                    }
                    else if (source != null && indicesUsedByTarget.Contains(index))
                    {
                        // existing difficulties using this index may currently fall back to another sound, which the new file would replace.
                        return false;
                    }
                }

                return true;
            }

            private void warnAboutUniversalFallbacks(int targetIndex, List<(string Bank, string Name, RealmNamedFileUsage? Source)> samples)
            {
                foreach (var (_, name, source) in samples)
                {
                    if (source != null)
                        continue;

                    var universal = Resolve(GetUniversalStems(sampleLookupPrefix, name, targetIndex).SelectMany(SampleCandidates), lookupTargetFile);

                    if (universal != null)
                    {
                        result.Warnings.Add($"\"{name}\" hitsounds use the skin's sound in the source beatmap, "
                                            + $"but the target set's \"{universal.Value.Filename}\" will be used instead.");
                    }
                }
            }

            /// <summary>
            /// Resolves a beatmap hitsound in the source set like <c>LegacySkin.GetSample()</c> does for a <see cref="Skinning.LegacyBeatmapSkin"/>.
            /// </summary>
            private RealmNamedFileUsage? resolveConventionSample(string bank, string name, int index)
                => Resolve(ConventionSampleCandidates(sampleLookupPrefix, bank, name, index), sourceFiles.GetValueOrDefault);

            private (string Filename, string Hash)? resolveBankSpecificTargetSample(string bank, string name, int index)
                => Resolve(SampleCandidates(GetBankSpecificStem(sampleLookupPrefix, bank, name, index)), lookupTargetFile);

            private string getConventionFilename(string bank, string name, int index, string sourceFilename)
                => $"{GetBankSpecificStem(sampleLookupPrefix, bank, name, index)}{Path.GetExtension(sourceFilename).ToLowerInvariant()}";

            private static HitSampleInfo remapSampleIndex(HitSampleInfo sample, Dictionary<int, int> remapping)
            {
                if (sample is ConvertHitObjectParser.FileHitSampleInfo || !remapping.TryGetValue(GetSampleIndex(sample), out int newIndex))
                    return sample;

                if (sample is ConvertHitObjectParser.LegacyHitSampleInfo legacy)
                    return legacy.With(newCustomSampleBank: newIndex);

                return sample.With(newSuffix: newIndex.ToString(), newUseBeatmapSamples: true);
            }

            #endregion

            #region Helpers

            private static void remapSamples(HitObject hitObject, Func<HitSampleInfo, HitSampleInfo> remap)
            {
                hitObject.Samples = hitObject.Samples.Select(remap).ToList();

                if (hitObject is IHasRepeats hasRepeats)
                {
                    // the inner lists may be shared with other objects, so they are replaced rather than modified.
                    for (int i = 0; i < hasRepeats.NodeSamples.Count; i++)
                        hasRepeats.NodeSamples[i] = hasRepeats.NodeSamples[i].Select(remap).ToList();
                }
            }

            private static string getRenamedFilename(string filename, Func<string, bool> isTaken)
            {
                string stem = Path.ChangeExtension(filename, null);
                string extension = Path.GetExtension(filename);

                for (int i = 1; ; i++)
                {
                    string candidate = $"{stem} ({i}){extension}";
                    if (!isTaken(candidate))
                        return candidate;
                }
            }

            /// <summary>
            /// Use a file of the target set (existing or planned) with the same content and extension as <paramref name="source"/>, if there is one.
            /// </summary>
            /// <returns>The filename to reference the file by, or <c>null</c> if there is no such file.</returns>
            private string? tryReuseIdenticalFile(RealmNamedFileUsage source, Func<string, bool> canReference)
            {
                string? identical = targetFiles.Values
                                               .Where(f => f.Hash == source.File.Hash
                                                           && string.Equals(Path.GetExtension(f.Filename), Path.GetExtension(source.Filename), StringComparison.OrdinalIgnoreCase)
                                                           && canReference(f.Filename))
                                               .Select(f => f.Filename)
                                               .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                                               .FirstOrDefault();

                if (identical == null)
                    return null;

                result.ReusedFiles.Add(identical);
                return markPlaced(source, identical);
            }

            private void planCopy(RealmNamedFileUsage source, string targetFilename)
            {
                plannedCopies.Add((source, targetFilename));
                targetFiles[Normalise(targetFilename)] = (targetFilename, source.File.Hash);
            }

            private string markPlaced(RealmNamedFileUsage source, string targetFilename) => placedFiles[Normalise(source.Filename)] = targetFilename;

            private (string Filename, string Hash)? lookupTargetFile(string normalisedFilename)
                => targetFiles.TryGetValue(normalisedFilename, out var file) ? file : null;

            #endregion
        }
    }

    public class DifficultyImportResult
    {
        public WorkingBeatmap Beatmap { get; internal set; } = null!;

        public BeatmapInfo BeatmapInfo { get; internal set; } = null!;

        public string SourceDifficultyName { get; internal set; } = string.Empty;

        /// <summary>
        /// The name of the imported difficulty in the target set, which may have been suffixed to be unique.
        /// </summary>
        public string DifficultyName { get; internal set; } = string.Empty;

        /// <summary>
        /// Files copied under their original name.
        /// </summary>
        public List<string> CopiedFiles { get; } = new List<string>();

        public List<(string From, string To)> RenamedFiles { get; } = new List<(string, string)>();

        /// <summary>
        /// Files which already existed with identical content in the target set.
        /// </summary>
        public HashSet<string> ReusedFiles { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public List<(int From, int To)> RemappedSampleIndices { get; } = new List<(int, int)>();

        /// <summary>
        /// Whether the source set has a set-wide storyboard (.osb) file, which is not imported.
        /// </summary>
        public bool SourceHasStoryboardFile { get; internal set; }

        public List<string> Warnings { get; } = new List<string>();

        public string GetSummary()
        {
            var lines = new List<string>
            {
                DifficultyName == SourceDifficultyName
                    ? $"Imported difficulty \"{DifficultyName}\"."
                    : $"Imported difficulty \"{SourceDifficultyName}\" as \"{DifficultyName}\".",
                $"Files: {CopiedFiles.Count + RenamedFiles.Count} copied, {ReusedFiles.Count} already present."
            };

            if (RenamedFiles.Count > 0)
                lines.Add($"Renamed: {string.Join(", ", RenamedFiles.Select(r => $"{r.From} -> {r.To}"))}.");

            if (RemappedSampleIndices.Count > 0)
                lines.Add($"Custom sample indices moved: {string.Join(", ", RemappedSampleIndices.Select(r => $"{r.From} -> {r.To}"))}.");

            if (SourceHasStoryboardFile)
                lines.Add("The source beatmap's set-wide storyboard (.osb) was not imported.");

            lines.AddRange(Warnings);

            return string.Join('\n', lines);
        }
    }
}

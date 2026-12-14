// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using osu.Framework.Extensions;
using osu.Game.Audio;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Formats;
using osu.Game.Extensions;
using osu.Game.IO;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Legacy;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Storyboards;
using osu.Game.Utils;

namespace osu.Game.Screens.Edit.ImportDifficulty
{
    /// <summary>
    /// Models how the file lookups of a difficulty resolve to files of its beatmap set.
    /// Each lookup is a sequence of candidate filenames, of which the first one present in the set is used.
    /// </summary>
    internal static class BeatmapFileReferences
    {
        private static readonly string[] sample_extensions = [@"wav", @"mp3", @"ogg"];

        /// <summary>
        /// Filenames which convention-based beatmap hitsound lookups may pick up (e.g. "soft-hitnormal2", "hitclap", "taiko-normal-hitfinish").
        /// </summary>
        private static readonly Regex convention_like_name = new Regex(@"^(?:taiko-)?(?:[a-z]+-)?(?:hit|slider|spinner)[a-z]*\d*$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static bool IsConventionLike(string filename) => convention_like_name.IsMatch(Path.GetFileNameWithoutExtension(filename));

        public static string Normalise(string filename) => filename.ToStandardisedPath().ToLowerInvariant();

        public static T? Resolve<T>(IEnumerable<string> candidates, Func<string, T?> lookup)
            => candidates.Select(c => lookup(Normalise(c))).FirstOrDefault(found => found != null);

        /// <summary>
        /// Filenames which the sample stores try for a lookup name: the name itself, then with each supported audio extension appended.
        /// </summary>
        public static IEnumerable<string> SampleCandidates(string name) => sample_extensions.Select(ext => $"{name}.{ext}").Prepend(name);

        /// <summary>
        /// Candidates for a filename-based sample reference, like <see cref="ConvertHitObjectParser.FileHitSampleInfo.LookupNames"/>
        /// and <see cref="StoryboardSampleInfo.LookupNames"/> through <c>LegacySkin.GetSample()</c>, which also tries the last path segment of each lookup name.
        /// </summary>
        public static IEnumerable<string> FileSampleCandidates(string reference)
            => new[] { reference, Path.ChangeExtension(reference, null) }.SelectMany(name => new[] { name, name.Split('/').Last() })
                                                                         .SelectMany(SampleCandidates);

        /// <summary>
        /// Candidates for a storyboard image, like <see cref="Storyboard.GetStoragePathFromStoryboardPath"/>.
        /// </summary>
        public static IEnumerable<string> StoryboardImageCandidates(string path)
            => Path.HasExtension(path) ? new[] { path } : SupportedExtensions.IMAGE_EXTENSIONS.Select(ext => path + ext);

        /// <summary>
        /// Matches <c>DrawableStoryboardAnimation</c>.
        /// </summary>
        public static IEnumerable<string> GetFramePaths(StoryboardAnimation animation)
            => Enumerable.Range(0, Math.Max(0, animation.FrameCount)).Select(frame => animation.Path.Replace(".", $"{frame}."));

        /// <summary>
        /// See <c>TaikoLegacySkinTransformer.LegacyTaikoSampleInfo</c>.
        /// </summary>
        public static string GetSampleLookupPrefix(IRulesetInfo ruleset) => ruleset.ShortName == @"taiko" ? @"taiko-" : string.Empty;

        public static string GetBankSpecificStem(string prefix, string bank, string name, int index)
            => $"{prefix}{bank}-{name}{(index >= 2 ? index.ToString() : string.Empty)}";

        public static IEnumerable<string> GetUniversalStems(string prefix, string name, int index)
        {
            // with a suffix, only lookups ending in it are tried, then the final "universal" fallback (see `LegacySkin.getLegacyLookupNames()`).
            if (index < 2 && prefix.Length > 0)
                yield return $"{prefix}{name}";

            yield return name;
        }

        /// <summary>
        /// Candidates for a beatmap hitsound, like <c>LegacySkin.GetSample()</c> for a <see cref="Skinning.LegacyBeatmapSkin"/>.
        /// </summary>
        public static IEnumerable<string> ConventionSampleCandidates(string prefix, string bank, string name, int index)
            => GetUniversalStems(prefix, name, index).Prepend(GetBankSpecificStem(prefix, bank, name, index)).SelectMany(SampleCandidates);

        /// <summary>
        /// Returns the custom sample index of the given sample, as written by <see cref="LegacyBeatmapEncoder"/>.
        /// 0 means beatmap samples are not used, 1 means beatmap samples without suffix, N >= 2 means beatmap samples with suffix N.
        /// </summary>
        public static int GetSampleIndex(HitSampleInfo sample)
        {
            if (sample is ConvertHitObjectParser.LegacyHitSampleInfo legacy)
                return legacy.CustomSampleBank;

            if (int.TryParse(sample.Suffix, out int index))
                return index;

            return sample.UseBeatmapSamples ? 1 : 0;
        }

        public static IEnumerable<HitObject> EnumerateRecursively(IEnumerable<HitObject> hitObjects)
            => hitObjects.SelectMany(h => EnumerateRecursively(h.NestedHitObjects).Prepend(h));

        public static IEnumerable<HitSampleInfo> GetAllSamples(HitObject hitObject)
        {
            // sliding samples aren't included: after saving, osu!mania hold notes never play them, and osu! sliders expose them as auxiliary samples.
            var samples = hitObject.Samples.Concat(hitObject.AuxiliarySamples);

            if (hitObject is IHasRepeats hasRepeats)
                samples = samples.Concat(hasRepeats.NodeSamples.SelectMany(s => s));

            return samples;
        }

        /// <summary>
        /// The beatmap hitsounds looked up by a playable beatmap. Index 0 is never looked up from the beatmap (see <c>LegacyBeatmapSkin.GetSample()</c>).
        /// </summary>
        public static IEnumerable<(string Bank, string Name, int Index)> GetConventionSamples(IBeatmap beatmap)
            => EnumerateRecursively(beatmap.HitObjects).SelectMany(GetAllSamples)
                                                       .Where(s => s is not ConvertHitObjectParser.FileHitSampleInfo && !string.IsNullOrEmpty(s.Name) && GetSampleIndex(s) > 0)
                                                       .Select(s => (s.Bank.ToLowerInvariant(), s.Name.ToLowerInvariant(), GetSampleIndex(s)));

        public static IEnumerable<string> GetFileSampleReferences(IBeatmap beatmap)
            => EnumerateRecursively(beatmap.HitObjects).SelectMany(GetAllSamples).OfType<ConvertHitObjectParser.FileHitSampleInfo>().Select(s => s.Filename).Distinct();

        /// <summary>
        /// Returns the decoded beatmap, throwing if it could not be read
        /// (<see cref="WorkingBeatmap.Beatmap"/> would otherwise be an empty beatmap, hiding the files it uses).
        /// </summary>
        public static IBeatmap LoadBeatmap(WorkingBeatmap working)
        {
            var beatmap = working.Beatmap;

            if (beatmap?.BeatmapInfo.MD5Hash != working.BeatmapInfo.MD5Hash)
                throw new InvalidOperationException($"Could not read difficulty \"{working.BeatmapInfo.DifficultyName}\".");

            return beatmap;
        }

        /// <summary>
        /// Decode the storyboard of a difficulty's own .osu file, without the set-wide .osb.
        /// </summary>
        /// <returns>The storyboard, or <c>null</c> if the file could not be read.</returns>
        public static Storyboard? DecodeOwnStoryboard(WorkingBeatmap working)
        {
            string? storagePath = working.BeatmapInfo.File?.File.GetStoragePath();
            return storagePath == null ? null : DecodeStoryboard(working, storagePath);
        }

        public static Storyboard? DecodeStoryboard(WorkingBeatmap working, string storagePath)
        {
            using (var stream = working.GetStream(storagePath))
            {
                if (stream == null)
                    return null;

                using (var reader = new LineBufferedReader(stream))
                    return Decoder.GetDecoder<Storyboard>(reader).Decode(reader);
            }
        }

        public static IEnumerable<IEnumerable<string>> GetStoryboardLookups(Storyboard storyboard)
        {
            foreach (var element in storyboard.Layers.SelectMany(l => l.Elements))
            {
                switch (element)
                {
                    case StoryboardVideo video:
                        yield return new[] { video.Path };

                        break;

                    case StoryboardAnimation animation:
                        foreach (string frame in GetFramePaths(animation))
                            yield return StoryboardImageCandidates(frame);

                        break;

                    case StoryboardSprite sprite:
                        yield return StoryboardImageCandidates(sprite.Path);

                        break;

                    case StoryboardSampleInfo sample:
                        yield return FileSampleCandidates(sample.Path);

                        break;
                }
            }
        }

        /// <summary>
        /// Lookups of a difficulty which reference files by name: audio track, background, own storyboard elements and keysounds.
        /// </summary>
        public static IEnumerable<IEnumerable<string>> GetFilenameLookups(BeatmapInfo beatmapInfo, IBeatmap playableBeatmap, Storyboard ownStoryboard)
        {
            if (!string.IsNullOrEmpty(beatmapInfo.Metadata.AudioFile))
                yield return new[] { beatmapInfo.Metadata.AudioFile };

            if (!string.IsNullOrEmpty(beatmapInfo.Metadata.BackgroundFile))
                yield return new[] { beatmapInfo.Metadata.BackgroundFile };

            foreach (var lookup in GetStoryboardLookups(ownStoryboard))
                yield return lookup;

            // a keysound which isn't found falls back to the beatmap's normal hitsound (see `FileHitSampleInfo.LookupNames`).
            var keysoundFallback = ConventionSampleCandidates(GetSampleLookupPrefix(beatmapInfo.Ruleset), HitSampleInfo.BANK_NORMAL, HitSampleInfo.HIT_NORMAL, 1);

            foreach (string reference in GetFileSampleReferences(playableBeatmap))
                yield return FileSampleCandidates(reference).Concat(keysoundFallback);
        }

        /// <summary>
        /// Lookups of a difficulty for convention-named beatmap hitsounds (e.g. "soft-hitnormal2.wav").
        /// </summary>
        public static IEnumerable<IEnumerable<string>> GetConventionLookups(BeatmapInfo beatmapInfo, IBeatmap playableBeatmap)
        {
            string prefix = GetSampleLookupPrefix(beatmapInfo.Ruleset);
            return GetConventionSamples(playableBeatmap).Distinct().Select(s => ConventionSampleCandidates(prefix, s.Bank, s.Name, s.Index));
        }
    }
}

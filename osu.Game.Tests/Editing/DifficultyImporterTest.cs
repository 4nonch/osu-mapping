// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Extensions;
using osu.Framework.IO.Stores;
using osu.Framework.Platform;
using osu.Framework.Testing;
using osu.Game.Audio;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Legacy;
using osu.Game.Database;
using osu.Game.Rulesets.Mania;
using osu.Game.Rulesets.Mania.Objects;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Legacy;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Screens.Edit.ImportDifficulty;
using osu.Game.Skinning;
using osu.Game.Storyboards;
using osu.Game.Tests.Visual;

namespace osu.Game.Tests.Editing
{
    [HeadlessTest]
    public partial class DifficultyImporterTest : OsuTestScene
    {
        private TestBeatmapManager beatmaps = null!;

        [BackgroundDependencyLoader]
        private void load(GameHost host, AudioManager audio)
        {
            Dependencies.CacheAs<BeatmapManager>(beatmaps = new TestBeatmapManager(LocalStorage, Realm, audio, Resources, host, Beatmap.Default));
        }

        /// <summary>
        /// The source chart. Uses:
        /// - keysounds "kick.wav" (note) and "hold.wav" (hold note),
        /// - custom sample index 2 (soft hitnormal + hitwhistle), via the first timing point,
        /// - custom sample index 3 (drum hitnormal + hitclap), explicitly on a hold note and via an inherited control point,
        /// - a storyboard sample "sb.wav".
        /// </summary>
        internal const string SOURCE_TIMING = "0,500,4,2,2,80,1,0\n3000,-100,4,3,3,90,0,0";

        internal const string SOURCE_OBJECTS = "64,192,1000,1,0,0:0:0:70:kick.wav\n"
                                              + "192,192,1500,1,2,0:0:0:0:\n"
                                              + "320,192,2000,128,0,2500:0:0:0:60:hold.wav\n"
                                              + "448,192,3000,128,8,3500:3:3:3:0:\n"
                                              + "64,192,3600,1,0,0:0:0:0:";

        internal static Dictionary<string, string> SourceFiles => new Dictionary<string, string>
        {
            ["audio.mp3"] = "AUDIO-SOURCE",
            ["bg.jpg"] = "BG-SHARED",
            ["kick.wav"] = "KICK-SOURCE",
            ["hold.wav"] = "HOLD-SHARED",
            ["sb.wav"] = "SB-SOURCE",
            ["soft-hitnormal2.wav"] = "SOFT-HITNORMAL2-SOURCE",
            ["soft-hitwhistle2.wav"] = "SOFT-HITWHISTLE2-SOURCE",
            ["drum-hitnormal3.wav"] = "DRUM-HITNORMAL3-SOURCE",
            ["drum-hitclap3.wav"] = "DRUM-HITCLAP3-SOURCE",
        };

        /// <summary>
        /// A target set whose files clash with the source's: different audio, keysound "kick.wav", storyboard sample and "soft-hitnormal2.wav",
        /// identical background and "hold.wav". Its difficulty uses custom sample index 2.
        /// </summary>
        private static Dictionary<string, string> clashingTargetFiles => new Dictionary<string, string>
        {
            ["audio.mp3"] = "AUDIO-TARGET",
            ["bg.jpg"] = "BG-SHARED",
            ["kick.wav"] = "KICK-TARGET",
            ["hold.wav"] = "HOLD-SHARED",
            ["sb.wav"] = "SB-TARGET",
            ["soft-hitnormal2.wav"] = "SOFT-HITNORMAL2-TARGET",
        };

        private const string target_timing = "0,400,4,2,2,100,1,0";
        private const string target_objects = "64,192,400,1,0,0:0:0:0:\n192,192,800,1,2,0:0:0:0:kick.wav";

        [Test]
        public void TestImportKeepsChartMetadataAndOwnAudio() => AddStep("run test", () =>
        {
            var source = importSet("keep", "Source Artist", "Source Title", "source mapper", "Hard", SourceFiles, SOURCE_TIMING, SOURCE_OBJECTS);
            // a target set which uses no beatmap hitsounds at all, so nothing clashes.
            var target = importSet("keep", "Target Artist", "Target Title", "target mapper", "Easy", new Dictionary<string, string> { ["song.ogg"] = "SONG" },
                "0,400,4,2,0,100,1,0", "64,192,400,1,0,0:0:0:0:", audio: "song.ogg", background: null);

            var sourceInfo = getBeatmap(source);
            var result = DifficultyImporter.Import(beatmaps, Realm, getTargetSet(target), sourceInfo);

            var targetSet = getTargetSet(target);
            Assert.That(targetSet.Beatmaps, Has.Count.EqualTo(2));

            var imported = targetSet.Beatmaps.Single(b => b.ID == result.BeatmapInfo.ID);
            Assert.That(imported.DifficultyName, Is.EqualTo("Hard"));
            Assert.That(imported.Metadata.Artist, Is.EqualTo("Source Artist"));
            Assert.That(imported.Metadata.ArtistUnicode, Is.EqualTo("Source Artist unicode"));
            Assert.That(imported.Metadata.Title, Is.EqualTo("Source Title"));
            Assert.That(imported.Metadata.TitleUnicode, Is.EqualTo("Source Title unicode"));
            Assert.That(imported.Metadata.Author.Username, Is.EqualTo("source mapper"));
            Assert.That(imported.Metadata.Source, Is.EqualTo("source of Source Title"));
            Assert.That(imported.Metadata.Tags, Does.Contain("keep"));
            Assert.That(imported.Metadata.PreviewTime, Is.EqualTo(1234));
            Assert.That(imported.Metadata.AudioFile, Is.EqualTo("audio.mp3"));
            Assert.That(imported.Metadata.BackgroundFile, Is.EqualTo("bg.jpg"));
            Assert.That(imported.Ruleset.ShortName, Is.EqualTo("mania"));
            Assert.That(imported.OnlineID, Is.EqualTo(-1));
            Assert.That(imported.Hash, Is.Not.EqualTo(sourceInfo.Hash));

            // the other difficulty of the target set keeps the set's metadata.
            Assert.That(targetSet.Beatmaps.Single(b => b.ID != imported.ID).Metadata.Title, Is.EqualTo("Target Title"));

            // every referenced file was copied with identical content.
            var sourceSet = getTargetSet(source);
            foreach (string filename in SourceFiles.Keys)
                Assert.That(targetSet.GetFile(filename)?.File.Hash, Is.EqualTo(sourceSet.GetFile(filename)!.File.Hash), filename);

            Assert.That(result.RemappedSampleIndices, Is.Empty);
            Assert.That(result.RenamedFiles, Is.Empty);

            // chart.
            var sourceWorking = beatmaps.GetWorkingBeatmap(sourceInfo, true);
            var importedWorking = beatmaps.GetWorkingBeatmap(imported, true);

            var sourcePlayable = sourceWorking.GetPlayableBeatmap(new ManiaRuleset().RulesetInfo);
            var importedPlayable = importedWorking.GetPlayableBeatmap(new ManiaRuleset().RulesetInfo);

            Assert.That(importedPlayable.HitObjects.Select(h => (h.StartTime, h.GetEndTime(), ((ManiaHitObject)h).Column)),
                Is.EqualTo(sourcePlayable.HitObjects.Select(h => (h.StartTime, h.GetEndTime(), ((ManiaHitObject)h).Column))));
            Assert.That(importedPlayable.HitObjects.OfType<HoldNote>().Count(), Is.EqualTo(2));
            Assert.That(importedPlayable.ControlPointInfo.TimingPoints.Select(t => (t.Time, t.BeatLength)),
                Is.EqualTo(sourcePlayable.ControlPointInfo.TimingPoints.Select(t => (t.Time, t.BeatLength))));
            Assert.That(importedPlayable.ControlPointInfo.EffectPoints.Select(t => (t.Time, t.ScrollSpeed, t.KiaiMode)),
                Is.EqualTo(sourcePlayable.ControlPointInfo.EffectPoints.Select(t => (t.Time, t.ScrollSpeed, t.KiaiMode))));
            Assert.That(importedPlayable.Difficulty.OverallDifficulty, Is.EqualTo(8));
            Assert.That(importedPlayable.Difficulty.DrainRate, Is.EqualTo(7));
            Assert.That(importedPlayable.Difficulty.CircleSize, Is.EqualTo(4));
            Assert.That(importedWorking.Beatmap.Bookmarks, Is.EqualTo(new[] { 1000, 2000 }));

            Assert.That(getSampleSignature(importedWorking.Beatmap), Is.EqualTo(getSampleSignature(sourceWorking.Beatmap)));
            Assert.That(getStoryboardSamplePaths(importedWorking.Storyboard), Is.EqualTo(new[] { "sb.wav" }));
        });

        [Test]
        public void TestIdenticalFilesAreReused() => AddStep("run test", () =>
        {
            var source = importSet("reuse", "Source Artist", "Source Title", "source mapper", "Hard", SourceFiles, SOURCE_TIMING, SOURCE_OBJECTS);
            // the target set contains every file of the source set, with identical content.
            var target = importSet("reuse", "Target Artist", "Target Title", "target mapper", "Easy", SourceFiles, target_timing, target_objects);

            int filesBefore = getTargetSet(target).Files.Count;

            var result = DifficultyImporter.Import(beatmaps, Realm, getTargetSet(target), getBeatmap(source));

            var targetSet = getTargetSet(target);

            // only the .osu file was added.
            Assert.That(targetSet.Files, Has.Count.EqualTo(filesBefore + 1));
            Assert.That(result.CopiedFiles, Is.Empty);
            Assert.That(result.RenamedFiles, Is.Empty);
            Assert.That(result.RemappedSampleIndices, Is.Empty);
            Assert.That(result.ReusedFiles, Is.EquivalentTo(SourceFiles.Keys));

            var imported = beatmaps.GetWorkingBeatmap(targetSet.Beatmaps.Single(b => b.ID == result.BeatmapInfo.ID), true);
            Assert.That(imported.Metadata.AudioFile, Is.EqualTo("audio.mp3"));
            Assert.That(getSampleSignature(imported.Beatmap), Is.EqualTo(getSampleSignature(beatmaps.GetWorkingBeatmap(getBeatmap(source), true).Beatmap)));
        });

        [Test]
        public void TestFilenameClashesAreRenamedAndReferencesRewritten() => AddStep("run test", () =>
        {
            var source = importSet("rename", "Source Artist", "Source Title", "source mapper", "Hard", SourceFiles, SOURCE_TIMING, SOURCE_OBJECTS);
            var target = importSet("rename", "Target Artist", "Target Title", "target mapper", "Easy", clashingTargetFiles, target_timing, target_objects);

            var result = DifficultyImporter.Import(beatmaps, Realm, getTargetSet(target), getBeatmap(source));

            var targetSet = getTargetSet(target);
            var sourceSet = getTargetSet(source);

            assertSameContent(targetSet, "kick (1).wav", sourceSet, "kick.wav");
            assertSameContent(targetSet, "sb (1).wav", sourceSet, "sb.wav");
            assertSameContent(targetSet, "audio (1).mp3", sourceSet, "audio.mp3");

            // identical files are reused rather than duplicated.
            Assert.That(targetSet.Files.Select(f => f.Filename), Has.None.StartsWith("hold ("));
            Assert.That(targetSet.Files.Select(f => f.Filename), Has.None.StartsWith("bg ("));
            Assert.That(result.ReusedFiles, Is.SupersetOf(new[] { "hold.wav", "bg.jpg" }));

            var imported = beatmaps.GetWorkingBeatmap(targetSet.Beatmaps.Single(b => b.ID == result.BeatmapInfo.ID), true);

            Assert.That(imported.Metadata.AudioFile, Is.EqualTo("audio (1).mp3"));
            Assert.That(imported.Metadata.BackgroundFile, Is.EqualTo("bg.jpg"));

            var fileSamples = imported.Beatmap.HitObjects.SelectMany(getSamples).OfType<ConvertHitObjectParser.FileHitSampleInfo>().Select(s => s.Filename).Distinct();
            Assert.That(fileSamples, Is.EquivalentTo(new[] { "kick (1).wav", "hold.wav" }));
            Assert.That(getStoryboardSamplePaths(imported.Storyboard), Is.EqualTo(new[] { "sb (1).wav" }));

            // keysound references in the playable (converted) beatmap, including nested objects.
            var playable = imported.GetPlayableBeatmap(new ManiaRuleset().RulesetInfo);
            Assert.That(BeatmapFileReferences.EnumerateRecursively(playable.HitObjects).SelectMany(h => h.Samples).OfType<ConvertHitObjectParser.FileHitSampleInfo>()
                                          .Select(s => s.Filename).Distinct(), Is.EquivalentTo(new[] { "kick (1).wav", "hold.wav" }));
        });

        [Test]
        public void TestConventionSampleClashMovesToFreeIndex() => AddStep("run test", () =>
        {
            var source = importSet("remap", "Source Artist", "Source Title", "source mapper", "Hard", SourceFiles, SOURCE_TIMING, SOURCE_OBJECTS);
            var target = importSet("remap", "Target Artist", "Target Title", "target mapper", "Easy", clashingTargetFiles, target_timing, target_objects);

            string? targetSampleHashBefore = getContentHash(getTargetSet(target), "soft-hitnormal2.wav");

            var result = DifficultyImporter.Import(beatmaps, Realm, getTargetSet(target), getBeatmap(source));

            // index 2 clashes ("soft-hitnormal2.wav" differs), so all of index 2 moves to the first index not used by anything (imported difficulty: 1, 2, 3, target: 2).
            // index 3 does not clash and stays.
            Assert.That(result.RemappedSampleIndices, Is.EqualTo(new[] { (2, 4) }));

            var targetSet = getTargetSet(target);
            var sourceSet = getTargetSet(source);

            assertSameContent(targetSet, "soft-hitnormal4.wav", sourceSet, "soft-hitnormal2.wav");
            assertSameContent(targetSet, "soft-hitwhistle4.wav", sourceSet, "soft-hitwhistle2.wav");
            assertSameContent(targetSet, "drum-hitnormal3.wav", sourceSet, "drum-hitnormal3.wav");
            assertSameContent(targetSet, "drum-hitclap3.wav", sourceSet, "drum-hitclap3.wav");

            // the target's own index 2 sample is untouched, and index 2 files of the source were not copied under their original names.
            Assert.That(getContentHash(targetSet, "soft-hitnormal2.wav"), Is.EqualTo(targetSampleHashBefore));
            Assert.That(getContentHash(targetSet, "soft-hitnormal2.wav"), Is.Not.EqualTo(getContentHash(sourceSet, "soft-hitnormal2.wav")));
            Assert.That(targetSet.GetFile("soft-hitwhistle2.wav"), Is.Null);

            var importedInfo = targetSet.Beatmaps.Single(b => b.ID == result.BeatmapInfo.ID);

            // after encoding to .osu and decoding again, the samples which used index 2 now use index 4.
            // the keysound clashes too (see `TestFilenameClashesAreRenamedAndReferencesRewritten`).
            var expected = getSampleSignature(beatmaps.GetWorkingBeatmap(getBeatmap(source), true).Beatmap)
                           .Select(s => s.Index == 2 ? s with { Index = 4 } : s)
                           .Select(s => s.Filename == "kick.wav" ? s with { Filename = "kick (1).wav" } : s).ToList();

            var imported = beatmaps.GetWorkingBeatmap(importedInfo, true);
            Assert.That(getSampleSignature(imported.Beatmap), Is.EqualTo(expected));
            Assert.That(getSampleSignature(imported.Beatmap).Select(s => s.Index), Has.None.EqualTo(2));
            Assert.That(getSampleSignature(imported.Beatmap).Select(s => s.Index), Has.Member(4));

            // the sample control point carrying index 2 was remapped too.
            Assert.That(getLegacySampleIndices(imported.Beatmap), Has.None.EqualTo(2));

            // saving again from the editor's point of view (playable beatmap) must keep the remapped indices.
            var playable = imported.GetPlayableBeatmap(importedInfo.Ruleset);
            beatmaps.Save(imported.BeatmapInfo, playable, imported.Skin, imported.Storyboard);

            var resaved = beatmaps.GetWorkingBeatmap(importedInfo, true);
            Assert.That(getSampleSignature(resaved.Beatmap), Is.EqualTo(expected));

            // resolution in the target set gives the source's content.
            var resavedPlayable = resaved.GetPlayableBeatmap(importedInfo.Ruleset);
            var whistleNote = resavedPlayable.HitObjects.Single(h => h.StartTime == 1500);
            Assert.That(whistleNote.Samples.Select(s => ((ConvertHitObjectParser.LegacyHitSampleInfo)s).CustomSampleBank), Is.All.EqualTo(4));
            Assert.That(whistleNote.Samples.Select(s => s.Bank), Is.All.EqualTo(HitSampleInfo.BANK_SOFT));
        });

        [Test]
        public void TestSourceSetUnchanged() => AddStep("run test", () =>
        {
            var source = importSet("source", "Source Artist", "Source Title", "source mapper", "Hard", SourceFiles, SOURCE_TIMING, SOURCE_OBJECTS, includeStoryboardFile: true);
            var target = importSet("source", "Target Artist", "Target Title", "target mapper", "Easy", clashingTargetFiles, target_timing, target_objects);

            var sourceBefore = snapshot(getTargetSet(source));
            var sourceInfoBefore = getBeatmap(source);

            var result = DifficultyImporter.Import(beatmaps, Realm, getTargetSet(target), getBeatmap(source));

            Assert.That(result.SourceHasStoryboardFile, Is.True);
            Assert.That(result.GetSummary(), Does.Contain(".osb"));

            var sourceSet = getTargetSet(source);
            Assert.That(snapshot(sourceSet), Is.EqualTo(sourceBefore));
            Assert.That(sourceSet.Beatmaps, Has.Count.EqualTo(1));

            var sourceInfoAfter = getBeatmap(source);
            Assert.That(sourceInfoAfter.Hash, Is.EqualTo(sourceInfoBefore.Hash));
            Assert.That(sourceInfoAfter.MD5Hash, Is.EqualTo(sourceInfoBefore.MD5Hash));
            Assert.That(sourceInfoAfter.DifficultyName, Is.EqualTo(sourceInfoBefore.DifficultyName));
            Assert.That(sourceInfoAfter.Metadata.AudioFile, Is.EqualTo("audio.mp3"));

            // the decoded source still uses index 2 and its original keysound names.
            var sourceWorking = beatmaps.GetWorkingBeatmap(sourceInfoAfter, true);
            Assert.That(getSampleSignature(sourceWorking.Beatmap).Select(s => s.Index), Has.Member(2));
            Assert.That(sourceWorking.Beatmap.HitObjects.SelectMany(getSamples).OfType<ConvertHitObjectParser.FileHitSampleInfo>().Select(s => s.Filename).Distinct(),
                Is.EquivalentTo(new[] { "kick.wav", "hold.wav" }));
        });

        [Test]
        public void TestTargetDifficultiesUnchangedAndNameClashSuffixed() => AddStep("run test", () =>
        {
            var source = importSet("target", "Source Artist", "Source Title", "source mapper", "Hard", SourceFiles, SOURCE_TIMING, SOURCE_OBJECTS);
            // the target's difficulty has the same name as the imported one.
            var target = importSet("target", "Target Artist", "Target Title", "target mapper", "Hard", clashingTargetFiles, target_timing, target_objects);

            var targetFilesBefore = snapshot(getTargetSet(target));
            var existingBefore = getTargetSet(target).Beatmaps.Single();
            var existingSamplesBefore = getSampleSignature(beatmaps.GetWorkingBeatmap(existingBefore, true).Beatmap);

            var result = DifficultyImporter.Import(beatmaps, Realm, getTargetSet(target), getBeatmap(source));

            Assert.That(result.DifficultyName, Is.EqualTo("Hard (1)"));

            var targetSet = getTargetSet(target);
            Assert.That(targetSet.Beatmaps.Select(b => b.DifficultyName), Is.EquivalentTo(new[] { "Hard", "Hard (1)" }));

            var existingAfter = targetSet.Beatmaps.Single(b => b.ID == existingBefore.ID);
            Assert.That(existingAfter.Hash, Is.EqualTo(existingBefore.Hash));
            Assert.That(existingAfter.MD5Hash, Is.EqualTo(existingBefore.MD5Hash));
            Assert.That(existingAfter.Metadata.AudioFile, Is.EqualTo("audio.mp3"));
            Assert.That(existingAfter.Metadata.Title, Is.EqualTo("Target Title"));
            Assert.That(getSampleSignature(beatmaps.GetWorkingBeatmap(existingAfter, true).Beatmap), Is.EqualTo(existingSamplesBefore));

            // every pre-existing file is still there with the same content.
            var targetFilesAfter = snapshot(targetSet);
            foreach (var (filename, hash) in targetFilesBefore)
                Assert.That(targetFilesAfter[filename], Is.EqualTo(hash), filename);
        });

        [Test]
        public void TestClashingFileInSubfolderIsRenamed() => AddStep("run test", () =>
        {
            var source = importSet("subfolder", "Source Artist", "Source Title", "source mapper", "Hard", new Dictionary<string, string>(SourceFiles) { ["sub/bg.jpg"] = "SUB-BG-SOURCE" },
                SOURCE_TIMING, SOURCE_OBJECTS, background: "sub/bg.jpg");
            var target = importSet("subfolder", "Target Artist", "Target Title", "target mapper", "Easy", new Dictionary<string, string> { ["song.ogg"] = "SONG", ["sub/bg.jpg"] = "SUB-BG-TARGET" },
                "0,400,4,2,0,100,1,0", "64,192,400,1,0,0:0:0:0:", audio: "song.ogg", background: "sub/bg.jpg");

            string? targetBackgroundHashBefore = getContentHash(getTargetSet(target), "sub/bg.jpg");

            var result = DifficultyImporter.Import(beatmaps, Realm, getTargetSet(target), getBeatmap(source));

            var targetSet = getTargetSet(target);
            Assert.That(getContentHash(targetSet, "sub/bg.jpg"), Is.EqualTo(targetBackgroundHashBefore));
            assertSameContent(targetSet, "sub/bg (1).jpg", getTargetSet(source), "sub/bg.jpg");
            Assert.That(targetSet.Beatmaps.Single(b => b.ID == result.BeatmapInfo.ID).Metadata.BackgroundFile, Is.EqualTo("sub/bg (1).jpg"));
        });

        [Test]
        public void TestSlidingSampleFilesDoNotAffectNotes() => AddStep("run test", () =>
        {
            var source = importSet("sliding", "Source Artist", "Source Title", "source mapper", "Hard", SourceFiles, SOURCE_TIMING, SOURCE_OBJECTS);
            // osu!mania notes never play sliding samples, so a clashing sliding sample must not cause remapping.
            var target = importSet("sliding", "Target Artist", "Target Title", "target mapper", "Easy",
                new Dictionary<string, string> { ["song.ogg"] = "SONG", ["soft-sliderslide2.wav"] = "SLIDERSLIDE-TARGET" },
                "0,400,4,2,0,100,1,0", "64,192,400,1,0,0:0:0:0:", audio: "song.ogg", background: null);

            var result = DifficultyImporter.Import(beatmaps, Realm, getTargetSet(target), getBeatmap(source));

            Assert.That(result.RemappedSampleIndices, Is.Empty);
            Assert.That(result.Warnings, Is.Empty);
        });

        [Test]
        public void TestKeysoundResolvedWithoutFolderIsImported() => AddStep("run test", () =>
        {
            // "sfx/kick.wav" doesn't exist in the source set, so the beatmap skin falls back to "kick.wav" (the last path segment).
            var source = importSet("keysound-folder", "Source Artist", "Source Title", "source mapper", "Hard", new Dictionary<string, string> { ["audio.mp3"] = "AUDIO", ["kick.wav"] = "KICK-SOURCE" },
                "0,400,4,2,0,100,1,0", "64,192,400,1,0,0:0:0:0:sfx/kick.wav", background: null);
            // in the target set, the same reference would resolve to a different file.
            var target = importSet("keysound-folder", "Target Artist", "Target Title", "target mapper", "Easy", new Dictionary<string, string> { ["song.ogg"] = "SONG", ["sfx/kick.wav"] = "KICK-TARGET" },
                "0,400,4,2,0,100,1,0", "64,192,400,1,0,0:0:0:0:sfx/kick.wav", audio: "song.ogg", background: null);

            string? targetKickHashBefore = getContentHash(getTargetSet(target), "sfx/kick.wav");

            var result = DifficultyImporter.Import(beatmaps, Realm, getTargetSet(target), getBeatmap(source));

            var targetSet = getTargetSet(target);
            Assert.That(result.Warnings, Is.Empty);
            Assert.That(getContentHash(targetSet, "sfx/kick.wav"), Is.EqualTo(targetKickHashBefore));
            assertSameContent(targetSet, "kick.wav", getTargetSet(source), "kick.wav");

            var imported = beatmaps.GetWorkingBeatmap(targetSet.Beatmaps.Single(b => b.ID == result.BeatmapInfo.ID), true);
            Assert.That(imported.Beatmap.HitObjects.SelectMany(getSamples).OfType<ConvertHitObjectParser.FileHitSampleInfo>().Select(s => s.Filename), Is.EqualTo(new[] { "kick.wav" }));
        });

        [Test]
        public void TestDeletingDifficultyKeepsFilesReachedThroughLookupFallbacks() => AddStep("run test", () =>
        {
            // "sfx/shared.wav" and "missing.wav" don't exist: the first falls back to "shared.wav" (the last path segment), the second to the beatmap's "normal-hitnormal.wav".
            const string objects_a = "64,192,400,1,0,0:0:0:0:sfx/shared.wav\n"
                                     + "192,192,800,1,0,0:0:0:0:missing.wav";

            const string objects_b = "64,192,400,1,0,0:0:0:0:shared.wav\n"
                                     + "192,192,800,1,0,1:0:1:0:";

            const string timing = "0,400,4,1,0,100,1,0";

            string tag = $"delete-fallbacks-{Guid.NewGuid()}";
            var entries = new Dictionary<string, string>
            {
                ["A.osu"] = CreateManiaOsu(tag, "Artist", "Title", "mapper", "A", timing, objects_a, "song.ogg", string.Empty),
                ["B.osu"] = CreateManiaOsu(tag, "Artist", "Title", "mapper", "B", timing, objects_b, "song.ogg", string.Empty),
                ["song.ogg"] = "SONG",
                ["shared.wav"] = "SHARED",
                ["normal-hitnormal.wav"] = "NORMAL-HITNORMAL",
            };

            BeatmapSetInfo set;

            using (var stream = createArchive(entries))
                set = beatmaps.Import(new ImportTask(stream, $"{tag}.osz")).GetResultSafely()!.PerformRead(s => s.Detach());

            Assert.That(DifficultyDeleter.GetFilesOnlyUsedBy(beatmaps, set.Beatmaps.Single(b => b.DifficultyName == "B").ID), Is.Empty);
        });

        [Test]
        public void TestFailedImportLeavesTargetUnchanged() => AddStep("run test", () =>
        {
            var source = importSet("rollback", "Source Artist", "Source Title", "source mapper", "Hard", SourceFiles, SOURCE_TIMING, SOURCE_OBJECTS);
            var target = importSet("rollback", "Target Artist", "Target Title", "target mapper", "Easy", clashingTargetFiles, target_timing, target_objects);

            var targetSet = getTargetSet(target);
            var filesBefore = snapshot(targetSet);

            beatmaps.FailSave = true;

            try
            {
                Assert.Throws<InvalidOperationException>(() => DifficultyImporter.Import(beatmaps, Realm, targetSet, getBeatmap(source)));
            }
            finally
            {
                beatmaps.FailSave = false;
            }

            // both the database and the detached model passed in are unchanged.
            Assert.That(snapshot(getTargetSet(target)), Is.EqualTo(filesBefore));
            Assert.That(getTargetSet(target).Beatmaps, Has.Count.EqualTo(1));
            Assert.That(snapshot(targetSet), Is.EqualTo(filesBefore));
            Assert.That(targetSet.Beatmaps, Has.Count.EqualTo(1));
        });

        [Test]
        public void TestIdenticalFileUnderOtherNameIsReused() => AddStep("run test", () =>
        {
            // a previously imported (and since deleted) difficulty left "audio (1).ogg" behind, identical to the source's "audio.ogg".
            var source = importSet("reuse-other", "Source Artist", "Source Title", "source mapper", "Hard", new Dictionary<string, string> { ["audio.ogg"] = "AUDIO-SOURCE" },
                "0,400,4,2,0,100,1,0", "64,192,400,1,0,0:0:0:0:", audio: "audio.ogg", background: null);
            var target = importSet("reuse-other", "Target Artist", "Target Title", "target mapper", "Easy",
                new Dictionary<string, string> { ["audio.ogg"] = "AUDIO-TARGET", ["audio (1).ogg"] = "AUDIO-SOURCE" },
                "0,400,4,2,0,100,1,0", "64,192,400,1,0,0:0:0:0:", audio: "audio.ogg", background: null);

            for (int i = 0; i < 2; i++)
            {
                int filesBefore = getTargetSet(target).Files.Count;

                var result = DifficultyImporter.Import(beatmaps, Realm, getTargetSet(target), getBeatmap(source));

                var targetSet = getTargetSet(target);
                Assert.That(targetSet.Files, Has.Count.EqualTo(filesBefore + 1));
                Assert.That(targetSet.GetFile("audio (2).ogg"), Is.Null);
                Assert.That(result.ReusedFiles, Is.EquivalentTo(new[] { "audio (1).ogg" }));
                Assert.That(targetSet.Beatmaps.Single(b => b.ID == result.BeatmapInfo.ID).Metadata.AudioFile, Is.EqualTo("audio (1).ogg"));
            }
        });

        [Test]
        public void TestIdenticalSampleUnderOtherNameIsReused() => AddStep("run test", () =>
        {
            var source = importSet("reuse-sample", "Source Artist", "Source Title", "source mapper", "Hard", SourceFiles, SOURCE_TIMING, SOURCE_OBJECTS);
            var target = importSet("reuse-sample", "Target Artist", "Target Title", "target mapper", "Easy",
                new Dictionary<string, string>(clashingTargetFiles) { ["kick (1).wav"] = "KICK-SOURCE", ["sb copy.wav"] = "SB-SOURCE" }, target_timing, target_objects);

            var result = DifficultyImporter.Import(beatmaps, Realm, getTargetSet(target), getBeatmap(source));

            var targetSet = getTargetSet(target);
            Assert.That(targetSet.GetFile("kick (2).wav"), Is.Null);
            Assert.That(targetSet.GetFile("sb (1).wav"), Is.Null);
            Assert.That(result.ReusedFiles, Is.SupersetOf(new[] { "kick (1).wav", "sb copy.wav" }));

            var imported = beatmaps.GetWorkingBeatmap(targetSet.Beatmaps.Single(b => b.ID == result.BeatmapInfo.ID), true);
            Assert.That(imported.Beatmap.HitObjects.SelectMany(getSamples).OfType<ConvertHitObjectParser.FileHitSampleInfo>().Select(s => s.Filename).Distinct(),
                Is.EquivalentTo(new[] { "kick (1).wav", "hold.wav" }));
            Assert.That(getStoryboardSamplePaths(imported.Storyboard), Is.EqualTo(new[] { "sb copy.wav" }));
        });

        [Test]
        public void TestIdenticalFileNotReusedIfConventionLikeOrOtherExtension() => AddStep("run test", () =>
        {
            var source = importSet("no-reuse", "Source Artist", "Source Title", "source mapper", "Hard", SourceFiles, SOURCE_TIMING, SOURCE_OBJECTS);
            // identical content, but convention lookups may pick up "soft-hitclap.wav", and the others have a different extension.
            var target = importSet("no-reuse", "Target Artist", "Target Title", "target mapper", "Easy",
                new Dictionary<string, string>(clashingTargetFiles) { ["soft-hitclap.wav"] = "KICK-SOURCE", ["kick copy.ogg"] = "KICK-SOURCE", ["song.ogg"] = "AUDIO-SOURCE" },
                target_timing, target_objects);

            var result = DifficultyImporter.Import(beatmaps, Realm, getTargetSet(target), getBeatmap(source));

            var targetSet = getTargetSet(target);
            var sourceSet = getTargetSet(source);
            assertSameContent(targetSet, "kick (1).wav", sourceSet, "kick.wav");
            assertSameContent(targetSet, "audio (1).mp3", sourceSet, "audio.mp3");
            Assert.That(result.ReusedFiles, Has.None.EqualTo("soft-hitclap.wav").And.None.EqualTo("kick copy.ogg").And.None.EqualTo("song.ogg"));
        });

        [Test]
        public void TestDeletingImportedDifficultiesRemovesOnlyTheirFiles() => AddStep("run test", () =>
        {
            var source = importSet("delete-imported", "Source Artist", "Source Title", "source mapper", "Hard", SourceFiles, SOURCE_TIMING, SOURCE_OBJECTS);
            var target = importSet("delete-imported", "Target Artist", "Target Title", "target mapper", "Easy", clashingTargetFiles, target_timing, target_objects);

            var originalFiles = snapshot(getTargetSet(target));

            var first = DifficultyImporter.Import(beatmaps, Realm, getTargetSet(target), getBeatmap(source));
            var filesAfterFirstImport = snapshot(getTargetSet(target));

            // the second copy shares the first one's audio, keysound, storyboard sample and sample index 3, while its index 2 samples move to another index again.
            var second = DifficultyImporter.Import(beatmaps, Realm, getTargetSet(target), getBeatmap(source));
            Assert.That(second.RemappedSampleIndices, Has.Count.EqualTo(1));
            Assert.That(second.ReusedFiles, Is.SupersetOf(new[] { "audio (1).mp3", "kick (1).wav", "sb (1).wav", "drum-hitnormal3.wav", "drum-hitclap3.wav" }));

            DifficultyDeleter.Delete(beatmaps, Realm, getBeatmap(second.BeatmapInfo.ID));
            Assert.That(snapshot(getTargetSet(target)), Is.EquivalentTo(filesAfterFirstImport.Where(f => !f.Key.Contains("[Hard (1)]"))));

            DifficultyDeleter.Delete(beatmaps, Realm, getBeatmap(first.BeatmapInfo.ID));
            // the target's "hold.wav" was only used by the imported difficulties.
            Assert.That(snapshot(getTargetSet(target)), Is.EquivalentTo(originalFiles.Where(f => f.Key != "hold.wav")));
            Assert.That(getTargetSet(target).Beatmaps, Has.Count.EqualTo(1));
        });

        [Test]
        public void TestDeletingDifficultyKeepsFilesUsedElsewhere() => AddStep("run test", () =>
        {
            const string events_a = "0,0,\"bg-a.jpg\",0,0\n"
                                    + "Sprite,Foreground,Centre,\"sprite-a.png\",320,240\n F,0,0,1000,1,0\n"
                                    + "Sample,500,0,\"sb-a.wav\",80\n";

            const string objects_a = "64,192,400,1,0,0:0:0:0:kick-a.wav\n"
                                     + "192,192,800,1,0,0:0:0:0:kick-shared.wav\n"
                                     + "320,192,1200,1,0,0:0:0:0:osb-sample.wav\n"
                                     + "448,192,1600,1,0,0:0:0:0:normal-hitwhistle.wav\n"
                                     + "64,192,2000,1,0,2:0:3:0:\n"
                                     + "192,192,2400,1,0,2:0:4:0:";

            const string objects_b = "64,192,400,1,0,0:0:0:0:kick-shared.wav\n"
                                     + "192,192,800,1,0,2:0:4:0:";

            const string timing = "0,400,4,1,0,100,1,0";

            string tag = $"delete-{Guid.NewGuid()}";
            var entries = new Dictionary<string, string>
            {
                ["A.osu"] = CreateManiaOsu(tag, "Artist", "Title", "mapper", "A", timing, objects_a, "song-a.ogg", events_a),
                ["B.osu"] = CreateManiaOsu(tag, "Artist", "Title", "mapper", "B", timing, objects_b, "song-b.ogg", "0,0,\"bg-b.jpg\",0,0\n"),
                ["Artist - Title (mapper).osb"] = "[Events]\nSample,0,0,\"osb-sample.wav\",100\n",
            };

            foreach (string filename in new[]
                     {
                         "song-a.ogg", "song-b.ogg", "bg-a.jpg", "bg-b.jpg", "sprite-a.png", "sb-a.wav", "kick-a.wav", "kick-shared.wav", "osb-sample.wav",
                         "normal-hitwhistle.wav", "soft-hitnormal3.wav", "soft-hitnormal4.wav", "unrelated.png", "hitcircle.png",
                     })
                entries[filename] = filename.ToUpperInvariant();

            BeatmapSetInfo set;

            using (var stream = createArchive(entries))
                set = beatmaps.Import(new ImportTask(stream, $"{tag}.osz")).GetResultSafely()!.PerformRead(s => s.Detach());

            var a = set.Beatmaps.Single(b => b.DifficultyName == "A");
            string[] expectedDeleted = { "bg-a.jpg", "kick-a.wav", "sb-a.wav", "soft-hitnormal3.wav", "song-a.ogg", "sprite-a.png" };

            Assert.That(DifficultyDeleter.GetFilesOnlyUsedBy(beatmaps, a.ID), Is.EqualTo(expectedDeleted));

            var filesBefore = snapshot(getTargetSet(a.ID));

            DifficultyDeleter.Delete(beatmaps, Realm, getBeatmap(a.ID));

            var remaining = getTargetSet(set.Beatmaps.Single(b => b.DifficultyName == "B").ID);
            Assert.That(remaining.Beatmaps.Select(b => b.DifficultyName), Is.EqualTo(new[] { "B" }));
            Assert.That(snapshot(remaining), Is.EquivalentTo(filesBefore.Where(f => f.Key != "A.osu" && !expectedDeleted.Contains(f.Key))));
        });

        #region Helpers

        private class TestBeatmapManager : BeatmapManager
        {
            public bool FailSave;

            public TestBeatmapManager(Storage storage, RealmAccess realm, AudioManager audioManager, IResourceStore<byte[]> gameResources, GameHost host, WorkingBeatmap defaultBeatmap)
                : base(storage, realm, null, audioManager, gameResources, host, defaultBeatmap)
            {
            }

            public override void Save(BeatmapInfo beatmapInfo, IBeatmap beatmapContent, ISkin? beatmapSkin = null, Storyboard? storyboard = null)
            {
                base.Save(beatmapInfo, beatmapContent, beatmapSkin, storyboard);

                if (FailSave)
                    throw new InvalidOperationException("Simulated failure.");
            }
        }

        private record SampleSignature(double Time, string Name, string Bank, int Index, string? Filename);

        private static List<SampleSignature> getSampleSignature(IBeatmap beatmap)
            => beatmap.HitObjects.SelectMany(h => getSamples(h).Select(s => new SampleSignature(
                h.StartTime, s.Name, s.Bank, BeatmapFileReferences.GetSampleIndex(s), (s as ConvertHitObjectParser.FileHitSampleInfo)?.Filename))).ToList();

        private static IEnumerable<HitSampleInfo> getSamples(HitObject hitObject)
        {
            var samples = hitObject.Samples.AsEnumerable();
            if (hitObject is IHasRepeats hasRepeats)
                samples = samples.Concat(hasRepeats.NodeSamples.SelectMany(s => s));
            return samples;
        }

        private static IEnumerable<int> getLegacySampleIndices(IBeatmap beatmap)
            => ((LegacyControlPointInfo)beatmap.ControlPointInfo).SamplePoints.Select(p => p.ApplyTo(new ConvertHitObjectParser.LegacyHitSampleInfo(HitSampleInfo.HIT_NORMAL)))
                                                                               .Select(BeatmapFileReferences.GetSampleIndex);

        private static IEnumerable<string> getStoryboardSamplePaths(Storyboard storyboard)
            => storyboard.Layers.SelectMany(l => l.Elements).OfType<StoryboardSampleInfo>().Select(s => s.Path);

        private static Dictionary<string, string> snapshot(BeatmapSetInfo set)
            => set.Files.ToDictionary(f => f.Filename, f => f.File.Hash);

        private static string? getContentHash(BeatmapSetInfo set, string filename) => set.GetFile(filename)?.File.Hash;

        private static void assertSameContent(BeatmapSetInfo set, string filename, BeatmapSetInfo otherSet, string otherFilename)
        {
            Assert.That(set.GetFile(filename), Is.Not.Null, $"{filename} missing");
            Assert.That(getContentHash(set, filename), Is.EqualTo(getContentHash(otherSet, otherFilename)), $"{filename} vs {otherFilename}");
        }

        private BeatmapInfo getBeatmap(Guid beatmapID) => beatmaps.QueryBeatmap(b => b.ID == beatmapID)!;

        /// <summary>
        /// Returns a fresh detached copy (with files) of the set containing <paramref name="beatmapID"/>, like the editor does before switching difficulties.
        /// </summary>
        private BeatmapSetInfo getTargetSet(Guid beatmapID) => getBeatmap(beatmapID).BeatmapSet!;

        /// <returns>The ID of the (only) difficulty of the imported set.</returns>
        private Guid importSet(string testName, string artist, string title, string creator, string difficultyName, Dictionary<string, string> files, string timing, string objects,
                               string audio = "audio.mp3", string? background = "bg.jpg", bool includeStoryboardFile = false)
        {
            // make every set unique, so that imports from different tests can never be deduplicated against each other.
            string uniqueTag = $"{testName}-{Guid.NewGuid()}";

            using var stream = CreateManiaArchive(uniqueTag, artist, title, creator, difficultyName, files, timing, objects, audio, background, includeStoryboardFile);

            var imported = beatmaps.Import(new ImportTask(stream, $"{uniqueTag}.osz")).GetResultSafely();
            Assert.That(imported, Is.Not.Null);

            return imported!.PerformRead(s => s.Beatmaps.Single().ID);
        }

        /// <summary>
        /// Creates an .osz archive containing a single osu!mania (4K) difficulty and the given files (filename -> text content).
        /// <paramref name="additionalDifficultyNames"/> adds copies of the difficulty under other names.
        /// </summary>
        internal static MemoryStream CreateManiaArchive(string tags, string artist, string title, string creator, string difficultyName, Dictionary<string, string> files,
                                                        string timing, string objects, string audio = "audio.mp3", string? background = "bg.jpg", bool includeStoryboardFile = false,
                                                        string[]? additionalDifficultyNames = null)
        {
            string events = (background != null ? $"0,0,\"{background}\",0,0\n" : string.Empty)
                            + (files.ContainsKey("sb.wav") ? "Sample,500,0,\"sb.wav\",80\n" : string.Empty);

            string osu = CreateManiaOsu(tags, artist, title, creator, difficultyName, timing, objects, audio, events);

            var entries = new Dictionary<string, string> { [$"{artist} - {title} ({creator}) [{difficultyName}].osu"] = osu };

            foreach (string name in additionalDifficultyNames ?? Array.Empty<string>())
                entries[$"{artist} - {title} ({creator}) [{name}].osu"] = osu.Replace($"Version:{difficultyName}", $"Version:{name}");

            foreach (var (filename, content) in files)
                entries[filename] = content;

            if (includeStoryboardFile)
                entries[$"{artist} - {title} ({creator}).osb"] = "[Events]\nSprite,Foreground,Centre,\"sb/sprite.png\",320,240\n F,0,0,1000,1,0\n";

            return createArchive(entries);
        }

        internal static string CreateManiaOsu(string tags, string artist, string title, string creator, string difficultyName, string timing, string objects, string audio, string events)
            => $@"osu file format v14

[General]
AudioFilename: {audio}
AudioLeadIn: 0
PreviewTime: 1234
SampleSet: Normal
Mode: 3

[Editor]
Bookmarks: 1000,2000
DistanceSpacing: 1
BeatDivisor: 4
GridSize: 4

[Metadata]
Title:{title}
TitleUnicode:{title} unicode
Artist:{artist}
ArtistUnicode:{artist} unicode
Creator:{creator}
Version:{difficultyName}
Source:source of {title}
Tags:{tags}
BeatmapID:0
BeatmapSetID:-1

[Difficulty]
HPDrainRate:7
CircleSize:4
OverallDifficulty:8
ApproachRate:5
SliderMultiplier:1.4
SliderTickRate:1

[Events]
{events}
[TimingPoints]
{timing}

[HitObjects]
{objects}
";

        private static MemoryStream createArchive(Dictionary<string, string> entries)
        {
            var stream = new MemoryStream();

            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
            {
                foreach (var (name, content) in entries)
                {
                    using var entryStream = zip.CreateEntry(name).Open();
                    byte[] bytes = Encoding.UTF8.GetBytes(content);
                    entryStream.Write(bytes, 0, bytes.Length);
                }
            }

            stream.Seek(0, SeekOrigin.Begin);
            return stream;
        }

        #endregion
    }
}

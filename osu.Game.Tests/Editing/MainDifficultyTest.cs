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
using osu.Framework.Platform;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.Extensions;
using osu.Game.Models;
using osu.Game.Screens.Edit.ImportDifficulty;
using osu.Game.Tests.Visual;

namespace osu.Game.Tests.Editing
{
    [HeadlessTest]
    public partial class MainDifficultyTest : OsuTestScene
    {
        private BeatmapManager beatmaps = null!;

        [BackgroundDependencyLoader]
        private void load(GameHost host, AudioManager audio)
        {
            Dependencies.CacheAs(beatmaps = new BeatmapManager(LocalStorage, Realm, null, audio, Resources, host, Beatmap.Default));
        }

        [Test]
        public void TestSetAsMain() => AddStep("run test", () =>
        {
            Guid setID = importSet("A", "B", "C");
            var before = getSet(setID);
            var c = getDifficulty(setID, "C");

            Assert.That(MainDifficulty.IsMain(getDifficulty(setID, "A")), Is.True);
            Assert.That(MainDifficulty.IsMain(c), Is.False);

            MainDifficulty.Set(beatmaps, Realm, c);

            Assert.That(c.BeatmapSet!.Beatmaps.Select(b => b.DifficultyName), Is.EqualTo(new[] { "C", "A", "B" }), "detached set");
            Assert.That(c.BeatmapSet.Files.First().Filename, Is.EqualTo(osuFilename("C")), "detached set");

            var after = getSet(setID);
            Assert.That(after.Beatmaps.Select(b => b.DifficultyName), Is.EqualTo(new[] { "C", "A", "B" }));
            Assert.That(after.Files.First().Filename, Is.EqualTo(osuFilename("C")));
            Assert.That(after.Metadata.Title, Is.EqualTo("Title C"));
            Assert.That(MainDifficulty.IsMain(getDifficulty(setID, "C")), Is.True);
            Assert.That(MainDifficulty.IsMain(getDifficulty(setID, "A")), Is.False);

            Assert.That(after.Hash, Is.EqualTo(before.Hash));
            Assert.That(after.Files.ToDictionary(f => f.Filename, f => f.File.Hash), Is.EquivalentTo(before.Files.ToDictionary(f => f.Filename, f => f.File.Hash)));
            Assert.That(after.Beatmaps.Select(b => b.Hash), Is.EquivalentTo(before.Beatmaps.Select(b => b.Hash)));
        });

        [Test]
        public void TestMainDifficultySurvivesExportAndImport() => AddStep("run test", () =>
        {
            Guid setID = importSet("A", "B", "C");

            MainDifficulty.Set(beatmaps, Realm, getDifficulty(setID, "B"));

            using var exported = export(setID);

            using (var zip = new ZipArchive(exported, ZipArchiveMode.Read, true))
                Assert.That(zip.Entries.First(e => e.FullName.EndsWith(".osu", StringComparison.Ordinal)).FullName, Is.EqualTo(osuFilename("B")));

            exported.Seek(0, SeekOrigin.Begin);

            // make sure the export is imported as a new set rather than deduplicated against the original.
            Realm.Write(r =>
            {
                var original = r.Find<BeatmapSetInfo>(setID)!;
                original.Hash = string.Empty;
                original.DeletePending = true;
            });

            var reimported = beatmaps.Import(new ImportTask(exported, "reimport.osz")).GetResultSafely()!.PerformRead(s => s.Detach());

            Assert.That(reimported.ID, Is.Not.EqualTo(setID));
            Assert.That(reimported.Beatmaps.Select(b => b.DifficultyName), Is.EqualTo(new[] { "B", "A", "C" }));
            Assert.That(reimported.Metadata.Title, Is.EqualTo("Title B"));
        });

        [Test]
        public void TestReimportOfIdenticalContentKeepsExistingOrder() => AddStep("run test", () =>
        {
            Guid setID = importSet("A", "B", "C");

            using var oldOrder = export(setID);
            MainDifficulty.Set(beatmaps, Realm, getDifficulty(setID, "C"));
            using var newOrder = export(setID);

            Realm.Write(r =>
            {
                var original = r.Find<BeatmapSetInfo>(setID)!;
                original.Hash = string.Empty;
                original.DeletePending = true;
            });

            var existing = beatmaps.Import(new ImportTask(oldOrder, "old.osz")).GetResultSafely()!.PerformRead(s => s.Detach());
            var imported = beatmaps.Import(new ImportTask(newOrder, "new.osz")).GetResultSafely()!.PerformRead(s => s.Detach());

            // set hashes only cover .osu contents, so the reordered export is deduplicated against the set already present.
            Assert.That(imported.ID, Is.EqualTo(existing.ID));
            Assert.That(imported.Beatmaps.First().DifficultyName, Is.EqualTo("A"));
        });

        [Test]
        public void TestRenamingDifficulties() => AddStep("run test", () =>
        {
            Guid setID = importSet("A", "B", "C");

            MainDifficulty.Set(beatmaps, Realm, getDifficulty(setID, "B"));

            rename(setID, "C", "C2");
            Assert.That(getSet(setID).Files.Last().Filename, Is.EqualTo(osuFilename("C", "C2")));
            Assert.That(MainDifficulty.IsMain(getDifficulty(setID, "B")), Is.True);

            // saving under a new filename moves the main difficulty's file to the end.
            rename(setID, "B", "B2");
            Assert.That(getSet(setID).Beatmaps.First().DifficultyName, Is.EqualTo("B2"));
            Assert.That(getSet(setID).Files.Last().Filename, Is.EqualTo(osuFilename("B", "B2")));
            Assert.That(MainDifficulty.IsMain(getDifficulty(setID, "B2")), Is.False);

            MainDifficulty.Set(beatmaps, Realm, getDifficulty(setID, "B2"));
            Assert.That(MainDifficulty.IsMain(getDifficulty(setID, "B2")), Is.True);
            Assert.That(getSet(setID).Files.First().Filename, Is.EqualTo(osuFilename("B", "B2")));
        });

        [Test]
        public void TestSavingMovesFileToEndWithoutDesignation() => AddStep("run test", () =>
        {
            Guid setID = importSet("A", "B", "C");
            var designations = createDesignations();

            // upstream behaviour: any save re-adds the difficulty's file at the end of the set, even under the same filename.
            var set = save(setID, "A");
            Assert.That(getSet(setID).Files.Last().Filename, Is.EqualTo(osuFilename("A")));

            set = save(setID, "A", "A2");
            Assert.That(getSet(setID).Files.Last().Filename, Is.EqualTo(osuFilename("A", "A2")));

            Assert.That(MainDifficulty.RestoreDesignated(beatmaps, Realm, designations, set), Is.False);
            Assert.That(getSet(setID).Beatmaps.Select(b => b.DifficultyName), Is.EqualTo(new[] { "A2", "B", "C" }));
            Assert.That(getSet(setID).Files.Last().Filename, Is.EqualTo(osuFilename("A", "A2")));
            Assert.That(MainDifficulty.IsMain(getDifficulty(setID, "A2")), Is.False);
        });

        [Test]
        public void TestDesignatedMainKeptFirstAfterSaving() => AddStep("run test", () =>
        {
            Guid setID = importSet("A", "B", "C");
            var designations = createDesignations();

            MainDifficulty.Designate(beatmaps, Realm, designations, getDifficulty(setID, "C"));
            Assert.That(designations.Get(setID), Is.EqualTo(getDifficulty(setID, "C").ID));

            // saving the main difficulty, without and with a new filename.
            var set = save(setID, "C");
            Assert.That(MainDifficulty.IsMain(getDifficulty(setID, "C")), Is.False);
            Assert.That(MainDifficulty.RestoreDesignated(beatmaps, Realm, designations, set), Is.True);
            assertMain(setID, set, "C", osuFilename("C"));

            set = save(setID, "C", "C2");
            Assert.That(MainDifficulty.RestoreDesignated(beatmaps, Realm, designations, set), Is.True);
            assertMain(setID, set, "C2", osuFilename("C", "C2"));
            Assert.That(MainDifficulty.RestoreDesignated(beatmaps, Realm, designations, set), Is.False);

            // saving another difficulty.
            set = save(setID, "A", "A2");
            Assert.That(MainDifficulty.RestoreDesignated(beatmaps, Realm, designations, set), Is.False);
            assertMain(setID, set, "C2", osuFilename("C", "C2"));
            Assert.That(getSet(setID).Files.Last().Filename, Is.EqualTo(osuFilename("A", "A2")));

            // choosing another difficulty replaces the designation.
            MainDifficulty.Designate(beatmaps, Realm, designations, getDifficulty(setID, "B"));
            set = save(setID, "B", "B2");
            Assert.That(MainDifficulty.RestoreDesignated(beatmaps, Realm, designations, set), Is.True);
            assertMain(setID, set, "B2", osuFilename("B", "B2"));
        });

        [Test]
        public void TestDesignationPersistsAndIsDroppedWithDifficulty() => AddStep("run test", () =>
        {
            Guid setID = importSet("A", "B", "C");
            var storage = LocalStorage.GetStorageForDirectory($"designations-{Guid.NewGuid()}");
            Guid otherSetID = Guid.NewGuid();
            Guid b = getDifficulty(setID, "B").ID;

            new MainDifficultyDesignations(storage).Set(otherSetID, Guid.NewGuid());
            MainDifficulty.Designate(beatmaps, Realm, new MainDifficultyDesignations(storage), getDifficulty(setID, "B"));
            Assert.That(storage.Exists(MainDifficultyDesignations.FILENAME));
            Assert.That(new MainDifficultyDesignations(storage).Get(setID), Is.EqualTo(b));

            // removing only applies to the designated difficulty.
            new MainDifficultyDesignations(storage).Remove(setID, getDifficulty(setID, "A").ID);
            Assert.That(new MainDifficultyDesignations(storage).Get(setID), Is.EqualTo(b));

            // deleted outside of the editor: dropped by the next restore.
            beatmaps.DeleteDifficultyImmediately(getDifficulty(setID, "B"));
            var set = getDifficulty(setID, "A").BeatmapSet!;
            Assert.That(MainDifficulty.RestoreDesignated(beatmaps, Realm, new MainDifficultyDesignations(storage), set), Is.False);
            Assert.That(new MainDifficultyDesignations(storage).Get(setID), Is.Null);
            Assert.That(new MainDifficultyDesignations(storage).Get(otherSetID), Is.Not.Null);
        });

        [Test]
        public void TestDesignationDroppedWithDeletedSet()
        {
            Storage storage = null!;
            Guid setID = default, otherSetID = default;

            AddStep("track deleted sets", () =>
            {
                storage = LocalStorage.GetStorageForDirectory($"designations-{Guid.NewGuid()}");

                Child = new DependencyProvidingContainer
                {
                    CachedDependencies = new (Type, object)[]
                    {
                        (typeof(RealmAccess), Realm),
                        (typeof(Storage), storage),
                    },
                    Child = new LocalBeatmapFiles(),
                };
            });

            AddStep("designate main difficulties", () =>
            {
                setID = importSet("A", "B");
                otherSetID = importSet("C", "D");

                MainDifficulty.Designate(beatmaps, Realm, new MainDifficultyDesignations(storage), getDifficulty(setID, "B"));
                MainDifficulty.Designate(beatmaps, Realm, new MainDifficultyDesignations(storage), getDifficulty(otherSetID, "D"));
            });

            AddStep("delete set", () => beatmaps.Delete(getSet(setID)));
            AddUntilStep("designation removed", () => new MainDifficultyDesignations(storage).Get(setID), () => Is.Null);
            AddAssert("other set kept", () => new MainDifficultyDesignations(storage).Get(otherSetID), () => Is.Not.Null);
        }

        [Test]
        public void TestMainStaysFirstAfterImportingAndDeletingDifficulties() => AddStep("run test", () =>
        {
            Guid setID = importSet("A", "B", "C");
            Guid sourceSetID = importSet("X");
            var designations = createDesignations();

            MainDifficulty.Designate(beatmaps, Realm, designations, getDifficulty(setID, "B"));

            DifficultyImporter.Import(beatmaps, Realm, getDifficulty(setID, "B").BeatmapSet!, getDifficulty(sourceSetID, "X"));
            Assert.That(getSet(setID).Beatmaps.Select(b => b.DifficultyName), Is.EqualTo(new[] { "B", "A", "C", "X" }));
            Assert.That(MainDifficulty.IsMain(getDifficulty(setID, "B")), Is.True);

            DifficultyDeleter.Delete(beatmaps, Realm, getDifficulty(setID, "A"));
            Assert.That(getSet(setID).Beatmaps.Select(b => b.DifficultyName), Is.EqualTo(new[] { "B", "C", "X" }));
            Assert.That(MainDifficulty.IsMain(getDifficulty(setID, "B")), Is.True);
            Assert.That(MainDifficulty.RestoreDesignated(beatmaps, Realm, designations, getDifficulty(setID, "B").BeatmapSet!), Is.False);
        });

        [Test]
        public void TestDesignatedMainSurvivesSaveExportAndImport() => AddStep("run test", () =>
        {
            Guid setID = importSet("A", "B", "C");
            var designations = createDesignations();

            MainDifficulty.Designate(beatmaps, Realm, designations, getDifficulty(setID, "B"));
            MainDifficulty.RestoreDesignated(beatmaps, Realm, designations, save(setID, "B", "B2"));

            using var exported = export(setID);

            using (var zip = new ZipArchive(exported, ZipArchiveMode.Read, true))
                Assert.That(zip.Entries.First(e => e.FullName.EndsWith(".osu", StringComparison.Ordinal)).FullName, Is.EqualTo(osuFilename("B", "B2")));

            exported.Seek(0, SeekOrigin.Begin);

            Realm.Write(r =>
            {
                var original = r.Find<BeatmapSetInfo>(setID)!;
                original.Hash = string.Empty;
                original.DeletePending = true;
            });

            var reimported = beatmaps.Import(new ImportTask(exported, "reimport.osz")).GetResultSafely()!.PerformRead(s => s.Detach());

            Assert.That(reimported.ID, Is.Not.EqualTo(setID));
            Assert.That(reimported.Beatmaps.Select(b => b.DifficultyName), Is.EqualTo(new[] { "B2", "A", "C" }));
            Assert.That(reimported.Metadata.Title, Is.EqualTo("Title B"));
        });

        [TestCase(null)]
        [TestCase("")]
        [TestCase("null")]
        [TestCase("{ not json")]
        [TestCase("[1, 2]")]
        [TestCase("{ \"a\": \"b\" }")]
        public void TestMissingOrCorruptFile(string? content) => AddStep("run test", () =>
        {
            var storage = LocalStorage.GetStorageForDirectory($"designations-{Guid.NewGuid()}");

            if (content != null)
            {
                using var stream = storage.CreateFileSafely(MainDifficultyDesignations.FILENAME);
                stream.Write(Encoding.UTF8.GetBytes(content));
            }

            var designations = new MainDifficultyDesignations(storage);
            Guid setID = Guid.NewGuid(), beatmapID = Guid.NewGuid();

            Assert.That(designations.Get(setID), Is.Null);
            Assert.DoesNotThrow(() => designations.Remove(setID, beatmapID));

            designations.Set(setID, beatmapID);
            Assert.That(new MainDifficultyDesignations(storage).Get(setID), Is.EqualTo(beatmapID));
        });

        [Test]
        public void TestIsMainOnPublishedSet() => AddStep("run test", () =>
        {
            int baseID = randomBaseID();
            Guid setID = importPublishedSet(baseID, ("A", 3), ("B", 1), ("C", 0), ("D", 2));

            Assert.That(MainDifficulty.IsPublished(getSet(setID)), Is.True);

            // the lowest beatmap ID decides, not the order.
            Assert.That(MainDifficulty.IsMain(getDifficulty(setID, "B")), Is.True);
            Assert.That(MainDifficulty.IsMain(getDifficulty(setID, "A")), Is.False);
            Assert.That(MainDifficulty.IsMain(getDifficulty(setID, "C")), Is.False);
            Assert.That(MainDifficulty.IsMain(getDifficulty(setID, "D")), Is.False);
            Assert.That(MainDifficulty.IsFirst(getDifficulty(setID, "A")), Is.True);

            // a difficulty without a beatmap ID is never main, even when first.
            MainDifficulty.Set(beatmaps, Realm, getDifficulty(setID, "C"));
            Assert.That(MainDifficulty.IsFirst(getDifficulty(setID, "C")), Is.True);
            Assert.That(MainDifficulty.IsMain(getDifficulty(setID, "C")), Is.False);
            Assert.That(MainDifficulty.IsMain(getDifficulty(setID, "B")), Is.True);

            // unpublished sets go by order.
            Guid unpublishedID = importSet("X", "Y");
            Assert.That(MainDifficulty.IsPublished(getSet(unpublishedID)), Is.False);
            Assert.That(MainDifficulty.IsMain(getDifficulty(unpublishedID, "X")), Is.True);
            Assert.That(MainDifficulty.IsMain(getDifficulty(unpublishedID, "Y")), Is.False);
        });

        [Test]
        public void TestStaleDesignationOnPublishedSet() => AddStep("run test", () =>
        {
            int baseID = randomBaseID();
            Guid setID = importPublishedSet(baseID, ("A", 1), ("B", 2), ("C", 3));
            var designations = createDesignations();

            // designated before the upload.
            designations.Set(setID, getDifficulty(setID, "C").ID);

            var set = save(setID, "C");
            Assert.That(MainDifficulty.RestoreDesignated(beatmaps, Realm, designations, set), Is.False);
            Assert.That(getSet(setID).Beatmaps.Select(b => b.DifficultyName), Is.EqualTo(new[] { "A", "B", "C" }));
            Assert.That(getSet(setID).Files.Last().Filename, Is.EqualTo(publishedFilename("C")));
            Assert.That(designations.Get(setID), Is.Not.Null);

            Assert.That(MainDifficulty.IsMain(getDifficulty(setID, "A")), Is.True);
            Assert.That(MainDifficulty.IsMain(getDifficulty(setID, "C")), Is.False);

            // the cover can still be moved to another difficulty.
            Assert.That(MainDifficultyCoverExport.Prepare(Realm, LocalStorage, getDifficulty(setID, "B").ID, out string? refusal), Is.Not.Null, refusal);
        });

        [TestCase(true)]
        [TestCase(false)]
        public void TestCoverExport(bool chosenHasID) => AddStep("run test", () =>
        {
            int baseID = randomBaseID();
            Guid setID = importPublishedSet(baseID, ("Hard", 2), ("Easy", 1), ("Dummy", chosenHasID ? 3 : 0), ("Normal", 4));
            var before = getSet(setID);
            var beatmapsBefore = before.Beatmaps.Select(b => (b.ID, b.DifficultyName, b.OnlineID, b.Hash)).ToArray();

            var export = MainDifficultyCoverExport.Prepare(Realm, LocalStorage, getDifficulty(setID, "Dummy").ID, out string? refusal);
            Assert.That(export, Is.Not.Null, refusal);
            Assert.That(export!.Lowest.DifficultyName, Is.EqualTo("Easy"));
            Assert.That(export.NewDifficultyName, Is.EqualTo("Easy (new)"));
            Assert.That(export.NewFilename, Is.EqualTo(publishedFilename("Easy (new)")));

            var exported = new Dictionary<string, byte[]>();
            var order = new List<string>();

            using (var stream = new MemoryStream())
            {
                export.WriteTo(stream);
                stream.Seek(0, SeekOrigin.Begin);

                using var zip = new ZipArchive(stream, ZipArchiveMode.Read);

                foreach (var entry in zip.Entries)
                {
                    using var entryStream = entry.Open();
                    using var memory = new MemoryStream();
                    entryStream.CopyTo(memory);
                    exported[entry.FullName] = memory.ToArray();
                    order.Add(entry.FullName);
                }
            }

            var expectedOrder = before.Files.Select(f => f.Filename).Where(f => f != publishedFilename("Dummy")).Append(publishedFilename("Easy (new)"));
            Assert.That(order, Is.EqualTo(expectedOrder));

            // every other file is unchanged, including the background and audio.
            foreach (var file in before.Files.Where(f => f.Filename != publishedFilename("Easy") && f.Filename != publishedFilename("Dummy")))
                Assert.That(exported[file.Filename], Is.EqualTo(storedBytes(file)), file.Filename);

            Assert.That(exported.Keys, Does.Contain("bg-Dummy.jpg"));
            Assert.That(exported.Keys, Does.Contain("audio.mp3"));

            // the lowest ID holds the chosen difficulty, under the lowest difficulty's name and ID.
            string dummy = publishedOsu(before.Beatmaps.Single(b => b.DifficultyName == "Dummy").Metadata.Tags, "Dummy", chosenHasID ? baseID + 3 : null);
            string expectedTakeover = dummy.Replace("Version: Dummy\r\n", "Version: Easy\r\n");
            expectedTakeover = chosenHasID
                ? expectedTakeover.Replace($"BeatmapID: {baseID + 3}\r\n", $"BeatmapID: {baseID + 1}\r\n")
                : expectedTakeover.Replace("BeatmapSetID:-1\r\n", $"BeatmapSetID:-1\r\nBeatmapID:{baseID + 1}\r\n");

            Assert.That(exported[publishedFilename("Easy")], Is.EqualTo(withBom(expectedTakeover)));

            // the copy of the lowest difficulty has the new name and no ID.
            string easy = publishedOsu(before.Beatmaps.Single(b => b.DifficultyName == "Easy").Metadata.Tags, "Easy", baseID + 1);
            string expectedCopy = easy.Replace("Version: Easy\r\n", "Version: Easy (new)\r\n").Replace($"BeatmapID: {baseID + 1}\r\n", string.Empty);

            Assert.That(exported[publishedFilename("Easy (new)")], Is.EqualTo(withBom(expectedCopy)));

            // written to the exports, under a new name each time.
            string filename = export.Export();
            Assert.That(filename, Does.StartWith("Artist - Title (mapper) (cover)").And.EndWith(".osz"));
            Assert.That(export.ExportStorage.Exists(filename));
            Assert.That(export.Export(), Is.Not.EqualTo(filename));

            // nothing in the database changed.
            var after = getSet(setID);
            Assert.That(after.Hash, Is.EqualTo(before.Hash));
            Assert.That(after.Files.Select(f => (f.Filename, f.File.Hash)), Is.EqualTo(before.Files.Select(f => (f.Filename, f.File.Hash))));
            Assert.That(after.Beatmaps.Select(b => (b.ID, b.DifficultyName, b.OnlineID, b.Hash)), Is.EqualTo(beatmapsBefore));
        });

        [Test]
        public void TestCoverExportRefusals() => AddStep("run test", () =>
        {
            // not uploaded.
            Guid unpublishedID = importSet("A", "B");
            assertRefused(getDifficulty(unpublishedID, "B"), "hasn't been uploaded");

            // already the cover.
            int baseID = randomBaseID();
            Guid setID = importPublishedSet(baseID, ("A", 1), ("B", 2));
            assertRefused(getDifficulty(setID, "A"), "already has the lowest beatmap ID");

            // two difficulties share an ID.
            baseID = randomBaseID();
            setID = importPublishedSet(baseID, ("A", 1), ("B", 2), ("C", 3));
            Guid b = getDifficulty(setID, "B").ID;
            Realm.Write(r => r.Find<BeatmapInfo>(b)!.OnlineID = baseID + 3);
            assertRefused(getDifficulty(setID, "A"), "have the same beatmap ID");

            // a file which isn't named as lazer would name it.
            baseID = randomBaseID();
            setID = importPublishedSet(baseID, new[] { ("A", 1), ("B", 2) }, filenames: new Dictionary<string, string> { ["A"] = "renamed.osu" });
            assertRefused(getDifficulty(setID, "B"), "out of sync");

            // the chosen difficulty's background is missing.
            baseID = randomBaseID();
            setID = importPublishedSet(baseID, new[] { ("A", 1), ("B", 2) }, withoutBackgrounds: new[] { "B" });
            assertRefused(getDifficulty(setID, "B"), "is missing from the set");

            // the name of the copy is taken.
            baseID = randomBaseID();
            setID = importPublishedSet(baseID, ("A", 1), ("B", 2), ("A (new)", 0));
            assertRefused(getDifficulty(setID, "B"), "already has a difficulty named \"A (new)\"");

            // the filename of the copy is taken.
            baseID = randomBaseID();
            setID = importPublishedSet(baseID, new[] { ("A", 1), ("B", 2), ("C", 0) }, filenames: new Dictionary<string, string> { ["C"] = publishedFilename("A (NEW)") });
            assertRefused(getDifficulty(setID, "B"), "already has a file named");
        });

        private void assertRefused(BeatmapInfo chosen, string reason)
        {
            Assert.That(MainDifficultyCoverExport.Prepare(Realm, LocalStorage, chosen.ID, out string? refusal), Is.Null);
            Assert.That(refusal, Does.Contain(reason));
        }

        private static int randomBaseID() => Random.Shared.Next(1_000_000, 100_000_000) * 10;

        private static byte[] withBom(string text) => new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes(text)).ToArray();

        private byte[] storedBytes(RealmNamedFileUsage file)
        {
            using var stream = LocalStorage.GetStorageForDirectory("files").GetStream(file.File.GetStoragePath());
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            return memory.ToArray();
        }

        private static string publishedFilename(string difficultyName) => $"Artist - Title (mapper) [{difficultyName}].osu";

        /// <summary>
        /// The text of a difficulty as uploaded: CRLF line endings, with a space after the colon of Version and BeatmapID only.
        /// </summary>
        private static string publishedOsu(string tag, string difficultyName, int? beatmapID)
            => ($@"osu file format v14

[General]
AudioFilename: audio.mp3
AudioLeadIn: 0
PreviewTime: 1234
SampleSet: Normal
Mode: 3

[Metadata]
Title:Title
TitleUnicode:Title
Artist:Artist
ArtistUnicode:Artist
Creator:mapper
Version: {difficultyName}
Source:
Tags:{tag}
" + (beatmapID != null ? $"BeatmapID: {beatmapID}\n" : string.Empty) + $@"BeatmapSetID:-1

[Difficulty]
HPDrainRate:7
CircleSize:4
OverallDifficulty:8
ApproachRate:5
SliderMultiplier:1.4
SliderTickRate:1

[Events]
0,0,""bg-{difficultyName}.jpg"",0,0

[TimingPoints]
{DifficultyImporterTest.SOURCE_TIMING}

[HitObjects]
{DifficultyImporterTest.SOURCE_OBJECTS}
").ReplaceLineEndings("\r\n");

        private Guid importPublishedSet(int baseID, params (string Name, int IDOffset)[] difficulties) => importPublishedSet(baseID, difficulties, null);

        /// <summary>
        /// Imports a set as uploaded, in the given order: difficulties with an <c>IDOffset</c> above 0 have the beatmap ID <paramref name="baseID"/> + <c>IDOffset</c>,
        /// each with its own background, all in UTF-8 with a byte order mark.
        /// </summary>
        private Guid importPublishedSet(int baseID, (string Name, int IDOffset)[] difficulties, Dictionary<string, string>? filenames = null, string[]? withoutBackgrounds = null)
        {
            string tag = Guid.NewGuid().ToString();
            var entries = new List<(string Name, byte[] Content)>();

            foreach (var (name, offset) in difficulties)
            {
                string filename = filenames?.GetValueOrDefault(name) ?? publishedFilename(name);
                entries.Add((filename, withBom(publishedOsu(tag, name, offset > 0 ? baseID + offset : null))));
            }

            entries.Add(("audio.mp3", Encoding.UTF8.GetBytes("AUDIO")));

            foreach (var (name, _) in difficulties.Where(d => withoutBackgrounds?.Contains(d.Name) != true))
                entries.Add(($"bg-{name}.jpg", Encoding.UTF8.GetBytes($"BACKGROUND {name}")));

            var stream = new MemoryStream();

            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
            {
                foreach (var (name, content) in entries)
                {
                    using var entryStream = zip.CreateEntry(name).Open();
                    entryStream.Write(content);
                }
            }

            stream.Seek(0, SeekOrigin.Begin);

            var set = beatmaps.Import(new ImportTask(stream, $"{tag}.osz")).GetResultSafely()!;
            Assert.That(set.PerformRead(s => s.Beatmaps.Select(b => (b.DifficultyName, b.OnlineID))),
                Is.EqualTo(difficulties.Select(d => (d.Name, d.IDOffset > 0 ? baseID + d.IDOffset : -1))));
            return set.ID;
        }

        private MainDifficultyDesignations createDesignations() => new MainDifficultyDesignations(LocalStorage.GetStorageForDirectory($"designations-{Guid.NewGuid()}"));

        private void assertMain(Guid setID, BeatmapSetInfo detachedSet, string difficultyName, string filename)
        {
            var set = getSet(setID);

            Assert.That(set.Beatmaps.First().DifficultyName, Is.EqualTo(difficultyName));
            Assert.That(set.Files.First().Filename, Is.EqualTo(filename));
            Assert.That(MainDifficulty.IsMain(getDifficulty(setID, difficultyName)), Is.True);

            Assert.That(detachedSet.Beatmaps.First().DifficultyName, Is.EqualTo(difficultyName), "detached set");
            Assert.That(detachedSet.Files.First().Filename, Is.EqualTo(filename), "detached set");
        }

        /// <summary>
        /// Save a difficulty like the editor does, optionally under a new name.
        /// </summary>
        /// <returns>The detached set the difficulty was saved through.</returns>
        private BeatmapSetInfo save(Guid setID, string difficultyName, string? newName = null)
        {
            var working = beatmaps.GetWorkingBeatmap(getDifficulty(setID, difficultyName), true);
            var beatmap = working.Beatmap;

            if (newName != null)
                working.BeatmapInfo.DifficultyName = newName;

            beatmaps.Save(working.BeatmapInfo, beatmap, working.Skin);
            return working.BeatmapInfo.BeatmapSet!;
        }

        private void rename(Guid setID, string difficultyName, string newName) => save(setID, difficultyName, newName);

        private MemoryStream export(Guid setID)
        {
            var stream = new MemoryStream();
            new LegacyBeatmapExporter(LocalStorage).ExportToStream(getSet(setID), stream, null);
            stream.Seek(0, SeekOrigin.Begin);
            return stream;
        }

        /// <summary>
        /// A detached copy of the set, including its files (which detaching the set itself leaves out).
        /// </summary>
        private BeatmapSetInfo getSet(Guid setID) => Realm.Run(r => r.Find<BeatmapSetInfo>(setID)!.Beatmaps.First().Detach().BeatmapSet!);

        private BeatmapInfo getDifficulty(Guid setID, string difficultyName)
        {
            Guid id = Realm.Run(r => r.Find<BeatmapSetInfo>(setID)!.Beatmaps.Single(b => b.DifficultyName == difficultyName).ID);
            return beatmaps.QueryBeatmap(b => b.ID == id)!;
        }

        /// <summary>
        /// The filename of a difficulty imported by <see cref="importSet"/> as <paramref name="name"/>, also when saved with a new difficulty name.
        /// </summary>
        private static string osuFilename(string name, string? difficultyName = null) => $"Artist - Title {name} (mapper) [{difficultyName ?? name}].osu";

        /// <summary>
        /// Imports a set whose difficulties each have their own title, in the given order.
        /// </summary>
        private Guid importSet(params string[] difficultyNames)
        {
            string tag = Guid.NewGuid().ToString();
            var entries = new List<(string Name, string Content)>();

            foreach (string name in difficultyNames)
            {
                entries.Add((osuFilename(name), DifficultyImporterTest.CreateManiaOsu(tag, "Artist", $"Title {name}", "mapper", name,
                    DifficultyImporterTest.SOURCE_TIMING, DifficultyImporterTest.SOURCE_OBJECTS, "audio.mp3", string.Empty)));
            }

            entries.Add(("audio.mp3", "AUDIO"));

            var stream = new MemoryStream();

            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
            {
                foreach (var (name, content) in entries)
                {
                    using var entryStream = zip.CreateEntry(name).Open();
                    entryStream.Write(Encoding.UTF8.GetBytes(content));
                }
            }

            stream.Seek(0, SeekOrigin.Begin);

            var set = beatmaps.Import(new ImportTask(stream, $"{tag}.osz")).GetResultSafely()!;
            Assert.That(set.PerformRead(s => s.Beatmaps.Select(b => b.DifficultyName)), Is.EqualTo(difficultyNames));
            return set.ID;
        }
    }
}

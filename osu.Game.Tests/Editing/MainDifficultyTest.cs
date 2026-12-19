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

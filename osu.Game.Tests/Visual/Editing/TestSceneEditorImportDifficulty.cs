// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Extensions;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.Graphics.UserInterface;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mania;
using osu.Game.Screens.Edit;
using osu.Game.Screens.Edit.Components.Menus;
using osu.Game.Screens.Edit.ImportDifficulty;
using osu.Game.Storyboards;
using osu.Game.Tests.Editing;
using osu.Game.Tests.Resources;
using osuTK.Input;

namespace osu.Game.Tests.Visual.Editing
{
    public partial class TestSceneEditorImportDifficulty : EditorTestScene
    {
        protected override Ruleset CreateEditorRuleset() => new ManiaRuleset();

        protected override bool IsolateSavingFromDatabase => false;

        [Resolved]
        private BeatmapManager beatmapManager { get; set; } = null!;

        protected override WorkingBeatmap CreateWorkingBeatmap(IBeatmap beatmap, Storyboard? storyboard = null) => new DummyWorkingBeatmap(Audio, null);

        private ImportDifficultyOverlay? overlay => Editor.ChildrenOfType<ImportDifficultyOverlay>().SingleOrDefault();

        private IEnumerable<MapPanel> mapPanels => overlay!.ChildrenOfType<MapPanel>();

        private IEnumerable<DifficultyRow> visibleDifficultyRows => overlay!.ChildrenOfType<DifficultyRow>().Where(r => r.Parent!.IsPresent);

        private RoundedButton showMoreButton => overlay!.ChildrenOfType<RoundedButton>().Single();

        public override void SetUpSteps()
        {
            base.SetUpSteps();

            AddStep("make new beatmap unique", () => EditorBeatmap.Metadata.Title = Guid.NewGuid().ToString());
        }

        [Test]
        public void TestImportFromMenu()
        {
            string tag = Guid.NewGuid().ToString();
            Guid editedSetID = Guid.Empty;

            importManiaBeatmap(tag, "Import Artist", "Hard");

            AddStep("set difficulty name", () => EditorBeatmap.BeatmapInfo.DifficultyName = "Original");

            AddStep("open picker", () => Editor.ShowImportDifficultyPicker());
            AddUntilStep("new beatmap must be saved first", () => DialogOverlay.CurrentDialog is SaveRequiredPopupDialog);
            AddStep("confirm save", () => DialogOverlay.CurrentDialog!.PerformOkAction());
            AddStep("store set ID", () => editedSetID = EditorBeatmap.BeatmapInfo.BeatmapSet!.ID);

            AddUntilStep("picker shown", () => overlay?.State.Value == Visibility.Visible);
            search(tag);
            AddUntilStep("single map", () => mapPanels.Count() == 1);
            AddStep("expand map", () => clickMap(0));
            AddUntilStep("single difficulty", () => visibleDifficultyRows.Count() == 1);
            AddStep("select difficulty", () => visibleDifficultyRows.Single().TriggerClick());

            AddUntilStep("switched to imported difficulty", () => Editor.ChildrenOfType<EditorBeatmap>().SingleOrDefault()?.BeatmapInfo.DifficultyName == "Hard");
            AddUntilStep("wait for editor load", () => Editor.ReadyForUse && DialogOverlay.IsLoaded);

            AddAssert("imported difficulty keeps its metadata", () => EditorBeatmap.BeatmapInfo.Metadata.Artist == "Import Artist" && EditorBeatmap.BeatmapInfo.Metadata.Title == "Import Title");
            AddAssert("imported difficulty has objects", () => EditorBeatmap.HitObjects.Count == 5);
            AddAssert("imported into the edited set", () => EditorBeatmap.BeatmapInfo.BeatmapSet!.ID == editedSetID);
            AddAssert("set has both difficulties", () => beatmapManager.QueryBeatmapSet(s => s.ID == editedSetID)!
                                                                       .PerformRead(s => s.Beatmaps.Select(b => b.DifficultyName).OrderBy(n => n).SequenceEqual(new[] { "Hard", "Original" })));
            AddAssert("source set unchanged", () => Realm.Run(r => r.All<BeatmapSetInfo>().AsEnumerable()
                                                                   .Single(s => s.ID != editedSetID && s.Beatmaps.Any(b => b.Metadata.Tags == tag))
                                                                   .Beatmaps.Count == 1));
        }

        [Test]
        public void TestDeleteImportedDifficultyRemovesItsFiles()
        {
            string tag = Guid.NewGuid().ToString();
            Guid editedSetID = Guid.Empty;

            importManiaBeatmap(tag, "Import Artist", "Hard");

            AddStep("set difficulty name", () => EditorBeatmap.BeatmapInfo.DifficultyName = "Original");
            openPicker();
            search(tag);
            AddUntilStep("single map", () => mapPanels.Count() == 1);
            AddStep("expand map", () => clickMap(0));
            AddUntilStep("single difficulty", () => visibleDifficultyRows.Count() == 1);
            AddStep("select difficulty", () => visibleDifficultyRows.Single().TriggerClick());

            AddUntilStep("switched to imported difficulty", () => Editor.ChildrenOfType<EditorBeatmap>().SingleOrDefault()?.BeatmapInfo.DifficultyName == "Hard");
            AddUntilStep("wait for editor load", () => Editor.ReadyForUse && DialogOverlay.IsLoaded);
            AddStep("store set ID", () => editedSetID = EditorBeatmap.BeatmapInfo.BeatmapSet!.ID);
            AddAssert("imported files present", () => getFilenames(editedSetID), () => Is.SupersetOf(DifficultyImporterTest.SourceFiles.Keys));

            AddStep("click File", () => this.ChildrenOfType<EditorMenuBar.DrawableEditorBarMenuItem>().First().TriggerClick());
            AddStep("click delete", () => this.ChildrenOfType<DrawableOsuMenuItem>()
                                              .Single(item => item.ChildrenOfType<SpriteText>().Any(text => text.Text.ToString().StartsWith("Delete", StringComparison.Ordinal)))
                                              .TriggerClick());
            AddUntilStep("wait for dialog", () => DialogOverlay.CurrentDialog is DeleteDifficultyConfirmationDialog);
            AddStep("confirm", () => InputManager.Key(Key.Number1));

            AddUntilStep("switched to original difficulty", () => Editor.ChildrenOfType<EditorBeatmap>().SingleOrDefault()?.BeatmapInfo.DifficultyName == "Original");
            AddAssert("only original difficulty left", () => getFilenames(editedSetID), () => Has.Count.EqualTo(1).And.All.EndsWith(".osu"));
        }

        [Test]
        public void TestPickerExcludesOwnSetAndOtherRulesets()
        {
            string tag = Guid.NewGuid().ToString();
            Guid mixedSetID = Guid.Empty;

            importManiaBeatmap(tag, "Import Artist", "Hard");
            AddStep("import beatmap with mixed rulesets", () => mixedSetID = beatmapManager.Import(new ImportTask(TestResources.GetQuickTestBeatmapForImport())).GetResultSafely()!.ID);

            openPicker();

            AddUntilStep("results loaded", () => mapPanels.Any());
            AddAssert("own set not listed", () => mapPanels.All(p => p.BeatmapSetID != EditorBeatmap.BeatmapInfo.BeatmapSet!.ID));

            search(tag);
            AddUntilStep("other mania set listed", () => mapPanels.Count() == 1);

            search("Soleily Renatus");
            AddUntilStep("mixed set listed", () => mapPanels.SingleOrDefault()?.BeatmapSetID == mixedSetID);
            AddStep("expand mixed set", () => clickMap(0));
            AddAssert("only mania difficulties listed", () =>
            {
                var maniaIDs = Realm.Run(r => r.Find<BeatmapSetInfo>(mixedSetID)!.Beatmaps.Where(b => b.Ruleset.ShortName == "mania").Select(b => b.ID).ToHashSet());
                return maniaIDs.Count > 0 && visibleDifficultyRows.Select(r => r.BeatmapID).ToHashSet().SetEquals(maniaIDs);
            });

            AddStep("close picker", () => overlay!.Hide());
        }

        [Test]
        public void TestExpandOneMapAtATime()
        {
            string tag = Guid.NewGuid().ToString();

            importManiaBeatmap(tag, "Artist A", "Easy", "Normal", "Insane");
            importManiaBeatmap(tag, "Artist B", "Hard");

            openPicker();
            search(tag);

            AddUntilStep("two maps listed", () => mapPanels.Count() == 2);
            AddAssert("nothing expanded", () => mapPanels.All(p => !p.Expanded.Value));
            AddAssert("difficulties not created yet", () => !overlay!.ChildrenOfType<DifficultyRow>().Any());

            AddStep("expand first map", () => clickMap(0));
            AddAssert("all difficulties of first map shown", () => visibleDifficultyRows.Count() == 3);

            AddStep("expand second map", () => clickMap(1));
            AddAssert("first map collapsed", () => !mapPanels.ElementAt(0).Expanded.Value);
            AddAssert("only second map's difficulty shown", () => visibleDifficultyRows.Count() == 1);

            AddStep("collapse second map", () => clickMap(1));
            AddAssert("nothing expanded", () => mapPanels.All(p => !p.Expanded.Value));
            AddAssert("no difficulties shown", () => !visibleDifficultyRows.Any());

            AddStep("close picker", () => overlay!.Hide());
        }

        [Test]
        public void TestSearchByDifficultyName()
        {
            string tag = Guid.NewGuid().ToString();
            Guid? selectedID = null;

            importManiaBeatmap(tag, "Artist A", "Easy", "Normal", "Insane");
            importManiaBeatmap(tag, "Artist B", "Insane", "Hard");

            openPicker();
            AddStep("intercept selection", () => overlay!.Selected = id => selectedID = id);

            search($"{tag} insane");
            AddUntilStep("both maps listed", () => mapPanels.Count() == 2);
            AddAssert("only first map expanded", () => mapPanels.Select(p => p.Expanded.Value).SequenceEqual(new[] { true, false }));
            AddAssert("only matching difficulty shown", () => visibleDifficultyRows.Single().BeatmapID == getBeatmapID(tag, "Artist A", "Insane"));

            AddStep("press enter", () => InputManager.Key(Key.Enter));
            AddAssert("nothing selected with two matches", () => selectedID == null);

            search($"{tag} easy");
            AddUntilStep("single map listed", () => mapPanels.Count() == 1);
            AddAssert("map expanded", () => mapPanels.Single().Expanded.Value);
            AddStep("press enter", () => InputManager.Key(Key.Enter));
            AddAssert("only match selected", () => selectedID == getBeatmapID(tag, "Artist A", "Easy"));

            AddStep("click difficulty", () => visibleDifficultyRows.Single().TriggerClick());
            AddAssert("clicked difficulty selected", () => selectedID == getBeatmapID(tag, "Artist A", "Easy"));

            search($"{tag} artist");
            AddUntilStep("both maps listed", () => mapPanels.Count() == 2);
            AddAssert("nothing expanded when metadata matches", () => mapPanels.All(p => !p.Expanded.Value));
            AddStep("expand first map", () => clickMap(0));
            AddAssert("all difficulties shown", () => visibleDifficultyRows.Count() == 3);

            AddStep("close picker", () => overlay!.Hide());
        }

        [Test]
        public void TestShowMore()
        {
            string tag = Guid.NewGuid().ToString();

            AddStep("add many beatmaps", () => Realm.Write(r =>
            {
                var mania = r.Find<RulesetInfo>("mania")!;

                for (int i = 0; i < ImportDifficultyOverlay.MAPS_PER_PAGE + 5; i++)
                {
                    var beatmap = new BeatmapInfo(mania, new BeatmapDifficulty(), new BeatmapMetadata { Artist = $"Artist {i:000}", Title = "Title", Tags = tag });
                    var set = new BeatmapSetInfo(new[] { beatmap });

                    beatmap.BeatmapSet = set;
                    r.Add(set);
                }
            }));

            openPicker();
            search(tag);

            AddUntilStep("first page shown", () => mapPanels.Count() == ImportDifficultyOverlay.MAPS_PER_PAGE);
            AddAssert("show more visible", () => showMoreButton.IsPresent);
            AddStep("show more", () => showMoreButton.TriggerClick());
            AddAssert("remaining maps shown", () => mapPanels.Count() == ImportDifficultyOverlay.MAPS_PER_PAGE + 5);
            AddAssert("show more hidden", () => !showMoreButton.IsPresent);

            AddStep("close picker", () => overlay!.Hide());
        }

        private void importManiaBeatmap(string tag, string artist, string difficultyName, params string[] additionalDifficultyNames)
        {
            AddStep($"import {artist} beatmap", () =>
            {
                using var stream = DifficultyImporterTest.CreateManiaArchive(tag, artist, "Import Title", "import mapper", difficultyName,
                    DifficultyImporterTest.SourceFiles, DifficultyImporterTest.SOURCE_TIMING, DifficultyImporterTest.SOURCE_OBJECTS,
                    additionalDifficultyNames: additionalDifficultyNames);
                beatmapManager.Import(new ImportTask(stream, $"{Guid.NewGuid()}.osz")).WaitSafely();
            });
        }

        private void openPicker()
        {
            AddStep("save", () => Editor.Save());
            AddStep("open picker", () => Editor.ShowImportDifficultyPicker());
            AddUntilStep("picker shown", () => overlay?.State.Value == Visibility.Visible);
        }

        private void search(string query) => AddStep($"search \"{query}\"", () => overlay!.ChildrenOfType<BasicSearchTextBox>().Single().Current.Value = query);

        private void clickMap(int index) => mapPanels.ElementAt(index).Children.First().TriggerClick();

        private List<string> getFilenames(Guid setID) => Realm.Run(r => r.Find<BeatmapSetInfo>(setID)!.Files.Select(f => f.Filename).ToList());

        private Guid getBeatmapID(string tag, string artist, string difficultyName)
            => Realm.Run(r => r.All<BeatmapInfo>().AsEnumerable().Single(b => b.Metadata.Tags == tag && b.Metadata.Artist == artist && b.DifficultyName == difficultyName).ID);
    }
}

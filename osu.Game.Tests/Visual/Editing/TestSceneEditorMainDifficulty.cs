// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Extensions;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Platform;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.Graphics.UserInterface;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mania;
using osu.Game.Screens.Edit;
using osu.Game.Screens.Edit.Components.Menus;
using osu.Game.Screens.Edit.ImportDifficulty;
using osu.Game.Storyboards;
using osu.Game.Tests.Editing;
using osuTK.Input;

namespace osu.Game.Tests.Visual.Editing
{
    public partial class TestSceneEditorMainDifficulty : EditorTestScene
    {
        protected override Ruleset CreateEditorRuleset() => new ManiaRuleset();

        protected override bool IsolateSavingFromDatabase => false;

        [Resolved]
        private BeatmapManager beatmapManager { get; set; } = null!;

        [Resolved]
        private Storage storage { get; set; } = null!;

        private Guid setID;
        private bool editNewBeatmap;

        protected override WorkingBeatmap CreateWorkingBeatmap(IBeatmap beatmap, Storyboard? storyboard = null)
            => editNewBeatmap
                ? new DummyWorkingBeatmap(Audio, null)
                : beatmapManager.GetWorkingBeatmap(Realm.Run(r => r.Find<BeatmapSetInfo>(setID)!.Beatmaps.Single(b => b.DifficultyName == "Normal").Detach()));

        public override void SetUpSteps()
        {
            editNewBeatmap = false;

            AddStep("import beatmap", () =>
            {
                using var stream = DifficultyImporterTest.CreateManiaArchive(Guid.NewGuid().ToString(), "Artist", "Title", "mapper", "Easy",
                    DifficultyImporterTest.SourceFiles, DifficultyImporterTest.SOURCE_TIMING, DifficultyImporterTest.SOURCE_OBJECTS,
                    additionalDifficultyNames: new[] { "Normal", "Hard" });
                setID = beatmapManager.Import(new ImportTask(stream, $"{Guid.NewGuid()}.osz")).GetResultSafely()!.ID;
            });

            base.SetUpSteps();
        }

        [Test]
        public void TestSetAsMainFromMenu()
        {
            AddAssert("editing second difficulty", () => EditorBeatmap.BeatmapInfo.DifficultyName == "Normal" && firstDifficultyName() == "Easy");

            openFileMenu();
            AddAssert("menu item enabled", () => !menuItem().Action.Disabled);
            AddStep("click set as main", () => drawableMenuItem().TriggerClick());

            AddAssert("first difficulty in set", firstDifficultyName, () => Is.EqualTo("Normal"));
            AddAssert("first .osu file in set", firstOsuFilename, () => Does.EndWith("[Normal].osu"));
            AddAssert("editor's set updated", () => Beatmap.Value.BeatmapSetInfo.Beatmaps.First().DifficultyName == "Normal");
            AddAssert("menu item disabled", () => menuItem().Action.Disabled);

            AddAssert("designation recorded", designatedDifficultyName, () => Is.EqualTo("Normal"));

            AddStep("rename difficulty", () => EditorBeatmap.BeatmapInfo.DifficultyName = "Renamed");
            AddStep("save", () => Editor.Save());
            AddAssert("still first difficulty in set", firstDifficultyName, () => Is.EqualTo("Renamed"));
            AddAssert("still first .osu file in set", firstOsuFilename, () => Does.EndWith("[Renamed].osu"));
            AddAssert("editor's set updated", () => Beatmap.Value.BeatmapSetInfo.Files.First().Filename, () => Does.EndWith("[Renamed].osu"));
            AddAssert("no unsaved changes", () => !Editor.HasUnsavedChanges);
            AddAssert("menu item disabled", () => menuItem().Action.Disabled);

            switchTo("Hard");
            AddAssert("menu item enabled", () => !menuItem().Action.Disabled);
            AddAssert("set still has renamed difficulty first", firstDifficultyName, () => Is.EqualTo("Renamed"));

            AddStep("rename other difficulty", () => EditorBeatmap.BeatmapInfo.DifficultyName = "Hard2");
            AddStep("save", () => Editor.Save());
            AddAssert("other difficulty's file moved to the end", () => lastFilename(), () => Does.EndWith("[Hard2].osu"));
            AddAssert("still first difficulty in set", firstDifficultyName, () => Is.EqualTo("Renamed"));
            AddAssert("still first .osu file in set", firstOsuFilename, () => Does.EndWith("[Renamed].osu"));
            AddAssert("no unsaved changes", () => !Editor.HasUnsavedChanges);

            switchTo("Renamed");
            AddAssert("menu item disabled", () => menuItem().Action.Disabled);
        }

        [Test]
        public void TestSavingWithoutDesignationKeepsUpstreamOrder()
        {
            switchTo("Easy");
            AddAssert("no designation", designatedDifficultyName, () => Is.Null);
            AddAssert("menu item disabled", () => menuItem().Action.Disabled);

            AddStep("rename first difficulty", () => EditorBeatmap.BeatmapInfo.DifficultyName = "Renamed");
            AddStep("save", () => Editor.Save());
            AddAssert("file moved to the end", () => lastFilename(), () => Does.EndWith("[Renamed].osu"));
            AddAssert("first .osu file is another difficulty's", firstOsuFilename, () => Does.EndWith("[Normal].osu"));
            AddAssert("still first difficulty in set", firstDifficultyName, () => Is.EqualTo("Renamed"));
            AddAssert("menu item enabled", () => !menuItem().Action.Disabled);
        }

        [Test]
        public void TestDeletingDesignatedDifficultyRemovesDesignation()
        {
            AddStep("set as main", () => Editor.SetAsMainDifficulty());
            AddAssert("designation recorded", designatedDifficultyName, () => Is.EqualTo("Normal"));

            openFileMenu();
            AddStep("click delete", () => this.ChildrenOfType<DrawableOsuMenuItem>()
                                              .Single(item => item.ChildrenOfType<SpriteText>().Any(text => text.Text.ToString().StartsWith("Delete", StringComparison.Ordinal)))
                                              .TriggerClick());
            AddUntilStep("wait for dialog", () => DialogOverlay.CurrentDialog is DeleteDifficultyConfirmationDialog);
            AddStep("confirm", () => InputManager.Key(Key.Number1));

            AddUntilStep("difficulty deleted", () => Realm.Run(r => r.Find<BeatmapSetInfo>(setID)!.Beatmaps.Count), () => Is.EqualTo(2));
            AddAssert("designation removed", () => new MainDifficultyDesignations(storage).Get(setID), () => Is.Null);
        }

        [Test]
        public void TestNewBeatmapMustBeSavedFirst()
        {
            editNewBeatmap = true;

            AddStep("make new beatmap unique", () => EditorBeatmap.Metadata.Title = Guid.NewGuid().ToString());
            AddAssert("menu item enabled", () => !menuItem().Action.Disabled);
            AddStep("set as main", () => Editor.SetAsMainDifficulty());
            AddUntilStep("new beatmap must be saved first", () => DialogOverlay.CurrentDialog is SaveRequiredPopupDialog);
            AddStep("confirm save", () => DialogOverlay.CurrentDialog!.PerformOkAction());
            AddAssert("set has the difficulty's file", () => Realm.Run(r => r.Find<BeatmapSetInfo>(EditorBeatmap.BeatmapInfo.BeatmapSet!.ID)!.Files.First().Filename),
                () => Does.EndWith(".osu"));
            AddAssert("menu item disabled", () => menuItem().Action.Disabled);
            AddAssert("designation recorded", () => new MainDifficultyDesignations(storage).Get(EditorBeatmap.BeatmapInfo.BeatmapSet!.ID), () => Is.EqualTo(EditorBeatmap.BeatmapInfo.ID));
        }

        private void switchTo(string difficultyName)
        {
            AddStep($"switch to {difficultyName}", () => Editor.SwitchToDifficulty(Beatmap.Value.BeatmapSetInfo.Beatmaps.Single(b => b.DifficultyName == difficultyName)));
            AddUntilStep("wait for switch", () => Editor.ChildrenOfType<EditorBeatmap>().SingleOrDefault()?.BeatmapInfo.DifficultyName == difficultyName && Editor.ReadyForUse);
        }

        private void openFileMenu() => AddStep("click File", () => this.ChildrenOfType<EditorMenuBar.DrawableEditorBarMenuItem>().First().TriggerClick());

        private MenuItem menuItem() => Editor.ChildrenOfType<EditorMenuBar>().Single().Items.First().Items.Single(i => i.Text.Value == "Set as main difficulty");

        private DrawableOsuMenuItem drawableMenuItem() => this.ChildrenOfType<DrawableOsuMenuItem>()
                                                              .Single(item => item.ChildrenOfType<SpriteText>().Any(text => text.Text.ToString() == "Set as main difficulty"));

        private string firstDifficultyName() => Realm.Run(r => r.Find<BeatmapSetInfo>(setID)!.Beatmaps.First().DifficultyName);

        private string firstOsuFilename() => Realm.Run(r => r.Find<BeatmapSetInfo>(setID)!.Files.AsEnumerable().First(f => f.Filename.EndsWith(".osu", StringComparison.Ordinal)).Filename);

        private string? designatedDifficultyName()
        {
            Guid? id = new MainDifficultyDesignations(storage).Get(setID);
            return Realm.Run(r => id == null ? null : r.Find<BeatmapInfo>(id.Value)?.DifficultyName);
        }

        private string lastFilename() => Realm.Run(r => r.Find<BeatmapSetInfo>(setID)!.Files.Last().Filename);
    }
}

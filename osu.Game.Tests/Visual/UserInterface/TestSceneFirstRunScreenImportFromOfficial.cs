// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Screens;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Database;
using osu.Game.Overlays;
using osu.Game.Overlays.Dialog;
using osu.Game.Overlays.FirstRunSetup;
using osu.Game.Overlays.Notifications;
using osu.Game.Overlays.Settings.Sections.Maintenance;

namespace osu.Game.Tests.Visual.UserInterface
{
    /// <summary>
    /// osu!mapping unofficial: the first-run import from the official client (ticket 08), with a fake sync engine.
    /// </summary>
    public partial class TestSceneFirstRunScreenImportFromOfficial : OsuManualInputManagerTestScene
    {
        [Cached]
        private readonly OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Purple);

        [Cached(typeof(IDialogOverlay))]
        private readonly DialogOverlay dialogOverlay = new DialogOverlay();

        [Cached(typeof(IOfficialClientSync))]
        private readonly TestOfficialClientSync sync = new TestOfficialClientSync();

        private readonly Container screenContainer;

        private ScreenImportFromOfficial screen = null!;

        public TestSceneFirstRunScreenImportFromOfficial()
        {
            Children = new Drawable[]
            {
                screenContainer = new Container { RelativeSizeAxes = Axes.Both },
                dialogOverlay,
            };
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            Dependencies.Cache(Realm);
            Dependencies.Cache(config = new OsuConfigManager(LocalStorage));
        }

        private OsuConfigManager config = null!;

        [Cached(typeof(INotificationOverlay))]
        private readonly RecordingNotificationOverlay notifications = new RecordingNotificationOverlay();

        [SetUpSteps]
        public void SetUpSteps()
        {
            AddStep("reset", () =>
            {
                dialogOverlay.CurrentDialog?.Hide();
                sync.Reset();
                Realm.Write(r => r.RemoveAll<BeatmapSetInfo>());
                config.SetValue(OsuSetting.ShowFirstRunSetup, true);
                notifications.Posted.Clear();
            });
        }

        [Test]
        public void TestMapsAddedMeanwhileShowEraseWarning()
        {
            loadScreen();
            AddStep("download a map (e.g. the tutorial)", () => Realm.Write(r => r.Add(new BeatmapSetInfo())));
            clickImport();

            AddUntilStep("erase warning shown", () => dialogOverlay.CurrentDialog is SyncWithOfficialClientDialog);
            AddStep("cancel", () => dialogOverlay.CurrentDialog!.PerformAction<PopupDialogCancelButton>());
            AddUntilStep("button enabled again", () => screen.ImportButton.Enabled.Value);
            AddAssert("nothing prepared", () => sync.PrepareCount, () => Is.Zero);

            clickImport();
            AddUntilStep("erase warning shown", () => dialogOverlay.CurrentDialog is SyncWithOfficialClientDialog { IsLoaded: true });
            AddAssert("settings ticked like the step", () => ((SyncWithOfficialClientDialog)dialogOverlay.CurrentDialog!).ReplaceSettings.Value, () => Is.True);
            AddStep("untick in the warning", () => ((SyncWithOfficialClientDialog)dialogOverlay.CurrentDialog!).ReplaceSettingsCheckbox.TriggerClick());
            AddStep("confirm", () => dialogOverlay.CurrentDialog!.PerformAction<PopupDialogDangerousButton>());
            AddUntilStep("restart dialog shown", () => dialogOverlay.CurrentDialog is OfficialSyncRestartDialog);
            AddAssert("library only", () => sync.LastIncludeSettings, () => Is.False);
            AddAssert("step's tick follows the warning", () => screen.ReplaceSettings.Value, () => Is.False);
            AddStep("cancel the import", () => dialogOverlay.CurrentDialog!.PerformAction<PopupDialogCancelButton>());
        }

        [Test]
        public void TestProtectedSetNeedsNoWarning()
        {
            loadScreen();
            AddStep("intro's protected set", () => Realm.Write(r => r.Add(new BeatmapSetInfo { Protected = true })));
            clickImport();
            AddUntilStep("restart dialog shown", () => dialogOverlay.CurrentDialog is OfficialSyncRestartDialog);
            AddStep("cancel the import", () => dialogOverlay.CurrentDialog!.PerformAction<PopupDialogCancelButton>());
        }

        [Test]
        public void TestLinksTakeLittleSpace()
        {
            loadScreen();
            AddUntilStep("button enabled", () => screen.ImportButton.Enabled.Value);
            AddAssert("says linked", () => statusText(), () => Does.Contain("linked"));
            AddAssert("button imports", () => screen.ImportButton.Text.ToString(), () => Is.EqualTo(ScreenImportFromOfficial.IMPORT_BUTTON_TEXT));
            AddAssert("nothing prepared", () => sync.PrepareCount, () => Is.Zero);
        }

        [Test]
        public void TestCopyShowsSize()
        {
            AddStep("links not possible", () => sync.CheckResult = new OfficialSyncCheckResult(null, NeedsCopy: true, FilesSize: 6_000_000_000, FreeSpace: 120_000_000_000));
            loadScreen();
            AddUntilStep("button enabled", () => screen.ImportButton.Enabled.Value);
            AddAssert("shows copy size and free space", statusText,
                () => Does.Contain("copied")
                          .And.Contain(withoutSpaces(OfficialClientSync.FormatSize(6_000_000_000)))
                          .And.Contain(withoutSpaces(OfficialClientSync.FormatSize(120_000_000_000))));
            AddAssert("button asks to copy", () => screen.ImportButton.Text.ToString(), () => Is.EqualTo(ScreenImportFromOfficial.COPY_BUTTON_TEXT));

            clickImport();
            AddUntilStep("restart dialog shown", () => dialogOverlay.CurrentDialog is OfficialSyncRestartDialog);
            AddAssert("copying allowed", () => sync.LastAllowCopy, () => Is.True);
            AddStep("cancel the import", () => dialogOverlay.CurrentDialog!.PerformAction<PopupDialogCancelButton>());
        }

        [Test]
        public void TestNotPossibleShowsReason()
        {
            AddStep("official client newer", () => sync.CheckResult = OfficialSyncCheckResult.NotPossible(OfficialClientSync.OFFICIAL_CLIENT_NEWER));
            loadScreen();
            AddUntilStep("reason shown", statusText, () => Does.Contain(withoutSpaces(OfficialClientSync.OFFICIAL_CLIENT_NEWER)));
            AddAssert("button disabled", () => screen.ImportButton.Enabled.Value, () => Is.False);
        }

        [Test]
        public void TestImportAsksToRestart()
        {
            loadScreen();
            clickImport();

            AddUntilStep("restart dialog shown", () => dialogOverlay.CurrentDialog is OfficialSyncRestartDialog);
            AddAssert("called the import", () => dialogOverlay.CurrentDialog!.HeaderText.ToString(), () => Is.EqualTo("The import is ready"));
            AddAssert("offers to restart", () => dialogOverlay.CurrentDialog!.Buttons.First().Text.ToString(), () => Is.EqualTo("Restart now"));
            AddAssert("prepared and linked once", () => (sync.PrepareCount, sync.LinkCount), () => Is.EqualTo((1, 1)));
            AddAssert("links, doesn't copy", () => sync.LastAllowCopy, () => Is.False);
            AddAssert("settings imported by default", () => sync.LastIncludeSettings, () => Is.True);

            AddStep("cancel the import", () => dialogOverlay.CurrentDialog!.PerformAction<PopupDialogCancelButton>());
            AddAssert("prepared import removed", () => sync.CancelPendingCount, () => Is.EqualTo(1));
            AddUntilStep("button enabled again", () => screen.ImportButton.Enabled.Value);
            AddAssert("says cancelled", statusText, () => Does.Contain("cancelled"));
        }

        [Test]
        public void TestUntickedImportsLibraryOnly()
        {
            loadScreen();
            AddAssert("ticked by default", () => screen.ReplaceSettings.Value, () => Is.True);
            AddStep("untick \"also import settings\"", () => screen.ReplaceSettingsCheckbox.TriggerClick());
            clickImport();
            AddUntilStep("restart dialog shown", () => dialogOverlay.CurrentDialog is OfficialSyncRestartDialog);
            AddAssert("library only", () => sync.LastIncludeSettings, () => Is.False);
            AddStep("cancel the import", () => dialogOverlay.CurrentDialog!.PerformAction<PopupDialogCancelButton>());
        }

        [Test]
        public void TestRestartMarksSetupDone()
        {
            loadScreen();
            clickImport();
            AddUntilStep("restart dialog shown", () => dialogOverlay.CurrentDialog is OfficialSyncRestartDialog);
            AddAssert("setup not done yet", () => config.Get<bool>(OsuSetting.ShowFirstRunSetup), () => Is.True);

            AddStep("restart now", () => dialogOverlay.CurrentDialog!.PerformAction<PopupDialogOkButton>());
            AddAssert("exited", () => sync.ExitCount, () => Is.EqualTo(1));
            AddAssert("setup done", () => config.Get<bool>(OsuSetting.ShowFirstRunSetup), () => Is.False);
        }

        [Test]
        public void TestCancelFromNotificationMarksSetupPendingAgain()
        {
            loadScreen();
            clickImport();
            AddUntilStep("restart dialog shown", () => dialogOverlay.CurrentDialog is OfficialSyncRestartDialog);
            AddStep("restart now", () => dialogOverlay.CurrentDialog!.PerformAction<PopupDialogOkButton>());
            AddAssert("setup done", () => config.Get<bool>(OsuSetting.ShowFirstRunSetup), () => Is.False);

            // The user stopped the exit in the main menu, then cancels the import from the notification.
            AddStep("cancel from notification", () => notifications.Posted.Single().Activated!.Invoke());
            AddAssert("import removed", () => sync.CancelPendingCount, () => Is.EqualTo(1));
            AddAssert("setup pending again", () => config.Get<bool>(OsuSetting.ShowFirstRunSetup), () => Is.True);
        }

        [Test]
        public void TestCancelLeavesSetupPending()
        {
            loadScreen();
            clickImport();
            AddUntilStep("restart dialog shown", () => dialogOverlay.CurrentDialog is OfficialSyncRestartDialog);
            AddStep("cancel the import", () => dialogOverlay.CurrentDialog!.PerformAction<PopupDialogCancelButton>());
            AddAssert("not exited", () => sync.ExitCount, () => Is.Zero);
            AddAssert("setup still pending", () => config.Get<bool>(OsuSetting.ShowFirstRunSetup), () => Is.True);
        }

        [Test]
        public void TestCopyCheckFailedAsksToCloseOfficialClient()
        {
            AddStep("copy check fails", () => sync.PrepareStatus = OfficialSyncPreparationStatus.CopyCheckFailed);
            loadScreen();
            clickImport();

            AddUntilStep("close official client dialog shown", () => dialogOverlay.CurrentDialog is CloseOfficialClientDialog);
            AddAssert("nothing linked", () => sync.LinkCount, () => Is.Zero);

            AddStep("copy check passes", () => sync.PrepareStatus = OfficialSyncPreparationStatus.Ready);
            AddStep("retry", () => dialogOverlay.CurrentDialog!.PerformAction<PopupDialogOkButton>());
            AddUntilStep("restart dialog shown", () => dialogOverlay.CurrentDialog is OfficialSyncRestartDialog);
            AddAssert("prepared twice, linked once", () => (sync.PrepareCount, sync.LinkCount), () => Is.EqualTo((2, 1)));
            AddStep("cancel the import", () => dialogOverlay.CurrentDialog!.PerformAction<PopupDialogCancelButton>());
        }

        [Test]
        public void TestCopyCheckFailedCancel()
        {
            AddStep("copy check fails", () => sync.PrepareStatus = OfficialSyncPreparationStatus.CopyCheckFailed);
            loadScreen();
            clickImport();

            AddUntilStep("close official client dialog shown", () => dialogOverlay.CurrentDialog is CloseOfficialClientDialog);
            AddStep("cancel", () => dialogOverlay.CurrentDialog!.PerformAction<PopupDialogCancelButton>());
            AddUntilStep("button enabled again", () => screen.ImportButton.Enabled.Value);
            AddAssert("prepared once, nothing linked", () => (sync.PrepareCount, sync.LinkCount), () => Is.EqualTo((1, 0)));
        }

        [Test]
        public void TestLinksFailWhenImportingAsksToCopy()
        {
            AddStep("links stop working", () =>
            {
                sync.CheckResult = new OfficialSyncCheckResult(null, FilesSize: 1000, FreeSpace: 5000);
                sync.LinkStatus = OfficialSyncLinkStatus.CopyNotAllowed;
            });
            loadScreen();
            clickImport();

            AddUntilStep("button asks to copy", () => screen.ImportButton.Text.ToString(), () => Is.EqualTo(ScreenImportFromOfficial.COPY_BUTTON_TEXT));
            AddUntilStep("button enabled again", () => screen.ImportButton.Enabled.Value);
            AddAssert("no dialog", () => dialogOverlay.CurrentDialog, () => Is.Null);
            AddAssert("prepared import removed", () => sync.CancelPendingCount, () => Is.EqualTo(1));

            clickImport();
            AddUntilStep("restart dialog shown", () => dialogOverlay.CurrentDialog is OfficialSyncRestartDialog);
            AddAssert("copying allowed", () => sync.LastAllowCopy, () => Is.True);
            AddStep("cancel the import", () => dialogOverlay.CurrentDialog!.PerformAction<PopupDialogCancelButton>());
        }

        [Test]
        public void TestOfficialNewerWhenPreparing()
        {
            AddStep("official client updated meanwhile", () => sync.PrepareStatus = OfficialSyncPreparationStatus.OfficialNewer);
            loadScreen();
            clickImport();

            AddUntilStep("reason shown", statusText, () => Does.Contain(withoutSpaces(OfficialClientSync.OFFICIAL_CLIENT_NEWER)));
            AddAssert("button disabled", () => screen.ImportButton.Enabled.Value, () => Is.False);
            AddAssert("nothing linked", () => sync.LinkCount, () => Is.Zero);
        }

        private void loadScreen()
        {
            AddStep("load screen", () => screenContainer.Child = new ScreenStack(screen = new ScreenImportFromOfficial()));
            AddUntilStep("wait for load", () => screen.IsLoaded);
        }

        private void clickImport()
        {
            AddUntilStep("button enabled", () => screen.ImportButton.Enabled.Value);
            AddStep("click import", () => screen.ImportButton.TriggerClick());
        }

        /// <summary>
        /// The text flow splits words and spaces into separate sprites: compare without spaces.
        /// </summary>
        private string statusText() => withoutSpaces(string.Concat(screen.StatusText.ChildrenOfType<SpriteText>().Select(s => s.Text.ToString())));

        private static string withoutSpaces(string text) => text.Replace(" ", string.Empty);

        private class RecordingNotificationOverlay : TestSceneFirstRunSetupOverlay.TestNotificationOverlay
        {
            public readonly List<Notification> Posted = new List<Notification>();

            public override void Post(Notification notification) => Posted.Add(notification);
        }
    }
}

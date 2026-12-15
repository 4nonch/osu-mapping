// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Testing;
using osu.Game.Database;
using osu.Game.Overlays;
using osu.Game.Overlays.Dialog;
using osu.Game.Overlays.Settings.Sections.Maintenance;

namespace osu.Game.Tests.Visual.Settings
{
    /// <summary>
    /// osu!mapping unofficial: the "Synchronize with Official osu!lazer client" button and its dialogs, with a fake sync engine.
    /// </summary>
    public partial class TestSceneSyncWithOfficialClientDialog : OsuTestScene
    {
        [Cached(typeof(IDialogOverlay))]
        private readonly DialogOverlay dialogOverlay = new DialogOverlay();

        [Cached(typeof(IOfficialClientSync))]
        private readonly FakeSync sync = new FakeSync();

        private readonly Container settingsContainer;

        private OfficialClientSyncSettings settings = null!;

        public TestSceneSyncWithOfficialClientDialog()
        {
            Children = new Drawable[]
            {
                settingsContainer = new Container
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Width = 400,
                    AutoSizeAxes = Axes.Y,
                },
                dialogOverlay,
            };
        }

        [SetUpSteps]
        public void SetUpSteps()
        {
            AddStep("create settings", () =>
            {
                dialogOverlay.CurrentDialog?.Hide();
                sync.Reset();
                settingsContainer.Child = settings = new OfficialClientSyncSettings();
            });
            AddUntilStep("wait for load", () => settings.IsLoaded);
        }

        [Test]
        public void TestWarningDialog()
        {
            AddStep("show warning", () => dialogOverlay.Push(new SyncWithOfficialClientDialog(new OfficialSyncCheckResult(null), () => { })));
            AddUntilStep("warning shown", () => dialogOverlay.CurrentDialog is SyncWithOfficialClientDialog { IsLoaded: true });
            AddAssert("bold parts are bold", () => boldText(currentWarning()), () => Is.EqualTo("replaceseverythinginthisclienterased"));
            AddAssert("confirm button is dangerous", () => dialogOverlay.CurrentDialog!.Buttons.First() is PopupDialogDangerousButton);
            AddAssert("no copy size", () => !allText(currentWarning()).Contains("copied", StringComparison.Ordinal));
        }

        [Test]
        public void TestWarningDialogWithCopy()
        {
            AddStep("show warning", () => dialogOverlay.Push(new SyncWithOfficialClientDialog(
                new OfficialSyncCheckResult(null, NeedsCopy: true, FilesSize: 6_000_000_000, FreeSpace: 120_000_000_000), () => { })));
            AddUntilStep("warning shown", () => dialogOverlay.CurrentDialog is SyncWithOfficialClientDialog { IsLoaded: true });
            AddAssert("shows copy size and free space", () => allText(currentWarning()),
                () => Does.Contain("copied")
                      .And.Contain(withoutSpaces(OfficialClientSync.FormatSize(6_000_000_000)))
                      .And.Contain(withoutSpaces(OfficialClientSync.FormatSize(120_000_000_000))));
            AddAssert("confirm asks to copy", () => dialogOverlay.CurrentDialog!.Buttons.First().Text.ToString(), () => Does.Contain("Copy"));
        }

        [Test]
        public void TestCancelChangesNothing()
        {
            clickSyncButton();
            AddUntilStep("warning shown", () => dialogOverlay.CurrentDialog is SyncWithOfficialClientDialog);
            AddStep("cancel", () => dialogOverlay.CurrentDialog!.PerformAction<PopupDialogCancelButton>());
            AddUntilStep("no dialog", () => dialogOverlay.CurrentDialog == null);
            AddAssert("nothing prepared or linked", () => sync.PrepareCount + sync.LinkCount, () => Is.Zero);
            AddUntilStep("button enabled again", () => settings.SyncButton.Enabled.Value);
        }

        [Test]
        public void TestConfirmPreparesLinksAndAsksToRestart()
        {
            clickSyncButton();
            AddUntilStep("warning shown", () => dialogOverlay.CurrentDialog is SyncWithOfficialClientDialog);
            AddStep("confirm", () => dialogOverlay.CurrentDialog!.PerformAction<PopupDialogDangerousButton>());

            AddUntilStep("restart dialog shown", () => dialogOverlay.CurrentDialog is OfficialSyncRestartDialog);
            AddAssert("offers to restart", () => dialogOverlay.CurrentDialog!.Buttons.First().Text.ToString(), () => Is.EqualTo("Restart now"));
            AddAssert("prepared and linked once", () => (sync.PrepareCount, sync.LinkCount), () => Is.EqualTo((1, 1)));
            AddAssert("links, doesn't copy", () => sync.LastAllowCopy, () => Is.False);

            AddStep("cancel the sync", () => dialogOverlay.CurrentDialog!.PerformAction<PopupDialogCancelButton>());
            AddAssert("prepared sync removed", () => sync.CancelPendingCount, () => Is.EqualTo(1));
        }

        [Test]
        public void TestAsksToStartAgainWhenRestartIsNotPossible()
        {
            AddStep("no restart possible", () => sync.CanRestart = false);
            clickSyncButton();
            AddUntilStep("warning shown", () => dialogOverlay.CurrentDialog is SyncWithOfficialClientDialog);
            AddStep("confirm", () => dialogOverlay.CurrentDialog!.PerformAction<PopupDialogDangerousButton>());
            AddUntilStep("restart dialog shown", () => dialogOverlay.CurrentDialog is OfficialSyncRestartDialog);
            AddAssert("offers to exit", () => dialogOverlay.CurrentDialog!.Buttons.First().Text.ToString(), () => Is.EqualTo("Exit now"));
            AddStep("cancel the sync", () => dialogOverlay.CurrentDialog!.PerformAction<PopupDialogCancelButton>());
        }

        [Test]
        public void TestConfirmWithCopyAllowsCopying()
        {
            AddStep("links not possible", () => sync.CheckResult = new OfficialSyncCheckResult(null, NeedsCopy: true, FilesSize: 1000, FreeSpace: 5000));
            clickSyncButton();
            AddUntilStep("warning shown", () => dialogOverlay.CurrentDialog is SyncWithOfficialClientDialog);
            AddStep("confirm", () => dialogOverlay.CurrentDialog!.PerformAction<PopupDialogDangerousButton>());
            AddUntilStep("restart dialog shown", () => dialogOverlay.CurrentDialog is OfficialSyncRestartDialog);
            AddAssert("copying allowed", () => sync.LastAllowCopy, () => Is.True);
        }

        [Test]
        public void TestNotPossibleShowsReasonInsteadOfWarning()
        {
            AddStep("official client newer", () => sync.CheckResult = OfficialSyncCheckResult.NotPossible(OfficialClientSync.OFFICIAL_CLIENT_NEWER));
            clickSyncButton();
            AddUntilStep("reason shown", () => dialogOverlay.CurrentDialog is OfficialSyncNotPossibleDialog);
            AddAssert("reason is the check's", () => dialogOverlay.CurrentDialog!.BodyText.ToString(), () => Is.EqualTo(OfficialClientSync.OFFICIAL_CLIENT_NEWER));
            AddStep("close", () => dialogOverlay.CurrentDialog!.PerformAction<PopupDialogCancelButton>());
            AddAssert("nothing prepared", () => sync.PrepareCount, () => Is.Zero);
        }

        [Test]
        public void TestCopyCheckFailedAsksToCloseOfficialClient()
        {
            AddStep("copy check fails", () => sync.PrepareStatus = OfficialSyncPreparationStatus.CopyCheckFailed);
            clickSyncButton();
            AddUntilStep("warning shown", () => dialogOverlay.CurrentDialog is SyncWithOfficialClientDialog);
            AddStep("confirm", () => dialogOverlay.CurrentDialog!.PerformAction<PopupDialogDangerousButton>());
            AddUntilStep("close official client dialog shown", () => dialogOverlay.CurrentDialog is CloseOfficialClientDialog);
            AddAssert("header", () => dialogOverlay.CurrentDialog!.HeaderText.ToString(), () => Is.EqualTo(CloseOfficialClientDialog.HEADER));
            AddAssert("nothing linked", () => sync.LinkCount, () => Is.Zero);

            AddStep("copy check passes", () => sync.PrepareStatus = OfficialSyncPreparationStatus.Ready);
            AddStep("retry", () => dialogOverlay.CurrentDialog!.PerformAction<PopupDialogOkButton>());
            AddUntilStep("restart dialog shown", () => dialogOverlay.CurrentDialog is OfficialSyncRestartDialog);
            AddAssert("prepared twice, linked once", () => (sync.PrepareCount, sync.LinkCount), () => Is.EqualTo((2, 1)));
            AddStep("cancel the sync", () => dialogOverlay.CurrentDialog!.PerformAction<PopupDialogCancelButton>());
        }

        [Test]
        public void TestCopyCheckFailedCancel()
        {
            AddStep("copy check fails", () => sync.PrepareStatus = OfficialSyncPreparationStatus.CopyCheckFailed);
            clickSyncButton();
            AddUntilStep("warning shown", () => dialogOverlay.CurrentDialog is SyncWithOfficialClientDialog);
            AddStep("confirm", () => dialogOverlay.CurrentDialog!.PerformAction<PopupDialogDangerousButton>());
            AddUntilStep("close official client dialog shown", () => dialogOverlay.CurrentDialog is CloseOfficialClientDialog);
            AddStep("cancel", () => dialogOverlay.CurrentDialog!.PerformAction<PopupDialogCancelButton>());
            AddUntilStep("no dialog", () => dialogOverlay.CurrentDialog == null);
            AddAssert("prepared once, nothing linked", () => (sync.PrepareCount, sync.LinkCount), () => Is.EqualTo((1, 0)));
            AddUntilStep("button enabled again", () => settings.SyncButton.Enabled.Value);
        }

        [Test]
        public void TestOfficialNewerWhenPreparing()
        {
            AddStep("official client updated meanwhile", () => sync.PrepareStatus = OfficialSyncPreparationStatus.OfficialNewer);
            clickSyncButton();
            AddUntilStep("warning shown", () => dialogOverlay.CurrentDialog is SyncWithOfficialClientDialog);
            AddStep("confirm", () => dialogOverlay.CurrentDialog!.PerformAction<PopupDialogDangerousButton>());
            AddUntilStep("reason shown", () => dialogOverlay.CurrentDialog is OfficialSyncNotPossibleDialog);
            AddAssert("nothing linked", () => sync.LinkCount, () => Is.Zero);
        }

        private void clickSyncButton()
        {
            AddUntilStep("button enabled", () => settings.SyncButton.Enabled.Value);
            AddStep("click sync button", () => settings.SyncButton.TriggerClick());
        }

        private SpriteText[] currentWarning() => ((SyncWithOfficialClientDialog)dialogOverlay.CurrentDialog!).Warning.ChildrenOfType<SpriteText>().ToArray();

        private static string boldText(SpriteText[] texts)
            => withoutSpaces(string.Concat(texts.Where(s => s.Font.Weight == "Bold").Select(s => s.Text.ToString())));

        /// <summary>
        /// The text flow splits words and spaces into separate sprites: compare without spaces.
        /// </summary>
        private static string allText(SpriteText[] texts) => withoutSpaces(string.Concat(texts.Select(s => s.Text.ToString())));

        private static string withoutSpaces(string text) => text.Replace(" ", string.Empty);

        private class FakeSync : IOfficialClientSync
        {
            public OfficialSyncCheckResult CheckResult { get; set; } = new OfficialSyncCheckResult(null);
            public OfficialSyncPreparationStatus PrepareStatus { get; set; }
            public bool CanRestart { get; set; }

            public int PrepareCount;
            public int LinkCount;
            public int CancelPendingCount;
            public bool? LastAllowCopy;

            public void Reset()
            {
                CheckResult = new OfficialSyncCheckResult(null);
                PrepareStatus = OfficialSyncPreparationStatus.Ready;
                CanRestart = true;
                PrepareCount = LinkCount = CancelPendingCount = 0;
                LastAllowCopy = null;
            }

            public OfficialSyncCheckResult Check(CancellationToken cancellationToken) => CheckResult;

            public OfficialSyncPreparationResult Prepare(CancellationToken cancellationToken)
            {
                Interlocked.Increment(ref PrepareCount);
                return new OfficialSyncPreparationResult(PrepareStatus);
            }

            public OfficialSyncLinkResult Link(bool allowCopy, IProgress<OfficialSyncLinkProgress> progress, CancellationToken cancellationToken)
            {
                Interlocked.Increment(ref LinkCount);
                LastAllowCopy = allowCopy;
                progress.Report(new OfficialSyncLinkProgress(1, 1, 1, 1));
                return new OfficialSyncLinkResult(OfficialSyncLinkStatus.Done, Linked: 1);
            }

            public void CancelPending() => Interlocked.Increment(ref CancelPendingCount);

            /// <summary>
            /// Never queues a real restart: that would start the test host again when it exits.
            /// </summary>
            public bool PrepareRestart(OsuGameBase game) => CanRestart;
        }
    }
}

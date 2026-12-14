// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using osu.Framework.Bindables;
using osu.Framework.Graphics.Containers;
using osu.Framework.Testing;
using osu.Game.Configuration;
using osu.Game.Overlays;
using osu.Game.Overlays.Dialog;
using osu.Game.Overlays.Notifications;
using osu.Game.Tests.Visual;
using osu.Game.Updater;

namespace osu.Game.Tests.NonVisual
{
    /// <summary>
    /// osu!mapping unofficial: a found update is only offered. Nothing downloads until "Update" is chosen in the dialog.
    /// </summary>
    [HeadlessTest]
    public partial class TestSceneMappingUpdateManager : OsuTestScene
    {
        private const string version = @"2026.1229.0-lazer-mapping.1";
        private const string newer_version = @"2026.1229.0-lazer-mapping.2";

        private RecordingNotificationOverlay notifications = null!;
        private DialogOverlay dialogOverlay = null!;
        private TestMappingUpdateManager manager = null!;
        private OsuConfigManager config = null!;

        [SetUpSteps]
        public void SetUpSteps()
        {
            AddStep("add manager", () =>
            {
                notifications = new RecordingNotificationOverlay();
                dialogOverlay = new DialogOverlay();

                Child = new DependencyProvidingContainer
                {
                    RelativeSizeAxes = Framework.Graphics.Axes.Both,
                    CachedDependencies =
                    [
                        (typeof(INotificationOverlay), notifications),
                        (typeof(IDialogOverlay), dialogOverlay),
                        (typeof(OsuConfigManager), config = new OsuConfigManager(LocalStorage)),
                    ],
                    Children = new Framework.Graphics.Drawable[]
                    {
                        manager = new TestMappingUpdateManager(),
                        dialogOverlay,
                    }
                };
            });
            AddUntilStep("wait for load", () => manager.IsLoaded && dialogOverlay.IsLoaded);
        }

        [TearDownSteps]
        public void TearDownSteps()
        {
            AddStep("dispose config manager", () => config.Dispose());
        }

        [Test]
        public void TestNotificationPostedOncePerVersion()
        {
            AddStep("offer update", () => manager.Offer(version));
            AddAssert("one notification", () => notifications.Offers.Count, () => Is.EqualTo(1));
            AddAssert("notification text", () => notifications.Offers[0].Text.ToString(), () => Is.EqualTo($"{OsuGameBase.GAME_NAME} {version} is available."));
            AddAssert("no dialog", () => dialogOverlay.CurrentDialog, () => Is.Null);

            AddStep("offer same update again", () => manager.Offer(version));
            AddAssert("still one notification", () => notifications.Offers.Count, () => Is.EqualTo(1));

            AddStep("offer newer update", () => manager.Offer(newer_version));
            AddAssert("two notifications", () => notifications.Offers.Count, () => Is.EqualTo(2));
            AddAssert("nothing downloaded", () => manager.Downloads, () => Is.Empty);
        }

        [Test]
        public void TestOnlyUpdateButtonDownloads()
        {
            AddStep("offer update", () => manager.Offer(version));

            AddStep("click notification", () => notifications.Offers[0].Activated!.Invoke());
            AddUntilStep("dialog shown", () => dialogOverlay.CurrentDialog is MappingUpdateDialog);
            AddStep("choose not now", () => clickButton("Not now"));
            AddUntilStep("dialog closed", () => dialogOverlay.CurrentDialog, () => Is.Null);
            AddAssert("nothing downloaded", () => manager.Downloads, () => Is.Empty);

            AddStep("show dialog", () => manager.ShowUpdateDialog());
            AddUntilStep("dialog shown", () => dialogOverlay.CurrentDialog is MappingUpdateDialog);
            AddStep("choose open release page", () => clickButton("Open release page"));
            AddUntilStep("dialog closed", () => dialogOverlay.CurrentDialog, () => Is.Null);
            AddAssert("nothing downloaded", () => manager.Downloads, () => Is.Empty);

            AddStep("show dialog", () => manager.ShowUpdateDialog());
            AddUntilStep("dialog shown", () => dialogOverlay.CurrentDialog is MappingUpdateDialog);
            AddStep("choose update", () => clickButton("Update"));
            AddUntilStep("downloaded once", () => manager.Downloads, () => Is.EqualTo(new[] { version }));
        }

        [Test]
        public void TestNoDialogWithoutOffer()
        {
            AddAssert("no dialog to show", () => !manager.ShowUpdateDialog());
            AddAssert("no notification", () => notifications.Offers, () => Is.Empty);
        }

        private void clickButton(string text) =>
            dialogOverlay.CurrentDialog!.ChildrenOfType<PopupDialogButton>().Single(b => b.Text.ToString() == text).TriggerClick();

        private partial class TestMappingUpdateManager : MappingUpdateManager
        {
            public readonly List<string> Downloads = new List<string>();

            public void Offer(string offeredVersion) => OfferUpdate(offeredVersion, () =>
            {
                Downloads.Add(offeredVersion);
                return Task.CompletedTask;
            });
        }

        private partial class RecordingNotificationOverlay : CompositeDrawable, INotificationOverlay
        {
            /// <summary>
            /// The base update manager also posts other notifications, such as "not an official build".
            /// </summary>
            public List<MappingUpdateAvailableNotification> Offers => posted.OfType<MappingUpdateAvailableNotification>().ToList();

            private readonly List<Notification> posted = new List<Notification>();

            public void Post(Notification notification) => posted.Add(notification);

            public IBindable<int> UnreadCount { get; } = new Bindable<int>();

            public IEnumerable<Notification> AllNotifications => posted;
        }
    }
}

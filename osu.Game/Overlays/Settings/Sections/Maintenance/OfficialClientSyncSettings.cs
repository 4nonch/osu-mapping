// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Extensions;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Localisation;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Game.Database;
using osu.Game.Overlays.Dialog;
using osu.Game.Overlays.Notifications;

namespace osu.Game.Overlays.Settings.Sections.Maintenance
{
    /// <summary>
    /// osu!mapping unofficial: Settings → Maintenance → "Synchronize with Official osu!lazer client".
    /// Check → warning dialog ("Also replace settings", unticked by default) → prepare and link (ticket 06, <see cref="OfficialSyncFlow"/>) → restart,
    /// where the sync is applied.
    /// </summary>
    public partial class OfficialClientSyncSettings : SettingsSubsection
    {
        public const string BUTTON_TEXT = "Synchronize with Official osu!lazer client";

        protected override LocalisableString Header => "Official osu!lazer client";

        public SettingsButtonV2 SyncButton { get; private set; } = null!;

        [Resolved]
        private OsuGameBase game { get; set; } = null!;

        [Resolved]
        private IDialogOverlay? dialogOverlay { get; set; }

        [Resolved]
        private INotificationOverlay? notifications { get; set; }

        /// <summary>
        /// Tests cache a fake; the game uses the real engine.
        /// </summary>
        [Resolved]
        private IOfficialClientSync? cachedSync { get; set; }

        private IOfficialClientSync sync = null!;

        private readonly CancellationTokenSource cancellationSource = new CancellationTokenSource();

        [BackgroundDependencyLoader]
        private void load(GameHost host, Storage storage, RealmAccess realm)
        {
            sync = cachedSync ?? new OfficialClientSync(host, storage, realm);

            Add(SyncButton = new DangerousSettingsButtonV2
            {
                Text = BUTTON_TEXT,
                TooltipText = "Replaces this client's library with the official client's.",
                Keywords = new[] { "official", "lazer", "import", "sync", "library" },
                Action = check,
            });
        }

        private void check()
        {
            SyncButton.Enabled.Value = false;

            var notification = new ProgressNotification
            {
                Text = "Checking the official osu!lazer client...",
                State = ProgressNotificationState.Active,
            };
            notifications?.Post(notification);

            var token = CancellationTokenSource.CreateLinkedTokenSource(cancellationSource.Token, notification.CancellationToken).Token;

            Task.Run(() => sync.Check(token), token).ContinueWith(t => Schedule(() =>
            {
                notification.CompleteSilently();

                if (t.IsCanceled)
                {
                    finish();
                    return;
                }

                if (t.Exception != null)
                {
                    fail("The official osu!lazer client couldn't be checked.", t.Exception);
                    return;
                }

                var result = t.GetResultSafely();

                if (!result.IsPossible)
                {
                    showNotPossible(result.NotPossibleReason!);
                    return;
                }

                pushDialog(new SyncWithOfficialClientDialog(result, replaceSettings => run(result, replaceSettings), finish));
            }), CancellationToken.None);
        }

        /// <summary>
        /// Prepares the sync and links the files, then restarts. Called again by Retry.
        /// </summary>
        private void run(OfficialSyncCheckResult check, bool replaceSettings)
        {
            var notification = new ProgressNotification
            {
                Text = "Synchronizing with the official osu!lazer client...",
                State = ProgressNotificationState.Active,
            };
            notifications?.Post(notification);

            var token = CancellationTokenSource.CreateLinkedTokenSource(cancellationSource.Token, notification.CancellationToken).Token;

            OfficialSyncFlow.RunAsync(sync, check.NeedsCopy, replaceSettings, new NotificationProgress(notification), token).ContinueWith(t => Schedule(() =>
            {
                notification.CompleteSilently();

                var result = t.GetResultSafely();

                switch (result.Status)
                {
                    case OfficialSyncRunStatus.Ready:
                        pushDialog(OfficialSyncFlow.CreateRestartDialog(game, sync, notifications, false, finish, finish));
                        return;

                    case OfficialSyncRunStatus.Cancelled:
                        finish();
                        return;

                    case OfficialSyncRunStatus.CloseOfficialClient:
                        pushDialog(new CloseOfficialClientDialog(() => run(check, replaceSettings), finish));
                        return;

                    case OfficialSyncRunStatus.NotPossible:
                        showNotPossible(result.Message!);
                        return;

                    case OfficialSyncRunStatus.NeedsCopy:
                        // Links worked when checked, but not now: ask about copying, with the same warning.
                        pushDialog(new SyncWithOfficialClientDialog(check with { NeedsCopy = true }, settings => run(check with { NeedsCopy = true }, settings), finish,
                            replaceSettings));
                        return;

                    default:
                        fail(result.Message!, result.Exception);
                        return;
                }
            }), CancellationToken.None);
        }

        private void showNotPossible(string reason)
        {
            pushDialog(new OfficialSyncNotPossibleDialog(reason));
            finish();
        }

        private void fail(string message, Exception? exception)
        {
            if (exception != null)
                Logger.Error(exception, message, LoggingTarget.Database);
            else
                Logger.Log(message, LoggingTarget.Database, LogLevel.Important);

            notifications?.Post(new SimpleNotification
            {
                Text = $"{message} Nothing in this client has changed.",
                Icon = FontAwesome.Solid.ExclamationTriangle,
            });

            finish();
        }

        private void finish() => SyncButton.Enabled.Value = true;

        private void pushDialog(PopupDialog dialog)
        {
            if (dialogOverlay == null)
            {
                finish();
                return;
            }

            dialogOverlay.Push(dialog);
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);
            cancellationSource.Cancel();
            cancellationSource.Dispose();
        }

        /// <summary>
        /// Shows the linking progress. <see cref="ProgressNotification.Progress"/> can be set from any thread.
        /// </summary>
        private class NotificationProgress : IProgress<OfficialSyncLinkProgress>
        {
            private readonly ProgressNotification notification;

            public NotificationProgress(ProgressNotification notification)
            {
                this.notification = notification;
            }

            public void Report(OfficialSyncLinkProgress value) => notification.Progress = value.Fraction;
        }
    }
}

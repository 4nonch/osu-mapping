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
    /// Check → warning dialog → prepare and link (ticket 06) → restart, where the sync is applied.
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

                pushDialog(new SyncWithOfficialClientDialog(result, () => run(result), finish));
            }), CancellationToken.None);
        }

        /// <summary>
        /// Prepares the sync and links the files, then restarts. Called again by Retry.
        /// </summary>
        private void run(OfficialSyncCheckResult check)
        {
            var notification = new ProgressNotification
            {
                Text = "Synchronizing with the official osu!lazer client...",
                State = ProgressNotificationState.Active,
            };
            notifications?.Post(notification);

            var token = CancellationTokenSource.CreateLinkedTokenSource(cancellationSource.Token, notification.CancellationToken).Token;
            var progress = new NotificationProgress(notification);

            Task.Run(() =>
            {
                var preparation = sync.Prepare(token);

                if (preparation.Status != OfficialSyncPreparationStatus.Ready)
                    return (preparation, (OfficialSyncLinkResult?)null);

                return (preparation, sync.Link(check.NeedsCopy, progress, token));
            }, token).ContinueWith(t => Schedule(() =>
            {
                notification.CompleteSilently();

                if (t.IsCanceled || t.Exception?.InnerException is OperationCanceledException)
                {
                    // The engine leaves nothing behind when cancelled; a prepared but unlinked sync isn't applied.
                    sync.CancelPending();
                    finish();
                    return;
                }

                if (t.Exception != null)
                {
                    sync.CancelPending();
                    fail("The sync with the official osu!lazer client failed.", t.Exception);
                    return;
                }

                var (preparation, link) = t.GetResultSafely();

                switch (preparation.Status)
                {
                    case OfficialSyncPreparationStatus.CopyCheckFailed:
                        pushDialog(new CloseOfficialClientDialog(() => run(check), finish));
                        return;

                    case OfficialSyncPreparationStatus.OfficialNewer:
                        showNotPossible(OfficialClientSync.OFFICIAL_CLIENT_NEWER);
                        return;

                    case OfficialSyncPreparationStatus.NoOfficialInstall:
                    case OfficialSyncPreparationStatus.NoOfficialDatabase:
                        showNotPossible("The official osu!lazer library wasn't found anymore.");
                        return;
                }

                switch (link!.Status)
                {
                    case OfficialSyncLinkStatus.Done:
                        restart();
                        return;

                    case OfficialSyncLinkStatus.CopyNotAllowed:
                        // Links worked when checked, but not now: ask about copying, with the same warning.
                        sync.CancelPending();
                        pushDialog(new SyncWithOfficialClientDialog(check with { NeedsCopy = true }, () => run(check with { NeedsCopy = true }), finish));
                        return;

                    default:
                        sync.CancelPending();
                        fail($"The official client's files couldn't be added: {link.Error ?? link.Status.ToString()}", null);
                        return;
                }
            }), CancellationToken.None);
        }

        private void restart()
        {
            // Queued now so the dialog can say whether the game comes back by itself; Cancel (or dismissing the dialog) undoes it.
            bool restarts = sync.PrepareRestart(game);

            pushDialog(new OfficialSyncRestartDialog(restarts, () =>
            {
                postPendingNotification(restarts);
                game.AttemptExit();
                finish();
            }, () =>
            {
                cancelPendingSync();
                finish();
            }));
        }

        /// <summary>
        /// Posted before the exit: if the user stops it ("Just a little more..." in the main menu's exit dialog), this says that the sync
        /// is still pending and offers to cancel it. If the game exits, the notification goes with it.
        /// </summary>
        private void postPendingNotification(bool restarts) => notifications?.Post(new SimpleNotification
        {
            Text = restarts
                ? $"The sync with the official osu!lazer client is applied when {OsuGameBase.GAME_NAME} restarts. Click here to cancel it."
                : $"The sync with the official osu!lazer client is applied the next time {OsuGameBase.GAME_NAME} starts. Click here to cancel it.",
            Icon = FontAwesome.Solid.Sync,
            Activated = () =>
            {
                cancelPendingSync();
                notifications?.Post(new SimpleNotification
                {
                    Text = "The sync with the official osu!lazer client was cancelled. Nothing in this client has changed.",
                    Icon = FontAwesome.Solid.Times,
                });
                return true;
            },
        });

        private void cancelPendingSync()
        {
            game.CancelRestartOnExit();
            sync.CancelPending();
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

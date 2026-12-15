// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Graphics.Sprites;
using osu.Game.Database;
using osu.Game.Overlays.Dialog;
using osu.Game.Overlays.Notifications;

namespace osu.Game.Overlays.Settings.Sections.Maintenance
{
    public enum OfficialSyncRunStatus
    {
        /// <summary>
        /// Prepared and linked: restart to apply it.
        /// </summary>
        Ready,

        Cancelled,

        /// <summary>
        /// The copy of the official database didn't pass the check: ask to close the official client, Retry runs again.
        /// </summary>
        CloseOfficialClient,

        /// <summary>
        /// There can't be a sync after all. <see cref="OfficialSyncRunResult.Message"/> says why.
        /// </summary>
        NotPossible,

        /// <summary>
        /// Links weren't possible: ask about copying, then run again with copying allowed.
        /// </summary>
        NeedsCopy,

        /// <summary>
        /// Something went wrong. <see cref="OfficialSyncRunResult.Message"/> and <see cref="OfficialSyncRunResult.Exception"/> are for the log.
        /// </summary>
        Failed,
    }

    public record OfficialSyncRunResult(OfficialSyncRunStatus Status, string? Message = null, Exception? Exception = null);

    /// <summary>
    /// osu!mapping unofficial: the steps the sync button (ticket 07) and the first-run import (ticket 08) share.
    /// </summary>
    public static class OfficialSyncFlow
    {
        public const string LIBRARY_GONE = "The official osu!lazer library wasn't found anymore.";

        /// <summary>
        /// Prepares the sync and links the files, off the update thread. Never throws.
        /// Anything but <see cref="OfficialSyncRunStatus.Ready"/> leaves no prepared sync behind.
        /// </summary>
        /// <param name="sync">The engine.</param>
        /// <param name="allowCopy">Copy the files if links aren't possible (the user agreed to the size).</param>
        /// <param name="includeSettings">Replace this client's settings with the official client's too ("Also replace settings").</param>
        /// <param name="progress">Linking progress.</param>
        /// <param name="cancellationToken">Cancels; nothing is left prepared.</param>
        public static async Task<OfficialSyncRunResult> RunAsync(IOfficialClientSync sync, bool allowCopy, bool includeSettings, IProgress<OfficialSyncLinkProgress> progress,
                                                                 CancellationToken cancellationToken)
        {
            try
            {
                return await Task.Run(() => run(sync, allowCopy, includeSettings, progress, cancellationToken), cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // The engine leaves nothing behind when cancelled; a prepared but unlinked sync isn't applied.
                sync.CancelPending();
                return new OfficialSyncRunResult(OfficialSyncRunStatus.Cancelled);
            }
            catch (Exception e)
            {
                sync.CancelPending();
                return new OfficialSyncRunResult(OfficialSyncRunStatus.Failed, "The sync with the official osu!lazer client failed.", e);
            }
        }

        private static OfficialSyncRunResult run(IOfficialClientSync sync, bool allowCopy, bool includeSettings, IProgress<OfficialSyncLinkProgress> progress,
                                                 CancellationToken cancellationToken)
        {
            var preparation = sync.Prepare(includeSettings, cancellationToken);

            switch (preparation.Status)
            {
                case OfficialSyncPreparationStatus.Ready:
                    break;

                case OfficialSyncPreparationStatus.CopyCheckFailed:
                    return new OfficialSyncRunResult(OfficialSyncRunStatus.CloseOfficialClient);

                case OfficialSyncPreparationStatus.OfficialNewer:
                    return new OfficialSyncRunResult(OfficialSyncRunStatus.NotPossible, OfficialClientSync.OFFICIAL_CLIENT_NEWER);

                default:
                    return new OfficialSyncRunResult(OfficialSyncRunStatus.NotPossible, LIBRARY_GONE);
            }

            var link = sync.Link(allowCopy, progress, cancellationToken);

            switch (link.Status)
            {
                case OfficialSyncLinkStatus.Done:
                    return new OfficialSyncRunResult(OfficialSyncRunStatus.Ready);

                case OfficialSyncLinkStatus.CopyNotAllowed:
                    sync.CancelPending();
                    return new OfficialSyncRunResult(OfficialSyncRunStatus.NeedsCopy);

                default:
                    sync.CancelPending();
                    return new OfficialSyncRunResult(OfficialSyncRunStatus.Failed, $"The official client's files couldn't be added: {link.Error ?? link.Status.ToString()}");
            }
        }

        /// <summary>
        /// Queues the restart and creates the dialog that offers it. Its Cancel removes the prepared sync and the queued restart.
        /// </summary>
        /// <param name="game">The game to restart.</param>
        /// <param name="sync">Removes the prepared sync if cancelled.</param>
        /// <param name="notifications">Where the "pending" notification is posted before the exit.</param>
        /// <param name="import">Call it the import (first-run setup) instead of the sync.</param>
        /// <param name="onExit">Called right before the exit is requested (which the user can still stop in the main menu).</param>
        /// <param name="onCancel">Called after the sync was cancelled in the dialog.</param>
        /// <param name="onCancelledLater">Called if the sync is cancelled after "Restart now", from the notification posted before the exit.</param>
        public static PopupDialog CreateRestartDialog(OsuGameBase game, IOfficialClientSync sync, INotificationOverlay? notifications, bool import,
                                                      Action onExit, Action onCancel, Action? onCancelledLater = null)
        {
            // Queued now so the dialog can say whether the game comes back by itself.
            bool restarts = sync.PrepareRestart(game);

            return new OfficialSyncRestartDialog(restarts, () =>
            {
                postPendingNotification(game, sync, notifications, restarts, import, onCancelledLater);
                onExit();
                sync.Exit(game);
            }, () =>
            {
                cancelPending(game, sync);
                onCancel();
            }, import);
        }

        /// <summary>
        /// Posted before the exit: if the user stops it ("Just a little more..." in the main menu's exit dialog), this says that the sync
        /// is still pending and offers to cancel it. If the game exits, the notification goes with it.
        /// </summary>
        private static void postPendingNotification(OsuGameBase game, IOfficialClientSync sync, INotificationOverlay? notifications, bool restarts, bool import,
                                                    Action? onCancelled)
        {
            string what = import ? "The import from the official osu!lazer client" : "The sync with the official osu!lazer client";

            notifications?.Post(new SimpleNotification
            {
                Text = restarts
                    ? $"{what} is applied when {OsuGameBase.GAME_NAME} restarts. Click here to cancel it."
                    : $"{what} is applied the next time {OsuGameBase.GAME_NAME} starts. Click here to cancel it.",
                Icon = FontAwesome.Solid.Sync,
                Activated = () =>
                {
                    cancelPending(game, sync);
                    onCancelled?.Invoke();
                    notifications.Post(new SimpleNotification
                    {
                        Text = $"{what} was cancelled. Nothing in this client has changed.",
                        Icon = FontAwesome.Solid.Times,
                    });
                    return true;
                },
            });
        }

        private static void cancelPending(OsuGameBase game, IOfficialClientSync sync)
        {
            game.CancelRestartOnExit();
            sync.CancelPending();
        }
    }
}

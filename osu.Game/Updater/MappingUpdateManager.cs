// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Logging;
using osu.Game.Overlays;

namespace osu.Game.Updater
{
    /// <summary>
    /// osu!mapping unofficial: an update manager that never downloads an update without asking.
    /// A found update is offered with a <see cref="MappingUpdateAvailableNotification"/>. Clicking it opens a
    /// <see cref="MappingUpdateDialog"/>, and only that dialog's "Update" button starts the download.
    /// </summary>
    public abstract partial class MappingUpdateManager : UpdateManager
    {
        [Resolved]
        private OsuGameBase game { get; set; } = null!;

        [Resolved]
        private OsuGame? osuGame { get; set; }

        [Resolved]
        private IDialogOverlay? dialogOverlay { get; set; }

        private UpdateOffer? offer;
        private bool downloading;

        private readonly CancellationTokenSource downloadCancellation = new CancellationTokenSource();

        /// <summary>
        /// Cancelled only when the manager is disposed, so a later check from settings doesn't cancel a running download.
        /// </summary>
        protected CancellationToken DownloadCancellationToken => downloadCancellation.Token;

        /// <summary>
        /// Offers an update found by a check. Posts a notification, unless this version was already offered.
        /// </summary>
        /// <param name="version">The version available.</param>
        /// <param name="download">Downloads the update. Called only after the user chooses "Update".</param>
        protected void OfferUpdate(string version, Func<Task> download)
        {
            bool alreadyOffered = offer?.Version == version;

            offer = new UpdateOffer(version, download);

            if (alreadyOffered)
                return;

            Notifications.Post(new MappingUpdateAvailableNotification(version)
            {
                Activated = () =>
                {
                    ShowUpdateDialog();
                    return true;
                }
            });
        }

        /// <summary>
        /// Shows the dialog for the update found by the last check.
        /// </summary>
        /// <returns>Whether there was an update to show.</returns>
        public bool ShowUpdateDialog()
        {
            var current = offer;

            if (current == null || downloading || dialogOverlay == null)
                return false;

            dialogOverlay.Push(new MappingUpdateDialog(game.Version, current.Version)
            {
                UpdateAction = () => startDownload(current),
                OpenReleasePageAction = () => osuGame?.OpenUrlExternally(MappingRelease.ReleasePageUrl(current.Version)),
            });

            return true;
        }

        private void startDownload(UpdateOffer chosen)
        {
            if (downloading)
                return;

            downloading = true;
            Logger.Log($"MappingUpdateManager: user chose to update to {chosen.Version}");

            chosen.Download().ContinueWith(_ => downloading = false);
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            downloadCancellation.Cancel();
            downloadCancellation.Dispose();
        }

        private record UpdateOffer(string Version, Func<Task> Download);
    }
}

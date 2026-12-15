// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Threading;
using Humanizer;
using osu.Framework.Platform;
using osu.Game.Database;

namespace osu.Game.Overlays.Settings.Sections.Maintenance
{
    /// <summary>
    /// osu!mapping unofficial: the steps of a sync with the official client, as the settings button runs them.
    /// Every method may take a while: call them off the update thread.
    /// </summary>
    public interface IOfficialClientSync
    {
        /// <summary>
        /// Whether an official install with a library was found. Quick: doesn't look at the library itself.
        /// </summary>
        bool HasOfficialLibrary();

        /// <summary>
        /// Checks whether a sync is possible, and whether the files would have to be copied.
        /// </summary>
        OfficialSyncCheckResult Check(CancellationToken cancellationToken);

        /// <inheritdoc cref="OfficialSyncPreparer.Prepare(bool, CancellationToken)"/>
        OfficialSyncPreparationResult Prepare(bool includeSettings, CancellationToken cancellationToken);

        /// <inheritdoc cref="OfficialSyncLinker.Link"/>
        OfficialSyncLinkResult Link(bool allowCopy, IProgress<OfficialSyncLinkProgress> progress, CancellationToken cancellationToken);

        /// <summary>
        /// Removes a prepared sync that hasn't been applied yet.
        /// </summary>
        void CancelPending();

        /// <inheritdoc cref="OfficialSyncApplier.PrepareRestart"/>
        bool PrepareRestart(OsuGameBase game);

        /// <summary>
        /// Exits through the main menu (<see cref="OsuGameBase.AttemptExit"/>), where the restart and the sync happen.
        /// </summary>
        void Exit(OsuGameBase game);
    }

    /// <param name="NotPossibleReason">Why there can't be a sync, or <c>null</c> if there can.</param>
    /// <param name="NeedsCopy">Hard links aren't possible: the files would be copied.</param>
    /// <param name="FilesSize">Size of the official files in bytes.</param>
    /// <param name="FreeSpace">Free space on this client's drive in bytes, if known.</param>
    public record OfficialSyncCheckResult(string? NotPossibleReason, bool NeedsCopy = false, long FilesSize = 0, long? FreeSpace = null)
    {
        public bool IsPossible => NotPossibleReason == null;

        public static OfficialSyncCheckResult NotPossible(string reason) => new OfficialSyncCheckResult(reason);
    }

    /// <summary>
    /// The sync engine (tickets 05 and 06) for the running game.
    /// </summary>
    public class OfficialClientSync : IOfficialClientSync
    {
        public const string OFFICIAL_CLIENT_NEWER = $"The official osu!lazer client is newer than this one. Update {OsuGameBase.GAME_NAME} first.";

        private readonly OfficialClientLocator locator;
        private readonly RealmAccess realm;
        private readonly Storage storage;

        public OfficialClientSync(GameHost host, Storage storage, RealmAccess realm)
        {
            this.storage = storage;
            this.realm = realm;
            locator = OfficialClientLocator.ForGame(host, storage);
        }

        private string forkDataPath => storage.GetFullPath(".");

        public bool HasOfficialLibrary()
        {
            var install = locator.Locate();
            return install is { DataPathExists: true, HasDatabase: true };
        }

        public OfficialSyncCheckResult Check(CancellationToken cancellationToken)
        {
            var install = locator.Locate();

            if (install == null)
                return OfficialSyncCheckResult.NotPossible("The official osu!lazer client wasn't found on this computer.");

            if (!install.DataPathExists)
                return OfficialSyncCheckResult.NotPossible($"The official osu!lazer library folder doesn't exist: {install.DataPath}");

            if (!install.HasDatabase)
                return OfficialSyncCheckResult.NotPossible("The official osu!lazer client has no library yet.");

            var report = locator.Inspect(install, cancellationToken);

            // An unreadable version isn't a refusal: it most likely means the official client was writing.
            // Preparing checks again and then asks to close the official client.
            if (report.SchemaComparison == SchemaComparison.OfficialNewer)
                return OfficialSyncCheckResult.NotPossible(OFFICIAL_CLIENT_NEWER);

            bool needsCopy = report.HardLinksAvailable == false;

            if (needsCopy && report.ForkFreeSpace < report.FilesSize)
            {
                return OfficialSyncCheckResult.NotPossible(
                    $"The official library is on another drive, so its files have to be copied, but there isn't enough free space: "
                    + $"{FormatSize(report.FilesSize)} needed, {FormatSize(report.ForkFreeSpace.Value)} free.");
            }

            return new OfficialSyncCheckResult(null, needsCopy, report.FilesSize, report.ForkFreeSpace);
        }

        public OfficialSyncPreparationResult Prepare(bool includeSettings, CancellationToken cancellationToken)
            => new OfficialSyncPreparer(locator, realm, forkDataPath).Prepare(includeSettings, cancellationToken);

        public OfficialSyncLinkResult Link(bool allowCopy, IProgress<OfficialSyncLinkProgress> progress, CancellationToken cancellationToken)
            => new OfficialSyncLinker(forkDataPath).Link(allowCopy, progress, cancellationToken);

        public void CancelPending() => OfficialSyncApplier.CancelPending(storage);

        public bool PrepareRestart(OsuGameBase game) => OfficialSyncApplier.PrepareRestart(game);

        public void Exit(OsuGameBase game) => game.AttemptExit();

        public static string FormatSize(long bytes) => bytes.Bytes().Humanize(@"0.#");
    }
}

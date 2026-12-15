// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Threading;
using osu.Game.Database;
using osu.Game.Overlays.Settings.Sections.Maintenance;

namespace osu.Game.Tests.Visual
{
    /// <summary>
    /// osu!mapping unofficial: a fake sync engine for the sync button and first-run import tests. Touches no files.
    /// </summary>
    public class TestOfficialClientSync : IOfficialClientSync
    {
        public bool OfficialLibraryFound { get; set; }
        public OfficialSyncCheckResult CheckResult { get; set; } = new OfficialSyncCheckResult(null);
        public OfficialSyncPreparationStatus PrepareStatus { get; set; }
        public OfficialSyncLinkStatus LinkStatus { get; set; }
        public bool CanRestart { get; set; }

        public int CheckCount;
        public int PrepareCount;
        public int LinkCount;
        public int CancelPendingCount;
        public int ExitCount;
        public bool? LastAllowCopy;
        public bool? LastIncludeSettings;

        public TestOfficialClientSync()
        {
            Reset();
        }

        public void Reset()
        {
            OfficialLibraryFound = true;
            CheckResult = new OfficialSyncCheckResult(null);
            PrepareStatus = OfficialSyncPreparationStatus.Ready;
            LinkStatus = OfficialSyncLinkStatus.Done;
            CanRestart = true;
            CheckCount = PrepareCount = LinkCount = CancelPendingCount = ExitCount = 0;
            LastAllowCopy = null;
            LastIncludeSettings = null;
        }

        public bool HasOfficialLibrary() => OfficialLibraryFound;

        public OfficialSyncCheckResult Check(CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref CheckCount);
            return CheckResult;
        }

        public OfficialSyncPreparationResult Prepare(bool includeSettings, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref PrepareCount);
            LastIncludeSettings = includeSettings;
            return new OfficialSyncPreparationResult(PrepareStatus);
        }

        public OfficialSyncLinkResult Link(bool allowCopy, IProgress<OfficialSyncLinkProgress> progress, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref LinkCount);
            LastAllowCopy = allowCopy;

            // Like the real linker: without links, nothing is copied unless allowed.
            var status = LinkStatus == OfficialSyncLinkStatus.CopyNotAllowed && allowCopy ? OfficialSyncLinkStatus.Done : LinkStatus;

            progress.Report(new OfficialSyncLinkProgress(1, 1, 1, 1));
            return new OfficialSyncLinkResult(status, Linked: 1);
        }

        public void CancelPending() => Interlocked.Increment(ref CancelPendingCount);

        /// <summary>
        /// Never queues a real restart: that would start the test host again when it exits.
        /// </summary>
        public bool PrepareRestart(OsuGameBase game) => CanRestart;

        /// <summary>
        /// Never exits: that would close the test host.
        /// </summary>
        public void Exit(OsuGameBase game) => Interlocked.Increment(ref ExitCount);
    }
}

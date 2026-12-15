// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Platform;
using osu.Game.Database;
using osu.Game.Overlays.FirstRunSetup;
using osu.Game.Overlays.Settings.Sections.Maintenance;

namespace osu.Game.Overlays
{
    /// <summary>
    /// osu!mapping unofficial: adds the first-run import from the official client (ticket 08).
    /// In its own file so the official <c>FirstRunSetupOverlay.cs</c> only gains the call.
    /// </summary>
    public partial class FirstRunSetupOverlay
    {
        [Resolved]
        private GameHost? officialImportHost { get; set; }

        [Resolved]
        private Storage? officialImportStorage { get; set; }

        [Resolved]
        private RealmAccess? officialImportRealm { get; set; }

        /// <summary>
        /// Tests cache a fake; the game uses the real engine.
        /// </summary>
        [Resolved]
        private IOfficialClientSync? cachedOfficialClientSync { get; set; }

        /// <summary>
        /// Adds <see cref="ScreenImportFromOfficial"/> if the official client has a library and this client's library is empty.
        /// </summary>
        protected void AddOfficialImportStep()
        {
            if (officialImportRealm == null)
                return;

            var sync = cachedOfficialClientSync;

            if (sync == null)
            {
                if (officialImportHost == null || officialImportStorage == null)
                    return;

                sync = new OfficialClientSync(officialImportHost, officialImportStorage, officialImportRealm);
            }

            if (ScreenImportFromOfficial.ShouldOffer(sync, officialImportRealm))
                AddStep<ScreenImportFromOfficial>();
        }
    }
}

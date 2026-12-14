// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Game.Overlays;

namespace osu.Game.Updater
{
    /// <summary>
    /// osu!mapping unofficial: <see cref="UpdateCompleteNotification"/> that opens the fork's GitHub release page
    /// instead of the official changelog, which has no entries for fork versions.
    /// </summary>
    public partial class MappingUpdateCompleteNotification : UpdateCompleteNotification
    {
        private readonly string version;

        public MappingUpdateCompleteNotification(string version)
            : base(version)
        {
            this.version = version;
            Text = $"You are now running {OsuGameBase.GAME_NAME} {version}.\nClick to see what's new!";
        }

        [BackgroundDependencyLoader]
        private void load(OsuGame game, INotificationOverlay notificationOverlay)
        {
            // Runs after the base class's loader, so this replaces its changelog action.
            Activated = delegate
            {
                notificationOverlay.Hide();
                game.OpenUrlExternally(MappingRelease.ReleasePageUrl(version));
                return true;
            };
        }
    }
}

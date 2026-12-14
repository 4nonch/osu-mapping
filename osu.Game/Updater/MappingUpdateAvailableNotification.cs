// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Graphics.Sprites;
using osu.Game.Overlays.Notifications;

namespace osu.Game.Updater
{
    /// <summary>
    /// osu!mapping unofficial: tells the user that a new release is available. Clicking it opens a
    /// <see cref="MappingUpdateDialog"/>; it never starts an update by itself.
    /// </summary>
    public partial class MappingUpdateAvailableNotification : SimpleNotification
    {
        public readonly string Version;

        public MappingUpdateAvailableNotification(string version)
        {
            Version = version;
            Text = $"{OsuGameBase.GAME_NAME} {version} is available.";
            Icon = FontAwesome.Solid.Download;
        }
    }
}

// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Graphics.Sprites;
using osu.Game.Overlays.Dialog;

namespace osu.Game.Updater
{
    /// <summary>
    /// osu!mapping unofficial: asks whether to update. Only "Update" downloads anything.
    /// </summary>
    public partial class MappingUpdateDialog : PopupDialog
    {
        public Action? UpdateAction { get; init; }

        public Action? OpenReleasePageAction { get; init; }

        public MappingUpdateDialog(string installedVersion, string availableVersion)
        {
            HeaderText = $"{OsuGameBase.GAME_NAME} {availableVersion} is available";
            BodyText = $"Installed: {installedVersion}\nAvailable: {availableVersion}\n\n"
                       + "This is an unofficial client. Updates come from its own GitHub releases, not from ppy.";

            Icon = FontAwesome.Solid.Download;

            Buttons = new PopupDialogButton[]
            {
                new PopupDialogOkButton
                {
                    Text = "Update",
                    Action = () => UpdateAction?.Invoke(),
                },
                new PopupDialogButton
                {
                    Text = "Open release page",
                    Action = () => OpenReleasePageAction?.Invoke(),
                },
                new PopupDialogCancelButton
                {
                    Text = "Not now",
                },
            };
        }
    }
}

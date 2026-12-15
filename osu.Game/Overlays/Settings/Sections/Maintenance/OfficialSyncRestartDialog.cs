// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Graphics.Sprites;
using osu.Game.Overlays.Dialog;

namespace osu.Game.Overlays.Settings.Sections.Maintenance
{
    /// <summary>
    /// osu!mapping unofficial: the sync is ready, but this build can't restart by itself (not an installed release).
    /// </summary>
    public partial class OfficialSyncRestartDialog : PopupDialog
    {
        public OfficialSyncRestartDialog(Action onExit, Action onCancel)
        {
            HeaderText = "The sync is ready";
            BodyText = $"It's applied when {OsuGameBase.GAME_NAME} starts again. Exit now, then start it again yourself.";
            Icon = FontAwesome.Solid.PowerOff;

            Buttons = new PopupDialogButton[]
            {
                new PopupDialogOkButton
                {
                    Text = "Exit now",
                    Action = onExit,
                },
                new PopupDialogCancelButton
                {
                    Text = "Cancel the sync",
                    Action = onCancel,
                },
            };
        }
    }
}

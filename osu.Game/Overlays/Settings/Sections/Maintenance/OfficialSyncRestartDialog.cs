// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Graphics.Sprites;
using osu.Game.Overlays.Dialog;

namespace osu.Game.Overlays.Settings.Sections.Maintenance
{
    /// <summary>
    /// osu!mapping unofficial: the sync is ready and is applied when the game starts again.
    /// </summary>
    public partial class OfficialSyncRestartDialog : PopupDialog
    {
        /// <param name="restarts">Whether the game starts again by itself. If not, the user is asked to start it again.</param>
        /// <param name="onExit">Exits (and restarts, if <paramref name="restarts"/>).</param>
        /// <param name="onCancel">Cancels the sync.</param>
        public OfficialSyncRestartDialog(bool restarts, Action onExit, Action onCancel)
        {
            HeaderText = "The sync is ready";
            BodyText = restarts
                ? $"{OsuGameBase.GAME_NAME} restarts to apply it."
                : $"It's applied when {OsuGameBase.GAME_NAME} starts again. Exit now, then start it again yourself.";
            Icon = restarts ? FontAwesome.Solid.Redo : FontAwesome.Solid.PowerOff;

            Buttons = new PopupDialogButton[]
            {
                new PopupDialogOkButton
                {
                    Text = restarts ? "Restart now" : "Exit now",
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

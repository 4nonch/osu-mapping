// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Graphics.Sprites;
using osu.Game.Overlays.Dialog;

namespace osu.Game.Overlays.Settings.Sections.Maintenance
{
    /// <summary>
    /// osu!mapping unofficial: the sync (or first-run import) is ready and is applied when the game starts again.
    /// </summary>
    public partial class OfficialSyncRestartDialog : PopupDialog
    {
        /// <param name="restarts">Whether the game starts again by itself. If not, the user is asked to start it again.</param>
        /// <param name="onExit">Exits (and restarts, if <paramref name="restarts"/>).</param>
        /// <param name="onCancel">Cancels the sync.</param>
        /// <param name="import">Call it the import (first-run setup) instead of the sync.</param>
        public OfficialSyncRestartDialog(bool restarts, Action onExit, Action onCancel, bool import = false)
        {
            string what = import ? "import" : "sync";

            HeaderText = $"The {what} is ready";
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
                    Text = $"Cancel the {what}",
                    Action = onCancel,
                },
            };
        }
    }
}

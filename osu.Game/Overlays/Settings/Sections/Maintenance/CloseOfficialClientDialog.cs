// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Graphics.Sprites;
using osu.Game.Overlays.Dialog;

namespace osu.Game.Overlays.Settings.Sections.Maintenance
{
    /// <summary>
    /// osu!mapping unofficial: the copy of the official database didn't pass the check, most likely because the official client was writing to it.
    /// Shown only after a failed check, never up front.
    /// </summary>
    public partial class CloseOfficialClientDialog : PopupDialog
    {
        public const string HEADER = "Close the official osu!lazer client and try again";

        public CloseOfficialClientDialog(Action onRetry, Action? onCancel = null)
        {
            HeaderText = HEADER;
            BodyText = "Its library couldn't be read completely, most likely because it was changing it. Nothing in this client has changed yet.";
            Icon = FontAwesome.Solid.Redo;

            Buttons = new PopupDialogButton[]
            {
                new PopupDialogOkButton
                {
                    Text = "Retry",
                    Action = onRetry,
                },
                new PopupDialogCancelButton
                {
                    Text = "Cancel",
                    Action = onCancel,
                },
            };
        }
    }
}

// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Graphics.Sprites;
using osu.Game.Overlays.Dialog;

namespace osu.Game.Overlays.Settings.Sections.Maintenance
{
    /// <summary>
    /// osu!mapping unofficial: says why there can't be a sync with the official client.
    /// </summary>
    public partial class OfficialSyncNotPossibleDialog : PopupDialog
    {
        public OfficialSyncNotPossibleDialog(string reason)
        {
            HeaderText = "Can't synchronize with the official osu!lazer client";
            BodyText = reason;
            Icon = FontAwesome.Solid.Ban;

            Buttons = new PopupDialogButton[]
            {
                new PopupDialogCancelButton
                {
                    Text = "OK",
                },
            };
        }
    }
}

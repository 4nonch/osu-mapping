// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Graphics.Sprites;
using osu.Game.Overlays.Dialog;

namespace osu.Game.Screens.Edit.ImportDifficulty
{
    /// <summary>
    /// Says why a difficulty of a published set can't be made its cover.
    /// </summary>
    public partial class MainDifficultyCoverRefusedDialog : PopupDialog
    {
        public MainDifficultyCoverRefusedDialog(string difficultyName, string reason)
        {
            HeaderText = $"Can't make \"{difficultyName}\" the set's cover";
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

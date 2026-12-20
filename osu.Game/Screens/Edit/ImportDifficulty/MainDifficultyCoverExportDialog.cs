// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Graphics.Sprites;
using osu.Game.Overlays.Dialog;

namespace osu.Game.Screens.Edit.ImportDifficulty
{
    /// <summary>
    /// Explains what <see cref="MainDifficultyCoverExport"/> will export before it does.
    /// </summary>
    public partial class MainDifficultyCoverExportDialog : PopupDialog
    {
        public MainDifficultyCoverExportDialog(MainDifficultyCoverExport export, Action exportAction)
        {
            string chosen = export.Chosen.DifficultyName;
            string lowest = export.Lowest.DifficultyName;
            int lowestID = export.Lowest.OnlineID;

            HeaderText = $"Make \"{chosen}\" the set's cover";
            BodyText = $"The set is already uploaded. The website shows the background of the difficulty with the lowest beatmap ID, which is now \"{lowest}\" ({lowestID}).\n\n"
                       + "An .osz for the official client will be exported, in which:\n"
                       + $"• beatmap ID {lowestID} holds \"{chosen}\" (still named \"{lowest}\" for now);\n"
                       + $"• \"{lowest}\" is copied to a new difficulty \"{export.NewDifficultyName}\", which gets a new beatmap ID and link when submitted;\n"
                       + (export.Chosen.OnlineID > 0
                           ? $"• the file of \"{chosen}\" is left out, so submitting deletes its beatmap ID ({export.Chosen.OnlineID}).\n\n"
                           : $"• the file of \"{chosen}\" is left out.\n\n")
                       + "Nothing in this client changes.";
            Icon = FontAwesome.Solid.Image;

            Buttons = new PopupDialogButton[]
            {
                new PopupDialogOkButton
                {
                    Text = "Export .osz",
                    Action = exportAction,
                },
                new PopupDialogCancelButton
                {
                    Text = "Cancel",
                },
            };
        }
    }
}

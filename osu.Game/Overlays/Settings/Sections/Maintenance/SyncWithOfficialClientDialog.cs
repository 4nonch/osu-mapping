// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Sprites;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Overlays.Dialog;

namespace osu.Game.Overlays.Settings.Sections.Maintenance
{
    /// <summary>
    /// osu!mapping unofficial: warns that a sync with the official client erases this client's library.
    /// The confirm button has to be held, like mass deletion.
    /// </summary>
    public partial class SyncWithOfficialClientDialog : PopupDialog
    {
        public const string HEADER = "Synchronize with Official osu!lazer client";

        /// <summary>
        /// The warning text. The bold parts are rendered with a bold font.
        /// </summary>
        public OsuTextFlowContainer Warning { get; }

        /// <param name="check">The check's result: if the files have to be copied, the dialog shows their size and the free space.</param>
        /// <param name="onConfirm">Starts the sync.</param>
        /// <param name="onCancel">Called when the dialog is cancelled.</param>
        public SyncWithOfficialClientDialog(OfficialSyncCheckResult check, Action onConfirm, Action? onCancel = null)
        {
            HeaderText = HEADER;
            Icon = FontAwesome.Solid.ExclamationTriangle;

            MainContent.Add(Warning = new OsuTextFlowContainer(t => t.Font = OsuFont.GetFont(size: 18))
            {
                Anchor = Anchor.TopCentre,
                Origin = Anchor.TopCentre,
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                TextAnchor = Anchor.TopCentre,
                Padding = new MarginPadding { Horizontal = 15 },
            });

            Warning.AddText("This ");
            addBold("replaces everything in this client");
            Warning.AddText(" with your official osu!lazer library.");
            Warning.NewParagraph();
            Warning.AddText("Every local change will be ");
            addBold("erased");
            Warning.AddText(": maps you created or edited here. Export maps you want to keep as .osz first.");

            if (check.NeedsCopy)
            {
                Warning.NewParagraph();
                Warning.AddText("Your official library is on another drive, so its files can't be linked and will be copied: ");
                addBold(OfficialClientSync.FormatSize(check.FilesSize));
                Warning.AddText(check.FreeSpace is long free
                    ? $" to copy, {OfficialClientSync.FormatSize(free)} free."
                    : " to copy.");
            }

            Buttons = new PopupDialogButton[]
            {
                new PopupDialogDangerousButton
                {
                    Text = check.NeedsCopy ? "Copy the files and synchronize" : "Synchronize",
                    Action = onConfirm,
                },
                new PopupDialogCancelButton
                {
                    Text = "Cancel",
                    Action = onCancel,
                },
            };
        }

        private void addBold(string text) => Warning.AddText(text, t => t.Font = OsuFont.GetFont(size: 18, weight: FontWeight.Bold));
    }
}

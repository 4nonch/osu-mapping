// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Game.Overlays.Dialog;

namespace osu.Game.Screens.Edit.Timing
{
    public partial class ReplaceTimingPointsDialog : DangerousActionDialog
    {
        public ReplaceTimingPointsDialog(int existingCount, Action detect)
        {
            HeaderText = "Detect timing";
            BodyText = $"The beatmap's {existingCount} timing point(s) will be replaced with the detected ones once detection finishes. You can undo this.";
            DangerousAction = detect;
        }
    }
}

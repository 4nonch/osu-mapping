// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Input.Events;
using osuTK.Input;

namespace osu.Game.Screens.Edit.Compose.Components.Timeline
{
    /// <summary>
    /// Sits in front of the timeline waveform. Alt+left click clones the control point group in effect
    /// at the clicked time to that time (rounded to a whole millisecond, not snapped).
    /// All other input passes through.
    /// </summary>
    public partial class TimelineCloneTimingPointHandler : Drawable
    {
        [Resolved]
        private Timeline timeline { get; set; } = null!;

        [Resolved]
        private EditorBeatmap editorBeatmap { get; set; } = null!;

        private bool handledMouseDown;

        public TimelineCloneTimingPointHandler()
        {
            RelativeSizeAxes = Axes.Both;
        }

        protected override bool OnMouseDown(MouseDownEvent e)
        {
            handledMouseDown = false;

            if (e.Button != MouseButton.Left || !e.AltPressed || e.ControlPressed || e.ShiftPressed || e.SuperPressed)
                return false;

            editorBeatmap.CloneActiveControlPointGroupTo(Math.Round(timeline.TimeAtPosition(e.MousePosition.X)));

            handledMouseDown = true;
            return true;
        }

        // Swallow the drag that follows a handled click, so the timeline doesn't scroll.
        protected override bool OnDragStart(DragStartEvent e) => handledMouseDown;

        protected override void OnMouseUp(MouseUpEvent e)
        {
            handledMouseDown = false;
            base.OnMouseUp(e);
        }
    }
}

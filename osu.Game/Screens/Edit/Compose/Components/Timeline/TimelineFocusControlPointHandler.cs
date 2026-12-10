// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Input.Events;
using osu.Game.Beatmaps.ControlPoints;
using osuTK.Input;

namespace osu.Game.Screens.Edit.Compose.Components.Timeline
{
    /// <summary>
    /// Sits in front of the timeline waveform. On the timing screen, middle click selects the control point group
    /// nearest to the clicked time (if one is within <see cref="max_distance"/>) and moves the playhead to it.
    /// On other screens middle click passes through (it quick-deletes hit objects there).
    /// </summary>
    public partial class TimelineFocusControlPointHandler : Drawable
    {
        private const double max_distance = 3000;

        [Resolved]
        private Timeline timeline { get; set; } = null!;

        [Resolved]
        private EditorBeatmap editorBeatmap { get; set; } = null!;

        [Resolved]
        private EditorClock editorClock { get; set; } = null!;

        /// <summary>
        /// Only provided by the timing screen.
        /// </summary>
        [Resolved]
        private Bindable<ControlPointGroup?>? selectedGroup { get; set; }

        private bool handledMouseDown;

        public TimelineFocusControlPointHandler()
        {
            RelativeSizeAxes = Axes.Both;
        }

        protected override bool OnMouseDown(MouseDownEvent e)
        {
            handledMouseDown = false;

            if (selectedGroup == null || e.Button != MouseButton.Middle)
                return false;

            double time = timeline.TimeAtPosition(e.MousePosition.X);

            ControlPointGroup? nearest = null;

            foreach (var group in editorBeatmap.ControlPointInfo.Groups)
            {
                if (nearest == null || Math.Abs(group.Time - time) < Math.Abs(nearest.Time - time))
                    nearest = group;
            }

            if (nearest != null && Math.Abs(nearest.Time - time) <= max_distance)
            {
                editorClock.Seek(nearest.Time);
                selectedGroup.Value = nearest;
            }

            // Swallow the click either way, so a miss doesn't fall through to the timeline.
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

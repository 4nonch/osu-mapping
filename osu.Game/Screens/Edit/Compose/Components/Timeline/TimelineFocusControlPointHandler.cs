// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Input.Events;
using osu.Framework.Testing;
using osu.Game.Beatmaps.ControlPoints;
using osuTK.Input;

namespace osu.Game.Screens.Edit.Compose.Components.Timeline
{
    /// <summary>
    /// Sits in front of the timeline waveform. Middle click finds the control point group nearest to the clicked time
    /// (if one is within <see cref="max_distance"/>) and moves the playhead to it.
    /// On the timing screen it selects that group. On other screens it switches to the timing screen, which then selects it,
    /// unless the click is on a hit object (middle click quick-deletes those).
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

        [Resolved]
        private Editor? editor { get; set; }

        private bool handledMouseDown;

        public TimelineFocusControlPointHandler()
        {
            RelativeSizeAxes = Axes.Both;
        }

        protected override bool OnMouseDown(MouseDownEvent e)
        {
            handledMouseDown = false;

            if (e.Button != MouseButton.Middle)
                return false;

            // Outside the timing screen, leave middle clicks on hit objects to quick-delete.
            if (selectedGroup == null && (editor == null || isOnHitObject(e.ScreenSpaceMouseDownPosition)))
                return false;

            double time = timeline.TimeAtPosition(e.MousePosition.X);

            ControlPointGroup? nearest = null;

            foreach (var group in editorBeatmap.ControlPointInfo.Groups)
            {
                if (nearest == null || Math.Abs(group.Time - time) < Math.Abs(nearest.Time - time))
                    nearest = group;
            }

            bool found = nearest != null && Math.Abs(nearest.Time - time) <= max_distance;

            // Outside the timing screen, let a miss through, so middle click / drag on empty space keeps deselecting / drag-selecting.
            if (!found && selectedGroup == null)
                return false;

            if (found)
            {
                editorClock.Seek(nearest!.Time);

                if (selectedGroup != null)
                    selectedGroup.Value = nearest;
                else
                {
                    // The timing screen selects the group active at the playhead when it's entered, which is now `nearest`.
                    editor!.Mode.Value = EditorScreenMode.Timing;
                }
            }

            // On the timing screen, swallow the click either way, so a miss doesn't fall through to the timeline.
            handledMouseDown = true;
            return true;
        }

        private bool isOnHitObject(osuTK.Vector2 screenSpacePosition) =>
            timeline.ChildrenOfType<TimelineHitObjectBlueprint>().Any(b => b.IsPresent && b.ReceivePositionalInputAt(screenSpacePosition))
            || timeline.ChildrenOfType<HitObjectPointPiece>().Any(p => p.IsPresent && p.ReceivePositionalInputAt(screenSpacePosition));

        // Swallow the drag that follows a handled click, so the timeline doesn't scroll.
        protected override bool OnDragStart(DragStartEvent e) => handledMouseDown;

        protected override void OnMouseUp(MouseUpEvent e)
        {
            handledMouseDown = false;
            base.OnMouseUp(e);
        }
    }
}

// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Input.Events;
using osu.Game.Rulesets.Edit;
using osu.Game.Rulesets.Objects;
using osuTK.Input;

namespace osu.Game.Screens.Edit.Compose.Components
{
    /// <summary>
    /// Shift+click range selection in the composer playfield, the same as the timeline already has
    /// (see <see cref="Timeline.TimelineSelectionHandler"/>, which overrides this with its own copy).
    /// Shift+click selects every object in time between the last object clicked without Shift (the pivot)
    /// and the clicked one. Ctrl+Shift+click adds the range to the selection and moves the pivot.
    /// </summary>
    public partial class EditorSelectionHandler
    {
        private HitObject? rangeSelectionPivot;

        internal override bool MouseDownSelectionRequested(SelectionBlueprint<HitObject> blueprint, MouseButtonEvent e)
        {
            if (e.ShiftPressed && e.Button == MouseButton.Left && rangeSelectionPivot != null)
            {
                selectRange(rangeSelectionPivot, blueprint.Item, e.ControlPressed);
                return true;
            }

            bool result = base.MouseDownSelectionRequested(blueprint, e);

            // the base implementation may have quick-deleted the object.
            if (EditorBeatmap.HitObjects.Contains(blueprint.Item))
                rangeSelectionPivot = blueprint.Item;

            return result;
        }

        private void selectRange(HitObject pivot, HitObject clicked, bool cumulative)
        {
            double rangeStart = Math.Min(clicked.StartTime, pivot.StartTime);
            double rangeEnd = Math.Max(clicked.GetEndTime(), pivot.GetEndTime());

            var newSelection = new HashSet<HitObject>(EditorBeatmap.HitObjects.Where(h => h.StartTime >= rangeStart && h.GetEndTime() <= rangeEnd));

            if (cumulative)
            {
                rangeSelectionPivot = clicked;
                newSelection.UnionWith(EditorBeatmap.SelectedHitObjects);
            }

            EditorBeatmap.SelectedHitObjects.Clear();
            EditorBeatmap.SelectedHitObjects.AddRange(newSelection);
        }
    }
}

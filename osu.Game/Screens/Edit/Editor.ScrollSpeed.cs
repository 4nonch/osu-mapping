// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using osu.Framework.Bindables;
using osu.Framework.Graphics.UserInterface;
using osu.Game.Beatmaps;
using osu.Game.Graphics.UserInterface;
using osu.Game.Localisation;
using osu.Game.Screens.Edit.ScrollSpeed;
using osu.Game.Screens.Edit.Timing;

namespace osu.Game.Screens.Edit
{
    public partial class Editor
    {
        // null outside osu!mania.
        private ScrollSpeedKeeperComponent? scrollSpeedKeeper;

        private readonly BindableBool keepScrollSpeedMenuState = new BindableBool();

        // after the change handler is created, before the first state is saved.
        private void loadScrollSpeedKeeper()
        {
            var beatmapInfo = editorBeatmap.BeatmapInfo;

            if (beatmapInfo.Ruleset.ShortName != @"mania" || changeHandler is not BeatmapEditorChangeHandlerWithCommitHook handler)
                return;

            var maps = new ScrollSpeedKeepingMaps(storage);
            var keeper = scrollSpeedKeeper = new ScrollSpeedKeeperComponent(editorBeatmap, handler);
            AddInternal(keeper);
            keeper.Kept += refreshSelectedTimingGroup;
            keeper.Enabled.Value = keepScrollSpeedMenuState.Value = maps.IsOn(beatmapInfo.BeatmapSet!.ID, beatmapInfo.ID);

            keepScrollSpeedMenuState.BindValueChanged(state =>
            {
                maps.Set(beatmapInfo.BeatmapSet!.ID, beatmapInfo.ID, state.NewValue);

                if (state.NewValue)
                    keeper.SwitchOn();
                else
                    keeper.Enabled.Value = false;
            });
        }

        // the timing screen's sections only look at the selected group when it changes, so show a green line the rule added to it.
        private void refreshSelectedTimingGroup(ScrollSpeedKeeper.Result result)
        {
            var selectedGroup = screenContainer.OfType<TimingScreen>().SingleOrDefault()?.SelectedGroup;

            if (selectedGroup?.Value == null || !result.AddedGreenLineTimes.Contains(selectedGroup.Value.Time))
                return;

            // `TriggerChange()` doesn't reach the sections' bound copies.
            var group = selectedGroup.Value;
            selectedGroup.Value = null!;
            selectedGroup.Value = group;
        }

        private MenuItem createKeepScrollSpeedMenuItem() => new ToggleMenuItem(MappingStrings.KeepScrollSpeedOnBpmChanges)
        {
            State = { BindTarget = keepScrollSpeedMenuState },
            Action = { Disabled = scrollSpeedKeeper == null },
        };

        private void removeScrollSpeedKeeping(BeatmapInfo deletedDifficulty)
            => new ScrollSpeedKeepingMaps(storage).Set(deletedDifficulty.BeatmapSet!.ID, deletedDifficulty.ID, false);
    }
}

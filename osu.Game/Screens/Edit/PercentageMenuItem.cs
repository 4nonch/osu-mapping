// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using osu.Framework.Bindables;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Localisation;
using osu.Game.Graphics.UserInterface;

namespace osu.Game.Screens.Edit
{
    /// <summary>
    /// A menu item with a radio sub-item for each of the given percentages of a <see cref="Bindable{T}"/>.
    /// </summary>
    internal class PercentageMenuItem : MenuItem
    {
        private readonly Bindable<float> bindable;

        private readonly Dictionary<float, TernaryStateRadioMenuItem> menuItemLookup = new Dictionary<float, TernaryStateRadioMenuItem>();

        public PercentageMenuItem(LocalisableString text, Bindable<float> bindable, params float[] values)
            : base(text)
        {
            this.bindable = bindable;

            Items = values.Select(createMenuItem).ToArray();

            bindable.BindValueChanged(v =>
            {
                foreach (var kvp in menuItemLookup)
                    kvp.Value.State.Value = kvp.Key == v.NewValue ? TernaryState.True : TernaryState.False;
            }, true);
        }

        private TernaryStateRadioMenuItem createMenuItem(float value)
        {
            var item = new TernaryStateRadioMenuItem($"{value * 100}%", MenuItemType.Standard, _ => bindable.Value = value);
            menuItemLookup[value] = item;
            return item;
        }
    }
}

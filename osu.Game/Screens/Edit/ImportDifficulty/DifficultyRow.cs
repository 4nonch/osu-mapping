// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osuTK.Graphics;

namespace osu.Game.Screens.Edit.ImportDifficulty
{
    /// <summary>
    /// A difficulty of an expanded <see cref="MapPanel"/>. Clicking it imports the difficulty.
    /// </summary>
    public partial class DifficultyRow : PickerRow
    {
        private readonly ImportDifficultyOverlay.DifficultyEntry difficulty;

        public Guid BeatmapID => difficulty.ID;

        protected override Color4 IdleColour => ColourProvider.Background3;
        protected override Color4 HoverColour => ColourProvider.Background2;

        public DifficultyRow(ImportDifficultyOverlay.DifficultyEntry difficulty)
        {
            this.difficulty = difficulty;
        }

        protected override Drawable CreateContent() => new GridContainer
        {
            RelativeSizeAxes = Axes.Both,
            ColumnDimensions = new[]
            {
                new Dimension(),
                new Dimension(GridSizeMode.AutoSize),
            },
            Content = new[]
            {
                new[]
                {
                    new TruncatingSpriteText
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        RelativeSizeAxes = Axes.X,
                        Text = $"[{difficulty.Name}]",
                        Font = OsuFont.GetFont(size: 15),
                    },
                    difficulty.StarRating >= 0 ? CreateInfoText(FormatStarRating(difficulty.StarRating), true) : Empty(),
                },
            },
        };
    }
}

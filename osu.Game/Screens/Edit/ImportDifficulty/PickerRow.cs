// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Globalization;
using osu.Framework.Allocation;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Events;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Overlays;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Screens.Edit.ImportDifficulty
{
    /// <summary>
    /// A clickable row of the <see cref="ImportDifficultyOverlay"/>.
    /// </summary>
    public abstract partial class PickerRow : OsuClickableContainer
    {
        [Resolved]
        protected OverlayColourProvider ColourProvider { get; private set; } = null!;

        protected virtual Color4 IdleColour => ColourProvider.Background4;
        protected virtual Color4 HoverColour => ColourProvider.Background3.Lighten(0.1f);

        private Box background = null!;

        protected PickerRow()
        {
            RelativeSizeAxes = Axes.X;
            Height = 30;
            Masking = true;
            CornerRadius = 5;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            AddRange(new Drawable[]
            {
                background = new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = IdleColour,
                },
                new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Padding = new MarginPadding { Horizontal = 10 },
                    Child = CreateContent(),
                },
            });
        }

        protected abstract Drawable CreateContent();

        /// <summary>
        /// Creates the secondary text shown at the end of the row, optionally followed by a star icon.
        /// </summary>
        protected Drawable CreateInfoText(string text, bool withStar) => new FillFlowContainer
        {
            Anchor = Anchor.CentreRight,
            Origin = Anchor.CentreRight,
            AutoSizeAxes = Axes.Both,
            Direction = FillDirection.Horizontal,
            Spacing = new Vector2(3),
            Padding = new MarginPadding { Left = 10 },
            Colour = ColourProvider.Content2,
            Children = new Drawable[]
            {
                new OsuSpriteText
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    Text = text,
                    Font = OsuFont.GetFont(size: 13),
                },
                new SpriteIcon
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    Icon = FontAwesome.Solid.Star,
                    Size = new Vector2(10),
                    Alpha = withStar ? 1 : 0,
                },
            },
        };

        protected static string FormatStarRating(double starRating) => starRating.ToString("0.00", CultureInfo.InvariantCulture);

        protected override bool OnHover(HoverEvent e)
        {
            background.FadeColour(HoverColour, 100, Easing.OutQuint);
            return base.OnHover(e);
        }

        protected override void OnHoverLost(HoverLostEvent e)
        {
            background.FadeColour(IdleColour, 200, Easing.OutQuint);
            base.OnHoverLost(e);
        }
    }
}

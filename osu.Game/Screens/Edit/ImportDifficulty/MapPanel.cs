// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Sprites;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osuTK;

namespace osu.Game.Screens.Edit.ImportDifficulty
{
    /// <summary>
    /// A beatmap set in the <see cref="ImportDifficultyOverlay"/>, which can be expanded to show its difficulties.
    /// </summary>
    public partial class MapPanel : FillFlowContainer
    {
        public readonly BindableBool Expanded = new BindableBool();

        /// <summary>
        /// Invoked with the ID of the clicked difficulty.
        /// </summary>
        public Action<Guid>? DifficultySelected;

        public Guid BeatmapSetID => result.Map.ID;

        private readonly ImportDifficultyOverlay.MapResult result;

        private readonly FillFlowContainer<DifficultyRow> difficultiesFlow;

        public MapPanel(ImportDifficultyOverlay.MapResult result)
        {
            this.result = result;

            RelativeSizeAxes = Axes.X;
            AutoSizeAxes = Axes.Y;
            Direction = FillDirection.Vertical;
            Spacing = new Vector2(2);

            Children = new Drawable[]
            {
                new MapRow(result, Expanded) { Action = Expanded.Toggle },
                difficultiesFlow = new FillFlowContainer<DifficultyRow>
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Direction = FillDirection.Vertical,
                    Spacing = new Vector2(2),
                    Padding = new MarginPadding { Left = 25 },
                    Alpha = 0,
                },
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            Expanded.BindValueChanged(expanded =>
            {
                if (expanded.NewValue && difficultiesFlow.Count == 0)
                {
                    difficultiesFlow.AddRange(result.Difficulties.Select(d => new DifficultyRow(d)
                    {
                        Action = () => DifficultySelected?.Invoke(d.ID),
                    }));
                }

                difficultiesFlow.Alpha = expanded.NewValue ? 1 : 0;
            }, true);
        }

        private partial class MapRow : PickerRow
        {
            private readonly ImportDifficultyOverlay.MapResult result;
            private readonly IBindable<bool> expanded;

            private SpriteIcon chevron = null!;

            public MapRow(ImportDifficultyOverlay.MapResult result, IBindable<bool> expanded)
            {
                this.result = result;
                this.expanded = expanded.GetBoundCopy();
            }

            protected override Drawable CreateContent() => new GridContainer
            {
                RelativeSizeAxes = Axes.Both,
                ColumnDimensions = new[]
                {
                    new Dimension(GridSizeMode.Absolute, 20),
                    new Dimension(),
                    new Dimension(GridSizeMode.AutoSize),
                },
                Content = new[]
                {
                    new[]
                    {
                        chevron = new SpriteIcon
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.Centre,
                            X = 5,
                            Icon = FontAwesome.Solid.ChevronRight,
                            Size = new Vector2(10),
                            Colour = ColourProvider.Content2,
                        },
                        new TruncatingSpriteText
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            RelativeSizeAxes = Axes.X,
                            Text = result.Map.DisplayText,
                            Font = OsuFont.GetFont(size: 15),
                        },
                        createSummary(),
                    },
                },
            };

            protected override void LoadComplete()
            {
                base.LoadComplete();

                expanded.BindValueChanged(e => chevron.RotateTo(e.NewValue ? 90 : 0, 200, Easing.OutQuint), true);
            }

            private Drawable createSummary()
            {
                int count = result.Difficulties.Count;
                string text = count == 1 ? "1 diff" : $"{count} diffs";

                var starRatings = result.Difficulties.Select(d => d.StarRating).Where(s => s >= 0).ToList();

                if (starRatings.Count == 0)
                    return CreateInfoText(text, false);

                string min = FormatStarRating(starRatings.Min());
                string max = FormatStarRating(starRatings.Max());

                return CreateInfoText(min == max ? $"{text} · {min}" : $"{text} · {min}–{max}", true);
            }
        }
    }
}

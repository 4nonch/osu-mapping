// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Logging;
using osu.Framework.Threading;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Overlays;
using osu.Game.Rulesets;
using osuTK;
using Realms;

namespace osu.Game.Screens.Edit.ImportDifficulty
{
    /// <summary>
    /// Lets the user pick a difficulty from the local beatmap library, for importing it into the beatmap set being edited.
    /// </summary>
    public partial class ImportDifficultyOverlay : OsuFocusedOverlayContainer
    {
        public const int MAPS_PER_PAGE = 100;

        /// <summary>
        /// Invoked with the ID of the selected difficulty.
        /// </summary>
        public Action<Guid>? Selected;

        private readonly RulesetInfo ruleset;
        private readonly Guid excludedBeatmapSetID;

        [Resolved]
        private RealmAccess realm { get; set; } = null!;

        [Resolved]
        private OverlayColourProvider colourProvider { get; set; } = null!;

        private BasicSearchTextBox searchTextBox = null!;
        private FillFlowContainer<MapPanel> mapsFlow = null!;
        private RoundedButton showMoreButton = null!;
        private OsuSpriteText statusText = null!;

        private List<MapEntry>? maps;
        private ScheduledDelegate? pendingFilter;
        private CancellationTokenSource? filterCancellation;

        private List<MapResult> results = new List<MapResult>();
        private string? resultsQuery;
        private MapResult? autoExpandedResult;
        private MapPanel? expandedPanel;

        // the editor dims itself behind this overlay (see `Editor.ShowImportDifficultyPicker()`); the game-wide dim would also dim the overlay.
        protected override bool DimMainContent => false;

        protected override string PopInSampleName => @"UI/overlay-big-pop-in";
        protected override string PopOutSampleName => @"UI/overlay-big-pop-out";

        /// <param name="ruleset">Only difficulties of this ruleset are listed.</param>
        /// <param name="excludedBeatmapSetID">Difficulties of this beatmap set (the one being edited) are not listed.</param>
        public ImportDifficultyOverlay(RulesetInfo ruleset, Guid excludedBeatmapSetID)
        {
            this.ruleset = ruleset;
            this.excludedBeatmapSetID = excludedBeatmapSetID;

            Anchor = Anchor.Centre;
            Origin = Anchor.Centre;

            RelativeSizeAxes = Axes.Both;
            Size = new Vector2(0.6f, 0.8f);

            Masking = true;
            CornerRadius = 10;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            Children = new Drawable[]
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = colourProvider.Background5,
                },
                new GridContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    Padding = new MarginPadding(15),
                    RowDimensions = new[]
                    {
                        new Dimension(GridSizeMode.AutoSize),
                        new Dimension(GridSizeMode.AutoSize),
                        new Dimension(GridSizeMode.AutoSize),
                        new Dimension(),
                    },
                    Content = new[]
                    {
                        new Drawable[]
                        {
                            new Container
                            {
                                RelativeSizeAxes = Axes.X,
                                AutoSizeAxes = Axes.Y,
                                Padding = new MarginPadding { Bottom = 10 },
                                Children = new Drawable[]
                                {
                                    new OsuSpriteText
                                    {
                                        Text = "Import difficulty from another beatmap",
                                        Font = OsuFont.GetFont(size: 24, weight: FontWeight.Bold),
                                    },
                                    new IconButton
                                    {
                                        Anchor = Anchor.CentreRight,
                                        Origin = Anchor.CentreRight,
                                        Icon = FontAwesome.Solid.Times,
                                        Scale = new Vector2(0.8f),
                                        Action = Hide,
                                    },
                                }
                            },
                        },
                        new Drawable[]
                        {
                            searchTextBox = new SearchBox
                            {
                                RelativeSizeAxes = Axes.X,
                                Height = 40,
                                HoldFocus = true,
                                ReleaseFocusOnCommit = false,
                                PlaceholderText = "Search by artist, title, difficulty name, creator, source or tags",
                            },
                        },
                        new Drawable[]
                        {
                            statusText = new OsuSpriteText
                            {
                                Margin = new MarginPadding { Vertical = 8 },
                                Font = OsuFont.GetFont(size: 14),
                                Colour = colourProvider.Content2,
                                Text = "Loading beatmaps...",
                            },
                        },
                        new Drawable[]
                        {
                            new OsuScrollContainer
                            {
                                RelativeSizeAxes = Axes.Both,
                                Child = new FillFlowContainer
                                {
                                    RelativeSizeAxes = Axes.X,
                                    AutoSizeAxes = Axes.Y,
                                    Direction = FillDirection.Vertical,
                                    Spacing = new Vector2(10),
                                    Children = new Drawable[]
                                    {
                                        mapsFlow = new FillFlowContainer<MapPanel>
                                        {
                                            RelativeSizeAxes = Axes.X,
                                            AutoSizeAxes = Axes.Y,
                                            Direction = FillDirection.Vertical,
                                            Spacing = new Vector2(2),
                                        },
                                        showMoreButton = new RoundedButton
                                        {
                                            Anchor = Anchor.TopCentre,
                                            Origin = Anchor.TopCentre,
                                            Width = 200,
                                            Text = "Show more",
                                            Alpha = 0,
                                            Action = showMore,
                                        },
                                    },
                                },
                            },
                        },
                    },
                },
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            searchTextBox.Current.BindValueChanged(_ =>
            {
                pendingFilter?.Cancel();
                pendingFilter = Scheduler.AddDelayed(updateResults, 150);
            });

            searchTextBox.OnCommit += (_, _) =>
            {
                // allow quickly importing the only match with the keyboard, unless the displayed results are outdated.
                if (resultsQuery != searchTextBox.Current.Value)
                    return;

                var difficulties = results.SelectMany(r => r.Difficulties).Take(2).ToList();

                if (difficulties.Count == 1)
                    Selected?.Invoke(difficulties[0].ID);
            };

            Task.Run(() => realm.Run(r => r.All<BeatmapInfo>()
                                           .Filter($@"{nameof(BeatmapInfo.BeatmapSet)}.{nameof(BeatmapSetInfo.DeletePending)} == false"
                                                   + $@" AND {nameof(BeatmapInfo.BeatmapSet)}.{nameof(BeatmapSetInfo.Protected)} == false"
                                                   + $@" AND {nameof(BeatmapInfo.Hidden)} == false"
                                                   + $@" AND {nameof(BeatmapInfo.Ruleset)}.{nameof(RulesetInfo.ShortName)} == $0"
                                                   + $@" AND {nameof(BeatmapInfo.BeatmapSet)}.{nameof(BeatmapSetInfo.ID)} != $1",
                                               ruleset.ShortName, excludedBeatmapSetID)
                                           .AsEnumerable()
                                           .GroupBy(b => b.BeatmapSet!.ID)
                                           .Select(g => new MapEntry(g.Key, g.ToList()))
                                           .OrderBy(m => m.Artist, StringComparer.OrdinalIgnoreCase)
                                           .ThenBy(m => m.Title, StringComparer.OrdinalIgnoreCase)
                                           .ToList()))
                .ContinueWith(t =>
                {
                    if (t.Exception != null)
                        Logger.Error(t.Exception, "Failed to list beatmaps for difficulty import.");

                    Schedule(() =>
                    {
                        maps = t.Exception == null ? t.GetResultSafely() : new List<MapEntry>();
                        updateResults();
                    });
                });
        }

        private void updateResults()
        {
            if (maps == null)
                return;

            filterCancellation?.Cancel();

            var cancellation = filterCancellation = new CancellationTokenSource();
            var allMaps = maps;
            string query = searchTextBox.Current.Value;
            string[] terms = query.Split(' ', StringSplitOptions.RemoveEmptyEntries);

            Task.Run(() => allMaps.Select(m =>
                {
                    cancellation.Token.ThrowIfCancellationRequested();
                    return m.Filter(terms);
                }).OfType<MapResult>().ToList(), cancellation.Token)
                .ContinueWith(t => Schedule(() =>
                {
                    if (!cancellation.IsCancellationRequested)
                        displayResults(query, t.GetResultSafely());
                }), TaskContinuationOptions.OnlyOnRanToCompletion);
        }

        private void displayResults(string query, List<MapResult> newResults)
        {
            results = newResults;
            resultsQuery = query;
            // only one map can be expanded, so only the first map matching by difficulty name is expanded automatically.
            autoExpandedResult = results.FirstOrDefault(r => r.MatchedByDifficultyName);
            expandedPanel = null;

            mapsFlow.Clear();
            showMore();

            if (maps!.Count == 0)
                statusText.Text = $"No other {ruleset.Name} beatmaps found in the library.";
            else if (results.Count == 0)
                statusText.Text = "No beatmaps match the search.";
            else
                statusText.Text = $"{results.Count} matching {(results.Count == 1 ? "map" : "maps")}. Click a map to show its difficulties.";
        }

        private void showMore()
        {
            foreach (var result in results.Skip(mapsFlow.Count).Take(MAPS_PER_PAGE))
            {
                var panel = new MapPanel(result) { DifficultySelected = id => Selected?.Invoke(id) };

                panel.Expanded.BindValueChanged(e => onExpandedChanged(panel, e.NewValue));
                mapsFlow.Add(panel);

                if (result == autoExpandedResult && expandedPanel == null)
                    panel.Expanded.Value = true;
            }

            showMoreButton.Alpha = mapsFlow.Count < results.Count ? 1 : 0;
        }

        private void onExpandedChanged(MapPanel panel, bool expanded)
        {
            if (!expanded)
            {
                if (expandedPanel == panel)
                    expandedPanel = null;

                return;
            }

            var previous = expandedPanel;
            expandedPanel = panel;

            if (previous != null)
                previous.Expanded.Value = false;
        }

        protected override void PopIn()
        {
            this.FadeIn(300, Easing.OutQuint);
            this.ScaleTo(0.95f).Then().ScaleTo(1, 300, Easing.OutQuint);
        }

        protected override void PopOut()
        {
            base.PopOut();

            this.FadeOut(200, Easing.OutQuint);
            this.ScaleTo(0.95f, 200, Easing.OutQuint);
        }

        protected override void Dispose(bool isDisposing)
        {
            filterCancellation?.Cancel();
            base.Dispose(isDisposing);
        }

        private partial class SearchBox : BasicSearchTextBox
        {
            protected override bool AllowCommit => true;
        }

        /// <summary>
        /// A beatmap set with its eligible difficulties, detached from realm.
        /// </summary>
        public class MapEntry
        {
            public readonly Guid ID;
            public readonly string Artist;
            public readonly string Title;
            public readonly string DisplayText;

            /// <summary>
            /// Eligible difficulties, sorted by star rating.
            /// </summary>
            public readonly IReadOnlyList<DifficultyEntry> Difficulties;

            private readonly string searchText;

            public MapEntry(Guid id, IReadOnlyList<BeatmapInfo> beatmaps)
            {
                var metadata = beatmaps[0].Metadata;

                ID = id;
                Artist = metadata.Artist;
                Title = metadata.Title;
                DisplayText = $"{metadata.Artist} - {metadata.Title} ({metadata.Author.Username})";
                Difficulties = beatmaps.Select(b => new DifficultyEntry(b.ID, b.DifficultyName, b.StarRating)).OrderBy(d => d.StarRating).ToList();

                // metadata is stored per difficulty, so it may differ within a set.
                searchText = string.Join(' ', beatmaps.Select(b => b.Metadata)
                                                      .SelectMany(m => new[] { m.Artist, m.ArtistUnicode, m.Title, m.TitleUnicode, m.Author.Username, m.Source, m.Tags })
                                                      .Distinct());
            }

            /// <summary>
            /// Matches all <paramref name="terms"/> against the map's metadata and the difficulty names.
            /// </summary>
            /// <returns>The map with its matching difficulties, or <c>null</c> if no difficulty matches.</returns>
            public MapResult? Filter(string[] terms)
            {
                string[] difficultyTerms = terms.Where(t => !searchText.Contains(t, StringComparison.OrdinalIgnoreCase)).ToArray();

                if (difficultyTerms.Length == 0)
                    return new MapResult(this, Difficulties, false);

                var difficulties = Difficulties.Where(d => difficultyTerms.All(t => d.Name.Contains(t, StringComparison.OrdinalIgnoreCase))).ToList();
                return difficulties.Count > 0 ? new MapResult(this, difficulties, true) : null;
            }
        }

        public record DifficultyEntry(Guid ID, string Name, double StarRating);

        /// <param name="Map">The matching map.</param>
        /// <param name="Difficulties">The difficulties of the map to show.</param>
        /// <param name="MatchedByDifficultyName">Whether some search terms only matched difficulty names, rather than the map's metadata.</param>
        public record MapResult(MapEntry Map, IReadOnlyList<DifficultyEntry> Difficulties, bool MatchedByDifficultyName);
    }
}

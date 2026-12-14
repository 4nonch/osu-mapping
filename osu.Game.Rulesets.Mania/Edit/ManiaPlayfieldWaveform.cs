// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Diagnostics;
using osu.Framework.Allocation;
using osu.Framework.Audio.Track;
using osu.Framework.Bindables;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Extensions.ObjectExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Audio;
using osu.Framework.Graphics.Containers;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Graphics;
using osu.Game.Rulesets.UI.Scrolling;
using osu.Game.Rulesets.UI.Scrolling.Algorithms;
using osu.Game.Screens.Edit;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Rulesets.Mania.Edit
{
    /// <summary>
    /// The track's waveform drawn vertically behind the notes of a stage, scrolling along with them.
    /// Only shown while the playfield scrolls at a constant speed ("Show speed changes" off),
    /// since with speed changes applied there is no single scale that lines it up with the notes.
    /// </summary>
    /// <remarks>
    /// The graph covers the whole track, and <see cref="WaveformGraph"/> resamples the whole track whenever its size changes.
    /// To not do that on every frame of a zoom animation, the graph keeps its last settled size while the zoom changes,
    /// and is stretched to the current size by its parent until the zoom has stopped changing for <see cref="SETTLE_DELAY"/>.
    /// </remarks>
    public partial class ManiaPlayfieldWaveform : CompositeDrawable
    {
        /// <summary>
        /// How long the size the graph should be at must stay unchanged before the graph is resampled at that size.
        /// </summary>
        /// <remarks>
        /// Long enough to cover the gaps between the notches of a mouse wheel scroll, so that a multi-notch zoom resamples once at its end,
        /// short enough that the exact (unstretched) graph is back soon after.
        /// The stretched graph is almost indistinguishable from it in the meantime.
        /// Measured in real time, as this drawable runs on the editor's clock which is paused while mapping.
        /// </remarks>
        public const double SETTLE_DELAY = 150;

        /// <summary>
        /// The largest stretch (or its inverse) applied before resampling regardless of <see cref="SETTLE_DELAY"/>, e.g. during a long continuous zoom.
        /// Beyond this the graph's anti-aliasing (which doesn't handle non-uniform scale under rotation) and level of detail would be noticeably off.
        /// </summary>
        public const float MAX_STRETCH = 2;

        private readonly ScrollingHitObjectContainer hitObjectContainer;

        /// <summary>
        /// Rotated and positioned so that its X axis is time on the playfield.
        /// Sized to the settled size of the graph, and scaled from that to the current size.
        /// </summary>
        private readonly Container stretchContainer;

        internal PlayfieldWaveformGraph Graph { get; private set; }

        /// <summary>
        /// A graph replaced by <see cref="Graph"/>, still drawn until <see cref="Graph"/> has its first points, so that the waveform doesn't blink out meanwhile.
        /// </summary>
        private PlayfieldWaveformGraph? retiringGraph;

        [Resolved]
        private IBindable<WorkingBeatmap> beatmap { get; set; } = null!;

        [Resolved]
        private IScrollingInfo scrollingInfo { get; set; } = null!;

        [Resolved(canBeNull: true)]
        private EditorClock? editorClock { get; set; }

        private Bindable<float> opacity = null!;

        private Color4 baseColour, lowColour, midColour, highColour;

        /// <summary>
        /// Whether the graph has to be brought to the exact size on the next frame it's shown (on first show, after being hidden, or after a track change).
        /// </summary>
        private bool settleImmediately = true;

        private double settledTrackLength;

        /// <summary>
        /// The size the graph should currently be at, and when it last changed.
        /// </summary>
        private Vector2 targetSize;

        private long targetChangedTimestamp;

        private int? requestedPointCount;

        /// <summary>
        /// The most points the current graph instance has been asked to generate.
        /// Its draw nodes keep buffers of this size for as long as it lives.
        /// </summary>
        private int peakPointCount;

        public ManiaPlayfieldWaveform(ScrollingHitObjectContainer hitObjectContainer)
        {
            this.hitObjectContainer = hitObjectContainer;

            RelativeSizeAxes = Axes.Both;
            Masking = true;

            InternalChild = stretchContainer = new Container
            {
                // The graph runs along its X axis. It is rotated by ±90° around its left edge so that X becomes time on the playfield.
                Origin = Anchor.CentreLeft,
                Child = Graph = new PlayfieldWaveformGraph(),
            };
        }

        [BackgroundDependencyLoader]
        private void load(OsuColour colours, OsuConfigManager config)
        {
            baseColour = colours.Blue.Opacity(0.2f);
            lowColour = colours.BlueLighter;
            midColour = colours.BlueDark;
            highColour = colours.BlueDarker;

            applyColours(Graph);

            opacity = config.GetBindable<float>(OsuSetting.EditorPlayfieldWaveformOpacity);

            if (editorClock != null)
                editorClock.TrackChanged += updateWaveform;

            updateWaveform();
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            // Set directly rather than faded: this drawable runs on the editor's clock, and transforms don't advance while it's paused.
            opacity.BindValueChanged(o => Alpha = o.NewValue, true);
        }

        private void updateWaveform()
        {
            Graph.Waveform = beatmap.Value.Waveform;

            // Setting a new waveform resamples it at the graph's current size.
            requestedPointCount = null;
            settleImmediately = true;
        }

        protected override void Update()
        {
            base.Update();

            double trackLength = beatmap.Value.Track.Length;

            if (trackLength <= 0 || scrollingInfo.Algorithm.Value is not ConstantScrollAlgorithm || hitObjectContainer.DrawHeight <= 0 || DrawWidth <= 0)
            {
                Graph.Alpha = 0;
                removeRetiringGraph();
                settleImmediately = true;
                return;
            }

            Graph.Alpha = 1;

            if (retiringGraph != null && (Graph.RegenerationCount > 0 || Graph.Waveform == null))
                removeRetiringGraph();

            // Same visual offset as the timeline's waveform.
            double startTime = -Editor.WAVEFORM_VISUAL_OFFSET;
            double endTime = trackLength - Editor.WAVEFORM_VISUAL_OFFSET;

            float startY = ToLocalSpace(hitObjectContainer.ScreenSpacePositionAtTime(startTime)).Y;

            // Computed from the scroll speed rather than from two positions, so that it stays exactly the same from frame to frame.
            var newTargetSize = new Vector2(hitObjectContainer.LengthAtTime(startTime, endTime), DrawWidth);

            if (newTargetSize != targetSize)
            {
                targetSize = newTargetSize;
                targetChangedTimestamp = Stopwatch.GetTimestamp();
            }

            Vector2 settledSize = stretchContainer.Size;

            if (settleImmediately || trackLength != settledTrackLength)
                settle(trackLength);
            else if (targetSize != settledSize)
            {
                Vector2 stretch = Vector2.Divide(targetSize, settledSize);

                if (Stopwatch.GetElapsedTime(targetChangedTimestamp).TotalMilliseconds >= SETTLE_DELAY
                    || Math.Max(stretch.X, stretch.Y) > MAX_STRETCH
                    || Math.Min(stretch.X, stretch.Y) < 1 / MAX_STRETCH)
                    settle(trackLength);
            }

            settledSize = stretchContainer.Size;

            // Exactly 1 once settled.
            stretchContainer.Scale = Vector2.Divide(targetSize, settledSize);
            stretchContainer.Position = new Vector2(DrawWidth / 2, startY);

            // With downward scroll later times are further up the screen.
            stretchContainer.Rotation = scrollingInfo.Direction.Value == ScrollingDirection.Down ? -90 : 90;
        }

        /// <summary>
        /// Brings the graph to <see cref="targetSize"/>, which resamples it once.
        /// </summary>
        private void settle(double trackLength)
        {
            settleImmediately = false;
            settledTrackLength = trackLength;

            bool sizeChanged = stretchContainer.Size != targetSize;

            // The graph generates ceil(width) * Resolution points (truncated).
            int widthPoints = (int)Math.Ceiling(targetSize.X);

            // The source waveform has a point per millisecond of track. More points than that add no detail.
            int pointCount = Math.Min(widthPoints, (int)Math.Floor(trackLength));

            // The graph only remembers the size it last generated at when it actually generates.
            // If the size changes but the point count doesn't, it would check for a regeneration on every frame from then on, allocating each time.
            // Asking for one point less makes it generate once and be done with it.
            if (sizeChanged && pointCount == requestedPointCount && pointCount > 1)
                pointCount--;

            pointCount = Math.Max(0, pointCount);

            // Adding half a point keeps the truncated product exact despite float rounding.
            float resolution = pointCount >= widthPoints || widthPoints == 0 ? 1 : (float)((pointCount + 0.5) / widthPoints);

            if (pointCount * 2 < peakPointCount)
            {
                // The graph's draw nodes never shrink their point buffers. Drop them by replacing the graph.
                removeRetiringGraph();

                retiringGraph = Graph;

                Graph = new PlayfieldWaveformGraph { Waveform = retiringGraph.Waveform };
                applyColours(Graph);
                stretchContainer.Add(Graph);

                // Keeps drawing the points it has (stretched to the new size like before settling), without resampling.
                retiringGraph.Waveform = null;

                peakPointCount = 0;
                requestedPointCount = null;
            }

            // Both of these only queue a regeneration for the graph's next update, so changing both resamples once.
            Graph.Resolution = resolution;
            stretchContainer.Size = targetSize;

            requestedPointCount = pointCount;
            peakPointCount = Math.Max(peakPointCount, pointCount);
        }

        private void removeRetiringGraph()
        {
            if (retiringGraph == null)
                return;

            stretchContainer.Remove(retiringGraph, true);
            retiringGraph = null;
        }

        private void applyColours(WaveformGraph graph)
        {
            graph.BaseColour = baseColour;
            graph.LowColour = lowColour;
            graph.MidColour = midColour;
            graph.HighColour = highColour;
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            if (editorClock.IsNotNull())
                editorClock.TrackChanged -= updateWaveform;
        }

        internal partial class PlayfieldWaveformGraph : WaveformGraph
        {
            /// <summary>
            /// How many times this graph has been resampled.
            /// </summary>
            internal int RegenerationCount { get; private set; }

            /// <summary>
            /// The number of points this graph was last resampled to.
            /// </summary>
            internal int RegeneratedPointCount { get; private set; }

            public PlayfieldWaveformGraph()
            {
                RelativeSizeAxes = Axes.Both;
            }

            protected override void OnWaveformRegenerated(Waveform waveform)
            {
                base.OnWaveformRegenerated(waveform);

                RegenerationCount++;
                RegeneratedPointCount = waveform.GetPoints().Length;
            }
        }
    }
}

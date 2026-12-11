// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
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

namespace osu.Game.Rulesets.Mania.Edit
{
    /// <summary>
    /// The track's waveform drawn vertically behind the notes of a stage, scrolling along with them.
    /// Only shown while the playfield scrolls at a constant speed ("Show speed changes" off),
    /// since with speed changes applied there is no single scale that lines it up with the notes.
    /// </summary>
    public partial class ManiaPlayfieldWaveform : CompositeDrawable
    {
        private readonly ScrollingHitObjectContainer hitObjectContainer;
        private readonly WaveformGraph graph;

        [Resolved]
        private IBindable<WorkingBeatmap> beatmap { get; set; } = null!;

        [Resolved]
        private IScrollingInfo scrollingInfo { get; set; } = null!;

        [Resolved(canBeNull: true)]
        private EditorClock? editorClock { get; set; }

        private Bindable<float> opacity = null!;

        public ManiaPlayfieldWaveform(ScrollingHitObjectContainer hitObjectContainer)
        {
            this.hitObjectContainer = hitObjectContainer;

            RelativeSizeAxes = Axes.Both;
            Masking = true;

            InternalChild = graph = new WaveformGraph
            {
                // The graph runs along its X axis. It is rotated by ±90° around its left edge so that X becomes time on the playfield.
                Origin = Anchor.CentreLeft,
            };
        }

        [BackgroundDependencyLoader]
        private void load(OsuColour colours, OsuConfigManager config)
        {
            graph.BaseColour = colours.Blue.Opacity(0.2f);
            graph.LowColour = colours.BlueLighter;
            graph.MidColour = colours.BlueDark;
            graph.HighColour = colours.BlueDarker;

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

        private void updateWaveform() => graph.Waveform = beatmap.Value.Waveform;

        protected override void Update()
        {
            base.Update();

            double trackLength = beatmap.Value.Track.Length;

            if (trackLength <= 0 || scrollingInfo.Algorithm.Value is not ConstantScrollAlgorithm || hitObjectContainer.DrawHeight <= 0)
            {
                graph.Alpha = 0;
                return;
            }

            graph.Alpha = 1;

            // Same visual offset as the timeline's waveform.
            double startTime = -Editor.WAVEFORM_VISUAL_OFFSET;
            double endTime = trackLength - Editor.WAVEFORM_VISUAL_OFFSET;

            float startY = ToLocalSpace(hitObjectContainer.ScreenSpacePositionAtTime(startTime)).Y;

            // Computed from the scroll speed rather than from two positions, so that it stays exactly the same from frame to frame.
            // A changing size makes the graph regenerate.
            graph.Width = hitObjectContainer.LengthAtTime(startTime, endTime);
            graph.Height = DrawWidth;
            graph.Position = new Vector2(DrawWidth / 2, startY);

            // With downward scroll later times are further up the screen.
            graph.Rotation = scrollingInfo.Direction.Value == ScrollingDirection.Down ? -90 : 90;
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            if (editorClock.IsNotNull())
                editorClock.TrackChanged -= updateWaveform;
        }
    }
}

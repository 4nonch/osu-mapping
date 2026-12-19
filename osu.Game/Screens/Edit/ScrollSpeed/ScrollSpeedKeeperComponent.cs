// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Extensions;
using osu.Game.Overlays;
using osu.Game.Overlays.Notifications;

namespace osu.Game.Screens.Edit.ScrollSpeed
{
    /// <summary>
    /// Applies <see cref="ScrollSpeedKeeper"/> right before each change becomes an undo step. Undo and redo only take a new state.
    /// </summary>
    public partial class ScrollSpeedKeeperComponent : Component
    {
        public readonly BindableBool Enabled = new BindableBool();

        /// <summary>
        /// Raised when the rule changed green lines.
        /// </summary>
        public event Action<ScrollSpeedKeeper.Result>? Kept;

        private readonly EditorBeatmap beatmap;
        private readonly BeatmapEditorChangeHandlerWithCommitHook changeHandler;
        private readonly Action saveState;

        private ScrollSpeedKeeper.State state;
        private bool changingControlPoints;

        [Resolved]
        private INotificationOverlay? notifications { get; set; }

        public ScrollSpeedKeeperComponent(EditorBeatmap beatmap, BeatmapEditorChangeHandlerWithCommitHook changeHandler)
        {
            this.beatmap = beatmap;
            this.changeHandler = changeHandler;
            saveState = changeHandler.SaveState;
            state = capture();

            // not on load: the editor saves its first state before that.
            changeHandler.Committing += onCommitting;
            changeHandler.OnStateChange += onStateChange;
            beatmap.ControlPointInfo.ControlPointsChanged += onControlPointsChanged;
            Enabled.BindValueChanged(_ => onStateChange());
        }

        private double baseBpm => ScrollSpeedKeeper.BaseBpm(beatmap);

        /// <summary>
        /// Switches on and applies the rule right away, as one undo step if anything changes.
        /// </summary>
        public void SwitchOn()
        {
            Enabled.Value = true;

            // an empty edit: the rule runs at its commit.
            beatmap.BeginChange();
            beatmap.EndChange();

            notifications?.Post(new SimpleNotification { Text = $"Scroll speed: kept at {formatBpm(baseBpm)} BPM" });
        }

        private void onCommitting()
        {
            if (Enabled.Value)
            {
                changingControlPoints = true;
                var result = ScrollSpeedKeeper.Keep(state, beatmap, baseBpm);
                changingControlPoints = false;

                if (result.ChangedGreenLines > 0)
                {
                    notify(result);
                    Kept?.Invoke(result);
                }
            }

            state = capture();
        }

        // after loading, undo/redo and switching on.
        private void onStateChange()
        {
            if (Enabled.Value)
            {
                changingControlPoints = true;
                ScrollSpeedKeeper.MakeGreenLinesExplicit(beatmap, baseBpm);
                changingControlPoints = false;
            }

            state = capture();
        }

        // some timing screen controls change control points without saving a state (e.g. unticking "Effect"),
        // so save one, to apply the rule. A no-op if the change was saved anyway.
        private void onControlPointsChanged()
        {
            if (!Enabled.Value || changingControlPoints || changeHandler.TransactionActive || !IsLoaded)
                return;

            Scheduler.AddOnce(saveState);
        }

        private ScrollSpeedKeeper.State capture() => ScrollSpeedKeeper.Capture(beatmap, baseBpm);

        private void notify(ScrollSpeedKeeper.Result result)
        {
            if (result.BaseChanged)
                notifications?.Post(new SimpleNotification { Text = $"Scroll speed: base BPM now {formatBpm(result.NewBase)}, green lines recalculated" });

            // capped at the maximum: the BPM is too low for the base, at the minimum: too high.
            var cappedAtMax = result.ClampedTimes.Where(t => beatmap.ControlPointInfo.EffectPointAt(t).ScrollSpeed >= EffectControlPoint.DEFAULT.ScrollSpeedBindable.MaxValue).ToList();
            postError("low", cappedAtMax);
            postError("high", result.ClampedTimes.Except(cappedAtMax).ToList());

            void postError(string tooLowOrHigh, IReadOnlyList<double> times)
            {
                const int max_listed = 10;

                if (times.Count == 0)
                    return;

                string listed = string.Join(", ", times.Take(max_listed).Select(t => t.ToEditorFormattedString()));
                if (times.Count > max_listed)
                    listed += $" and {times.Count - max_listed} more";

                notifications?.Post(new SimpleErrorNotification { Text = $"BPM too {tooLowOrHigh} to keep scroll speed: {listed}" });
            }
        }

        private static string formatBpm(double bpm) => bpm.ToString("0.##", CultureInfo.InvariantCulture);

        protected override void Dispose(bool isDisposing)
        {
            changeHandler.Committing -= onCommitting;
            changeHandler.OnStateChange -= onStateChange;
            beatmap.ControlPointInfo.ControlPointsChanged -= onControlPointsChanged;
            base.Dispose(isDisposing);
        }
    }
}

// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Game.Audio.BeatDetection;
using osu.Game.Audio.BeatDetection.Inference;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Extensions;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Overlays;
using osu.Game.Overlays.Notifications;
using osuTK;

namespace osu.Game.Screens.Edit.Timing
{
    /// <summary>
    /// Detects the timing of the beatmap's track with the Beat This! model and replaces the beatmap's timing points with the result.
    /// </summary>
    public partial class DetectTimingButton : RoundedButton
    {
        [Resolved]
        private EditorBeatmap editorBeatmap { get; set; } = null!;

        [Resolved]
        private IBindable<WorkingBeatmap> working { get; set; } = null!;

        [Resolved]
        private Bindable<ControlPointGroup?> selectedGroup { get; set; } = null!;

        [Resolved]
        private INotificationOverlay? notifications { get; set; }

        [Resolved]
        private IDialogOverlay? dialogOverlay { get; set; }

        [Resolved]
        private Storage storage { get; set; } = null!;

        [Resolved]
        private OsuGame? game { get; set; }

        private const string model_folder = "beat-this";
        private const string model_page_url = "https://huggingface.co/musetric/beat-this-onnx";

        private CancellationTokenSource? cancellationSource;

        public DetectTimingButton()
        {
            Text = "Detect timing";
            Action = confirmAndDetect;
            Size = new Vector2(130, 30);
            Margin = new MarginPadding { Left = 5 };
            Anchor = Anchor.CentreLeft;
            Origin = Anchor.CentreLeft;
        }

        private void confirmAndDetect()
        {
            if (!BeatThisModel.IsSupported)
            {
                notifications?.Post(new SimpleErrorNotification { Text = "Detect timing isn't available on Intel Macs: ONNX Runtime, which runs the model, doesn't support them." });
                return;
            }

            var modelStorage = storage.GetStorageForDirectory(model_folder);
            string directory = modelStorage.GetFullPath(string.Empty);
            string? missing = BeatThisModel.FindMissingFile(directory);

            if (missing != null)
            {
                notifications?.Post(new SimpleErrorNotification
                {
                    Text = $"{missing} is missing from {directory}. Download both model files from huggingface.co/musetric/beat-this-onnx into that folder. "
                           + "Click to open the folder and the download page.",
                    Activated = () =>
                    {
                        modelStorage.PresentExternally();
                        game?.OpenUrlExternally(model_page_url);
                        return true;
                    },
                });
                return;
            }

            int existing = editorBeatmap.ControlPointInfo.TimingPoints.Count;

            if (existing == 0 || dialogOverlay == null)
            {
                detect(directory);
                return;
            }

            dialogOverlay.Push(new ReplaceTimingPointsDialog(existing, () => detect(directory)));
        }

        private void detect(string modelDirectory)
        {
            string? audioPath = working.Value.BeatmapSetInfo.GetPathForFile(editorBeatmap.Metadata.AudioFile);
            Stream? audio = audioPath == null ? null : working.Value.GetStream(audioPath);

            if (audio == null)
            {
                notifications?.Post(new SimpleErrorNotification { Text = "The beatmap has no audio file to detect the timing of." });
                return;
            }

            Enabled.Value = false;

            var source = cancellationSource = new CancellationTokenSource();

            var notification = new ProgressNotification
            {
                Text = "Detecting timing...",
                State = ProgressNotificationState.Active,
                CancelRequested = () =>
                {
                    source.Cancel();
                    return true;
                },
            };

            notifications?.Post(notification);

            Task.Run(() => TimingDetector.Detect(modelDirectory, audio, p => notification.Progress = p, source.Token)).ContinueWith(t =>
            {
                if (source.IsCancellationRequested)
                {
                    notification.State = ProgressNotificationState.Cancelled;
                    Schedule(() => Enabled.Value = true);
                    return;
                }

                if (t.Exception != null)
                {
                    Exception e = t.Exception.GetBaseException();
                    Logger.Error(e, "Timing detection failed");
                    notification.Text = $"Timing detection failed: {e.Message}";
                    notification.State = ProgressNotificationState.Cancelled;
                    Schedule(() => Enabled.Value = true);
                    return;
                }

                Schedule(() =>
                {
                    Enabled.Value = true;

                    var result = t.GetResultSafely();

                    if (result.RedLines.Count > 0)
                    {
                        ReplaceTimingPoints(editorBeatmap, result.RedLines);
                        selectedGroup.Value = editorBeatmap.ControlPointInfo.Groups.FirstOrDefault();
                    }

                    string report = FormatReport(result);
                    Logger.Log($"Timing detection: {report}");
                    notification.CompletionText = report;
                    notification.State = ProgressNotificationState.Completed;
                });
            });
        }

        /// <summary>
        /// Replaces all timing points of the beatmap with <paramref name="redLines"/> (4/4, converted with <see cref="ToMapTime"/>) as one undoable change.
        /// Other control points are kept.
        /// </summary>
        public static void ReplaceTimingPoints(EditorBeatmap beatmap, IEnumerable<DetectedRedLine> redLines)
        {
            var controlPoints = beatmap.ControlPointInfo;

            beatmap.BeginChange();

            foreach (var group in controlPoints.Groups.ToArray())
            {
                var timingPoint = group.ControlPoints.OfType<TimingControlPoint>().SingleOrDefault();

                if (timingPoint == null)
                    continue;

                if (group.ControlPoints.Count == 1)
                    controlPoints.RemoveGroup(group);
                else
                    group.Remove(timingPoint);
            }

            foreach (var line in redLines)
                controlPoints.Add(ToMapTime(line.Time), new TimingControlPoint { BeatLength = 60000 / line.Bpm });

            beatmap.UpdateAllHitObjects();
            beatmap.EndChange();
        }

        /// <summary>
        /// A short summary of the result: the number of timing points, then the doubtful ones and the ranges to check by ear.
        /// </summary>
        public static string FormatReport(TimingAnalysisResult result)
        {
            var report = new StringBuilder(result.RedLines.Count == 0
                ? "No constant tempo found, timing points left unchanged."
                : $"Replaced timing points with {result.RedLines.Count} detected.");

            foreach (var line in result.RedLines.Where(l => l.LowConfidence))
                report.Append($"\nLow confidence at {ToMapTime(line.Time).ToEditorFormattedString()} ({line.Bpm:0.##} BPM): {describe(line)}");

            foreach (var region in result.CheckRegions)
                report.Append($"\nCheck {ToMapTime(region.From * 1000).ToEditorFormattedString()}–{ToMapTime(region.To * 1000).ToEditorFormattedString()}: {region.Reason}");

            return report.ToString();
        }

        /// <summary>
        /// Converts a detected time (audio time, ms) to map time.
        /// osu! map time assumes 20 ms of output latency, see <see cref="Editor.WAVEFORM_VISUAL_OFFSET"/>.
        /// </summary>
        public static double ToMapTime(double audioTime) => audioTime - Editor.WAVEFORM_VISUAL_OFFSET;

        private static string describe(DetectedRedLine line)
        {
            var parts = new List<string>();

            if (line.AlternativeTime is int alternative)
                parts.Add($"if the off-beats are the beats, offset {ToMapTime(alternative).ToEditorFormattedString()}");

            if (line.FirstDownbeatTime is int downbeat)
                parts.Add($"first bar starts at {ToMapTime(downbeat).ToEditorFormattedString()}");

            if (line.Note.Length > 0)
                parts.Add(line.Note);

            return string.Join("; ", parts);
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);
            cancellationSource?.Cancel();
        }
    }
}

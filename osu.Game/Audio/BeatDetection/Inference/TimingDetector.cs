// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using System.Threading;
using osu.Game.Audio.BeatDetection.Decoding;

namespace osu.Game.Audio.BeatDetection.Inference
{
    public static class TimingDetector
    {
        /// <summary>
        /// Detects red lines in an audio file: decode, Beat This! model, <see cref="TimingAnalysis"/>.
        /// </summary>
        /// <param name="modelDirectory">The folder with the model files, see <see cref="BeatThisModel.FindMissingFile"/>.</param>
        /// <param name="audio">The audio file. Disposed when done.</param>
        /// <param name="progress">Receives the share of the work done, from 0 to 1.</param>
        /// <param name="cancellationToken">Cancels the detection.</param>
        public static TimingAnalysisResult Detect(string modelDirectory, Stream audio, Action<float>? progress = null, CancellationToken cancellationToken = default)
        {
            float[] samples;

            using (audio)
                samples = BassAudioDecoder.DecodeMono(audio, LogMelSpectrogram.SAMPLE_RATE, cancellationToken);

            progress?.Invoke(0.1f);

            using var model = new BeatThisModel(modelDirectory);
            var prediction = model.Predict(samples, p => progress?.Invoke(0.1f + 0.9f * p), cancellationToken);

            return TimingAnalysis.Analyse(prediction);
        }
    }
}

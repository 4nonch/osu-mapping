// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.ML.OnnxRuntime;

namespace osu.Game.Audio.BeatDetection.Inference
{
    /// <summary>
    /// The Beat This! beat tracking model (CPJKU, ISMIR 2024) on ONNX Runtime, as converted at huggingface.co/musetric/beat-this-onnx.
    /// Port of Beat This! split_predict_aggregate.
    /// </summary>
    public sealed class BeatThisModel : IDisposable
    {
        public const string MODEL_FILENAME = "beat_this.onnx";
        public const string FILTERBANK_FILENAME = "mel-filterbank.bin";

        private const int chunk_size = 1500;
        private const int border_size = 6;

        private readonly LogMelSpectrogram spectrogram;
        private readonly InferenceSession session;

        /// <summary>
        /// Whether ONNX Runtime ships a native library for this platform. It has none for macOS on Intel (x64) since version 1.24.
        /// </summary>
        public static bool IsSupported => !(RuntimeInformation.IsOSPlatform(OSPlatform.OSX) && RuntimeInformation.ProcessArchitecture == Architecture.X64);

        /// <returns>The first model file missing from <paramref name="directory"/>, or null if both are there.</returns>
        public static string? FindMissingFile(string directory) =>
            new[] { MODEL_FILENAME, FILTERBANK_FILENAME }.FirstOrDefault(f => !File.Exists(Path.Combine(directory, f)));

        public BeatThisModel(string directory)
        {
            byte[] filterbankBytes = File.ReadAllBytes(Path.Combine(directory, FILTERBANK_FILENAME));
            spectrogram = new LogMelSpectrogram(MemoryMarshal.Cast<byte, float>(filterbankBytes).ToArray());

            using var options = new SessionOptions
            {
                GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
                LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_ERROR,
            };
            session = new InferenceSession(Path.Combine(directory, MODEL_FILENAME), options);
        }

        /// <param name="samples">Mono audio at <see cref="LogMelSpectrogram.SAMPLE_RATE"/>.</param>
        /// <param name="progress">Receives the share of the work done, from 0 to 1.</param>
        /// <param name="cancellationToken">Checked between chunks.</param>
        public BeatPrediction Predict(float[] samples, Action<float>? progress = null, CancellationToken cancellationToken = default)
        {
            float[] spect = spectrogram.Compute(samples, out int frames);
            progress?.Invoke(0.1f);

            // Beat This! runs audio shorter than one chunk as a single chunk of just its frames plus the borders.
            // That needs a model with a dynamic frame axis. The musetric export declares one, but only works with chunk_size frames.
            if (frames <= chunk_size - 2 * border_size && session.InputMetadata["spect"].Dimensions[1] < 0)
            {
                try
                {
                    return predict(spect, frames, frames + 2 * border_size, progress, cancellationToken);
                }
                catch (OnnxRuntimeException)
                {
                    // a fixed-length model after all: pad to chunk_size below
                }
            }

            return predict(spect, frames, chunk_size, progress, cancellationToken);
        }

        /// <summary>
        /// Runs chunks of <paramref name="length"/> frames overlapping by 2 * <see cref="border_size"/>, the last one aligned to the end.
        /// </summary>
        private BeatPrediction predict(float[] spect, int frames, int length, Action<float>? progress, CancellationToken cancellationToken)
        {
            const int bands = LogMelSpectrogram.MEL_BANDS;

            var starts = new List<int>();
            for (int s = -border_size; s < frames - border_size; s += chunk_size - 2 * border_size)
                starts.Add(s);
            if (frames > chunk_size - 2 * border_size)
                starts[^1] = frames - (chunk_size - border_size);

            float[] beat = new float[frames];
            float[] downbeat = new float[frames];
            Array.Fill(beat, -1000f);
            Array.Fill(downbeat, -1000f);

            float[] chunk = new float[length * bands];
            string[] inputNames = { "spect" };
            string[] outputNames = { "beat", "downbeat" };

            using var runOptions = new RunOptions();

            // in reverse, so that where chunks overlap the earlier one wins (Beat This! "keep_first")
            for (int c = starts.Count - 1; c >= 0; c--)
            {
                cancellationToken.ThrowIfCancellationRequested();

                int s = starts[c];

                Array.Clear(chunk);
                for (int i = Math.Max(0, -s); i < length && s + i < frames; i++)
                    Array.Copy(spect, (s + i) * bands, chunk, i * bands, bands);

                using var input = OrtValue.CreateTensorValueFromMemory(chunk, new long[] { 1, length, bands });
                using var outputs = session.Run(runOptions, inputNames, new[] { input }, outputNames);

                var b = outputs[0].GetTensorDataAsSpan<float>();
                var d = outputs[1].GetTensorDataAsSpan<float>();

                for (int i = border_size; i < length - border_size; i++)
                {
                    if (s + i < 0 || s + i >= frames)
                        continue;

                    beat[s + i] = b[i];
                    downbeat[s + i] = d[i];
                }

                progress?.Invoke(0.1f + 0.9f * (starts.Count - c) / starts.Count);
            }

            return new BeatPrediction(beat, downbeat);
        }

        public void Dispose()
        {
            session.Dispose();
        }
    }
}

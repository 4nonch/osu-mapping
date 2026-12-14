// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using System.Threading;
using ManagedBass;
using osu.Framework.Audio.Callbacks;

namespace osu.Game.Audio.BeatDetection.Decoding
{
    public static class BassAudioDecoder
    {
        /// <summary>
        /// Decodes an audio file with BASS, averages its channels and resamples it to <paramref name="sampleRate"/>.
        /// </summary>
        public static float[] DecodeMono(Stream data, int sampleRate, CancellationToken cancellationToken = default)
        {
            if (Bass.CurrentDevice < 0)
                throw new InvalidOperationException("No audio device is available to decode the track.");

            using var fileCallbacks = new FileCallbacks(new DataStreamFileProcedures(data));

            int stream = Bass.CreateStream(StreamSystem.NoBuffer, BassFlags.Decode | BassFlags.Float, fileCallbacks.Callbacks, fileCallbacks.Handle);

            if (stream == 0)
                throw new InvalidOperationException($"Could not decode the track ({Bass.LastError}).");

            try
            {
                if (!Bass.ChannelGetInfo(stream, out ChannelInfo info))
                    throw new InvalidOperationException($"Could not read the track's format ({Bass.LastError}).");

                int channels = info.Channels;
                long length = Bass.ChannelGetLength(stream);

                float[] mono = new float[Math.Max(0, length / sizeof(float) / channels)];
                float[] buffer = new float[channels * 65536];
                int count = 0;
                int read;

                while ((read = Bass.ChannelGetData(stream, buffer, buffer.Length * sizeof(float))) > 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    int frames = read / sizeof(float) / channels;

                    if (count + frames > mono.Length)
                        Array.Resize(ref mono, Math.Max(count + frames, mono.Length * 2));

                    for (int i = 0; i < frames; i++)
                    {
                        float sum = 0;
                        for (int c = 0; c < channels; c++)
                            sum += buffer[i * channels + c];
                        mono[count + i] = sum / channels;
                    }

                    count += frames;
                }

                if (read < 0 && Bass.LastError != Errors.Ended)
                    throw new InvalidOperationException($"Could not decode the track ({Bass.LastError}).");

                Array.Resize(ref mono, count);
                return Resampler.Resample(mono, info.Frequency, sampleRate);
            }
            finally
            {
                Bass.StreamFree(stream);
            }
        }
    }
}

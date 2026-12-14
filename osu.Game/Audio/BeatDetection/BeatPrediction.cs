// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.Audio.BeatDetection
{
    /// <summary>
    /// Per-frame output of the Beat This! model, at <see cref="FPS"/> frames per second.
    /// Logits above 0 mean "likely".
    /// </summary>
    public class BeatPrediction
    {
        /// <summary>
        /// Model frames per second (22050 Hz audio, hop length 441).
        /// </summary>
        public const double FPS = 50;

        public readonly float[] Beat;
        public readonly float[] Downbeat;

        public BeatPrediction(float[] beat, float[] downbeat)
        {
            Beat = beat;
            Downbeat = downbeat;
        }
    }
}

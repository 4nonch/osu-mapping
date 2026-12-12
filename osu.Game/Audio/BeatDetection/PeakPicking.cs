// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;

namespace osu.Game.Audio.BeatDetection
{
    public static class PeakPicking
    {
        /// <summary>
        /// Port of Beat This! postp_minimal: local maxima over 7 frames with a logit above 0, adjacent peaks merged (running mean).
        /// Each lone peak is then refined by parabolic interpolation of the logits (not in Beat This!).
        /// </summary>
        /// <returns>Peak times in seconds.</returns>
        public static List<double> FindPeaks(float[] logits)
        {
            int n = logits.Length;
            var indices = new List<int>();

            for (int t = 0; t < n; t++)
            {
                float max = float.NegativeInfinity;
                for (int k = Math.Max(0, t - 3); k <= Math.Min(n - 1, t + 3); k++)
                    max = Math.Max(max, logits[k]);

                if (logits[t] == max && logits[t] > 0)
                    indices.Add(t);
            }

            var result = new List<double>();

            for (int i = 0; i < indices.Count;)
            {
                double p = indices[i];
                int count = 1, last = indices[i];

                // same as Beat This! deduplicate_peaks(width=1)
                while (++i < indices.Count && indices[i] - p <= 1)
                {
                    count++;
                    p += (indices[i] - p) / count;
                    last = indices[i];
                }

                if (count == 1 && last > 0 && last < n - 1)
                {
                    double a = logits[last - 1], b = logits[last], d = logits[last + 1], den = a - 2 * b + d;
                    if (den < 0)
                        p = last + 0.5 * (a - d) / den;
                }

                result.Add(p / BeatPrediction.FPS);
            }

            return result;
        }
    }
}

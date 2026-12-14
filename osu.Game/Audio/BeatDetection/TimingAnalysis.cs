// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;

namespace osu.Game.Audio.BeatDetection
{
    /// <summary>
    /// Beats and logits to osu! red lines (one per constant-BPM section) and ranges to check by ear.
    /// Stage 1 (<see cref="TempoSections"/>) finds the sections, stage 2 (this class) finishes each one.
    /// </summary>
    /// <remarks>
    /// Per section (<see cref="Analyse(IReadOnlyList{double}, float[], float[])"/>):
    /// a. <see cref="makeTrack"/>: tempo octave (from the picked beats' intervals) and beat/off-beat phase (from the beat logits): a beat index for every kept beat (.5 = off-beat).
    /// b. <see cref="fitConstant"/>: robust straight line "time = t0 + index * P", BPM rounding.
    /// c. <see cref="gridError"/>: systematic distance of the beats from that line.
    /// d. <see cref="barPhase"/>: which beats start the bars, from the downbeat logits.
    /// e. <see cref="placeLine"/>: red line on the bar start just before the section's first solid beat, strictly after the previous section's last beat.
    /// Then check-by-ear regions.
    /// </remarks>
    public static class TimingAnalysis
    {
        private const double octave_frac = 0.15; // faster tempo octave if its beats cover >= this share of the section
        private const double octave_alt = 0.1; // mention the other octave too if that share is in [octave_alt, octave_sure)
        private const double octave_sure = 0.7;
        private const double phase_share_min = 0.8; // beat probability on the chosen beat vs its off-beat needed for "high"
        private const double bar_min = 0.5; // the bar phase is clear if one beat of the bar carries a downbeat in >= bar_min of the bars (expected value)
        private const double bar_margin = 0.3; // and bar_margin more than any other beat of the bar
        private const double smooth = 2.0; // systematic grid error: residuals averaged over ±smooth s
        private const double drift_share = 0.2; // "drifting" if the grid is off by more than GRID_TOL at this share of the kept beats
        private const double round_dev = 0.010; // a rounded BPM may move the grid by <= 10 ms
        private const int short_section = 16; // fewer kept beats: "short section"

        private const double min_bpm = TempoSections.MIN_BPM;
        private const double max_bpm = TempoSections.MAX_BPM;
        private const double grid_tol = TempoSections.GRID_TOL;
        private const double fps = BeatPrediction.FPS;

        /// <summary>
        /// Runs the analysis on the model's output, with beats picked by parabolic-interpolated peak picking.
        /// </summary>
        public static TimingAnalysisResult Analyse(BeatPrediction prediction) =>
            Analyse(PeakPicking.FindPeaks(prediction.Beat), prediction.Beat, prediction.Downbeat);

        /// <param name="bt">Beat times in seconds, increasing (parabolic-interpolated peaks work best).</param>
        /// <param name="bl">Beat logits at <see cref="BeatPrediction.FPS"/>.</param>
        /// <param name="dl">Downbeat logits at <see cref="BeatPrediction.FPS"/>.</param>
        public static TimingAnalysisResult Analyse(IReadOnlyList<double> bt, float[] bl, float[] dl)
        {
            var res = new TimingAnalysisResult();
            double dur = bl.Length / fps;
            var secs = TempoSections.Find(bt);

            if (secs.Count == 0 && bt.Count < TempoSections.MIN_SECTION_BEATS)
            {
                res.CheckRegions.Add(new CheckRegion(0, dur, "too few beats"));
                return res;
            }

            var fin = new List<Final>();

            for (int i = 0; i < secs.Count; i++)
            {
                var g = secs[i];
                var track = makeTrack(g, bt, bl);
                var line = fitConstant(track);
                double[] err = gridError(track, line);
                var bars = barPhase(track, line, dl);
                int first = firstSolidBeat(g, i > 0 ? secs[i - 1] : null, bt);

                long after = int.MinValue;
                double clear = -0.0005; // the song start: no red line before 0 ms

                if (i > 0)
                {
                    var p = fin[^1];
                    after = toMs(p.Red);
                    for (int j = 0; j < p.Track.T.Count && secs[i - 1].Indices[j] < first; j++)
                        after = Math.Max(after, toMs(p.Line.At(p.Track.Kp[j])));
                }

                for (int j = first - 1; j >= 0; j--)
                {
                    if (g.Indices.BinarySearch(j) < 0)
                    {
                        clear = Math.Max(clear, bt[j]);
                        break;
                    }
                }

                var notes = new List<string>();
                double red = placeLine(line, bars, bt[first], after, clear, notes, out int? firstDownbeat);
                int? alternative = null;
                bool low = false;

                if (track.PhaseShare < phase_share_min)
                {
                    low = true;
                    double alt = red + line.P / 2; // same rule on the off-beat grid
                    if (alt > bt[first] + line.P / 4) alt -= line.P;
                    if (toMs(alt) <= after) alt += line.P;
                    alternative = (int)toMs(alt);
                    notes.Add(FormattableString.Invariant($"beat/off-beat unclear, {100 * track.PhaseShare:0} % on beat"));
                }

                if (track.AltBpm > 0)
                {
                    low = true;
                    notes.Add(FormattableString.Invariant($"alt {track.AltBpm:0.00} BPM (model mixes tempo octaves)"));
                }

                int off = 0;
                double worst = 0;

                foreach (double e in err)
                {
                    if (Math.Abs(e) > grid_tol) off++;
                    worst = Math.Max(worst, Math.Abs(e));
                }

                if (off > drift_share * err.Length)
                {
                    low = true;
                    notes.Add(FormattableString.Invariant($"drifting tempo: grid off by up to {worst * 1000:0} ms (raw {line.RawBpm:0.00} BPM)"));
                }

                if (g.Indices.Count < short_section)
                {
                    low = true;
                    notes.Add("short section");
                }

                res.RedLines.Add(new DetectedRedLine((int)toMs(red), line.Bpm, low, string.Join("; ", notes), firstDownbeat, alternative));
                fin.Add(new Final(track, line, err, red));
            }

            addCheckRegions(res, bt, secs, fin, dur);
            return res;
        }

        /// <summary>
        /// Check-by-ear regions: unexplained beats between/around sections, beat-less gaps and the outro;
        /// inside sections off-grid runs, long gaps and stretches where the grid is off.
        /// </summary>
        private static void addCheckRegions(TimingAnalysisResult res, IReadOnlyList<double> bt, List<TempoGrid> secs, List<Final> fin, double dur)
        {
            var check = new List<CheckRegion>();

            // beats inside (from, to)
            int unfit(double from, double to, out double lo, out double hi)
            {
                int n = 0;
                lo = hi = 0;

                foreach (double t in bt)
                {
                    if (t > from + 1e-6 && t < to - 1e-6)
                    {
                        if (n++ == 0) lo = t;
                        hi = t;
                    }
                }

                return n;
            }

            double prev = -1, prevP = 0; // prev: last kept beat of the previous section

            for (int i = 0; i <= fin.Count; i++)
            {
                bool last = i == fin.Count;
                double next = last ? dur : fin[i].Track.T[0], p = Math.Max(prevP, last ? 0.0 : fin[i].Line.P);
                int n = unfit(prev, next, out double lo, out double hi);

                // leading/trailing: from the first / to the last unexplained beat only
                double from = prev < 0 ? lo : prev, to = last ? hi : next;

                if (n >= 2 || (n >= 1 && to - from > 2 * p))
                    check.Add(new CheckRegion(from, to, "no grid fits"));
                else if (n == 0 && prev >= 0 && !last && next - prev > Math.Max(3.0, 4 * p))
                    check.Add(new CheckRegion(prev, next, "no beats"));

                if (last && dur - Math.Max(prev, hi) > 3.0)
                    check.Add(new CheckRegion(Math.Max(prev, hi), dur, "no beats, outro"));

                if (!last)
                {
                    prev = fin[i].Track.T[^1];
                    prevP = fin[i].Line.P;
                }
            }

            for (int i = 0; i < secs.Count; i++)
            {
                var g = secs[i];
                var f = fin[i];

                for (int j = 1; j < g.Indices.Count; j++)
                {
                    int a = g.Indices[j - 1], b = g.Indices[j];
                    double t1 = bt[a], t2 = bt[b];

                    if (b - a - 1 >= 3 && t2 - t1 >= 1.0)
                        check.Add(new CheckRegion(t1, t2, t2 <= f.Red + f.Line.P / 4 ? "no grid fits" : "off-grid beats inside section"));
                    else if (t2 - t1 > Math.Max(3.0, 4 * f.Line.P))
                        check.Add(new CheckRegion(t1, t2, "no beats, grid continues"));
                }

                // stretches where the grid is off, joining runs closer than the smoothing window
                var off = new List<(double from, double to, double worst)>();

                for (int j = 0; j < f.Err.Length; j++)
                {
                    double e = Math.Abs(f.Err[j]), t = f.Track.T[j];
                    if (e <= grid_tol)
                        continue;

                    if (off.Count == 0 || t - off[^1].to > 2 * smooth)
                        off.Add((t, t, e));
                    else
                        off[^1] = (off[^1].from, t, Math.Max(off[^1].worst, e));
                }

                foreach (var o in off)
                    check.Add(new CheckRegion(o.from, o.to, FormattableString.Invariant($"grid off by up to {o.worst * 1000:0} ms")));
            }

            res.CheckRegions.AddRange(check.OrderBy(c => c.From));
        }

        private static double sigmoid(double x) => 1 / (1 + Math.Exp(-x));

        /// <summary>
        /// Max logit within ±w frames of time t (-20, i.e. "no", outside the song).
        /// </summary>
        private static double logitAt(float[] l, double t, int w)
        {
            int f = (int)round(t * fps);
            float m = -20;
            for (int i = Math.Max(0, f - w); i <= Math.Min(l.Length - 1, f + w); i++)
                m = Math.Max(m, l[i]);
            return m;
        }

        /// <summary>
        /// Mean logit (or probability) at the grid points ph + m * P inside [ta, tb].
        /// </summary>
        private static double gridMean(float[] l, double ph, double p, double ta, double tb, int w, bool prob)
        {
            double sum = 0;
            int n = 0;

            for (double m = Math.Ceiling((ta - ph) / p); ph + m * p <= tb; m++)
            {
                double x = logitAt(l, ph + m * p, w);
                sum += prob ? sigmoid(x) : x;
                n++;
            }

            return n > 0 ? sum / n : prob ? 0 : -20;
        }

        /// <summary>
        /// Share of the time spanned by kept beats whose interval is &lt; lim steps,
        /// among intervals of at most 2 * lim steps (longer gaps are breaks and say nothing about the octave).
        /// </summary>
        private static double shareFaster(TempoGrid g, IReadOnlyList<double> bt, double lim)
        {
            double fast = 0, all = 0;

            for (int i = 1; i < g.K.Count; i++)
            {
                double d = g.K[i] - g.K[i - 1], dt = bt[g.Indices[i]] - bt[g.Indices[i - 1]];
                if (d > 2 * lim)
                    continue;

                all += dt;
                if (d < lim)
                    fast += dt;
            }

            return all > 0 ? fast / all : 0;
        }

        /// <summary>
        /// Tempo octave, from the picked beats rather than the logits (in uncertain passages the logits are high on both beat and off-beat,
        /// but the picked beats flip between them instead of doubling). The beat period is q steps (q = 2 is the DP candidate's period).
        /// Go faster (q = 1) if beats one step apart cover >= <see cref="octave_frac"/> of the section's time; otherwise go slower (q *= 2)
        /// while beats closer than 2q steps cover less than that (the model mostly gives half-time).
        /// The faster grid contains the slower one, so for mixed passages (65/130 alternation) we keep the faster tempo as long as a sizeable part really is that fast:
        /// mapping the slow parts on a fast red line is natural, the reverse needs 1/2 snaps everywhere.
        /// altBpm: the rejected octave if its support was not clear-cut, else 0.
        /// </summary>
        private static int chooseOctave(TempoGrid g, IReadOnlyList<double> bt, out double altBpm)
        {
            altBpm = 0;
            double bpm(int q) => 60 / (q * g.Step);

            double f = shareFaster(g, bt, 2);

            if (f >= octave_frac && bpm(1) <= max_bpm)
            {
                if (f < octave_sure) altBpm = bpm(2);
                return 1;
            }

            if (f >= octave_alt && bpm(1) <= max_bpm) altBpm = bpm(1);

            int result = 2;

            while (bpm(2 * result) >= min_bpm)
            {
                f = shareFaster(g, bt, 2 * result);

                if (f >= octave_frac)
                {
                    if (f < octave_sure) altBpm = bpm(2 * result);
                    break;
                }

                altBpm = f >= octave_alt ? bpm(result) : 0;
                result *= 2;
            }

            return result;
        }

        /// <summary>
        /// Phase: of the q grids of period P through the line's points, the one with the highest mean beat logit (a confident "no beat" counts more than a weak "yes");
        /// its off-beat (shifted P/2) is the alternative. The confidence is the share of beat probability on the chosen grid.
        /// </summary>
        private static Track makeTrack(TempoGrid g, IReadOnlyList<double> bt, float[] bl)
        {
            var tr = new Track
            {
                W = Math.Clamp((int)round(2 * g.Sd * fps), 1, 3) // wider when the beats wander
            };

            int q = chooseOctave(g, bt, out tr.AltBpm);
            double p = q * g.Step, ta = bt[g.Indices[0]] - p / 2, tb = bt[g.Indices[^1]] + p / 2;
            double ph = g.T0, best = double.NegativeInfinity;

            for (int j = 0; j < q; j++)
            {
                double m = gridMean(bl, g.T0 + j * g.Step, p, ta, tb, tr.W, false);

                if (m > best)
                {
                    best = m;
                    ph = g.T0 + j * g.Step;
                }
            }

            double on = gridMean(bl, ph, p, ta, tb, tr.W, true);
            double off = gridMean(bl, ph + p / 2, p, ta, tb, tr.W, true);
            tr.PhaseShare = on + off > 0 ? on / (on + off) : 0.5;

            foreach (int i in g.Indices)
            {
                tr.T.Add(bt[i]);
                tr.Kp.Add(round(2 * (bt[i] - ph) / p) / 2);
            }

            return tr;
        }

        /// <summary>
        /// Least squares on time = t0 + kp * P, iteratively dropping beats more than max(2.5 robust sd, 10 ms) off,
        /// so a few glitchy beats (typically at section edges) do not tilt the BPM.
        /// </summary>
        private static LineFit robustLine(List<double> kp, List<double> t)
        {
            var f = new LineFit { In = Enumerable.Repeat(true, t.Count).ToArray() };
            double[] r = new double[t.Count];

            for (int it = 0; it < 6; it++)
            {
                double n = 0, mk = 0, mt = 0, skk = 0, skt = 0;

                for (int i = 0; i < t.Count; i++)
                {
                    if (!f.In[i]) continue;

                    n++;
                    mk += kp[i];
                    mt += t[i];
                }

                mk /= n;
                mt /= n;

                for (int i = 0; i < t.Count; i++)
                {
                    if (!f.In[i]) continue;

                    skk += (kp[i] - mk) * (kp[i] - mk);
                    skt += (kp[i] - mk) * (t[i] - mt);
                }

                f.P = skt / skk;
                f.T0 = mt - f.P * mk;

                var dev = new List<double>();

                for (int i = 0; i < t.Count; i++)
                {
                    r[i] = t[i] - f.T0 - kp[i] * f.P;
                    if (f.In[i]) dev.Add(Math.Abs(r[i]));
                }

                dev.Sort();
                double thr = Math.Max(2.5 * 1.4826 * dev[dev.Count / 2], 0.010);

                bool[] inliers = new bool[t.Count];
                int kept = 0;

                for (int i = 0; i < t.Count; i++)
                {
                    inliers[i] = Math.Abs(r[i]) <= thr;
                    if (inliers[i]) kept++;
                }

                if (inliers.SequenceEqual(f.In) || kept < 3)
                    break;

                f.In = inliers;
            }

            return f;
        }

        /// <summary>
        /// The coarsest of integer, .5, .1 such that the rounded grid (offset re-fitted, so it pivots around the middle of the section)
        /// stays within <see cref="round_dev"/> of the free fit at every beat of the section; otherwise 2 decimals.
        /// </summary>
        private static double roundBpm(double bpm, LineFit f, List<double> kp)
        {
            double n = 0, mk = 0, span = 0;

            for (int i = 0; i < kp.Count; i++)
            {
                if (!f.In[i]) continue;

                n++;
                mk += kp[i];
            }

            mk /= n;

            for (int i = 0; i < kp.Count; i++)
            {
                if (f.In[i])
                    span = Math.Max(span, Math.Abs(kp[i] - mk));
            }

            foreach (double unit in new[] { 1.0, 0.5, 0.1 })
            {
                double b = round(bpm / unit) * unit;
                if (Math.Abs(60 / b - 60 / bpm) * span <= round_dev)
                    return b;
            }

            return round(bpm * 100) / 100;
        }

        private static Line fitConstant(Track tr)
        {
            var lf = robustLine(tr.Kp, tr.T);
            var ln = new Line { RawBpm = 60 / lf.P };
            ln.Bpm = roundBpm(ln.RawBpm, lf, tr.Kp);
            ln.P = 60 / ln.Bpm;

            double n = 0;

            for (int i = 0; i < tr.T.Count; i++)
            {
                if (!lf.In[i]) continue;

                ln.T0 += tr.T[i] - tr.Kp[i] * ln.P;
                n++;
            }

            ln.T0 /= n;
            return ln;
        }

        /// <summary>
        /// Residual of each kept beat from the line, averaged over the kept beats within ±<see cref="smooth"/> s.
        /// Beat-to-beat jitter (5-10 ms) averages out, a drifting or stepping tempo does not; this, not the raw sd, is what a player would feel.
        /// </summary>
        private static double[] gridError(Track tr, Line ln)
        {
            int n = tr.T.Count;
            double[] e = new double[n];
            double sum = 0;
            int lo = 0, hi = 0;

            for (int i = 0; i < n; i++)
            {
                for (; hi < n && tr.T[hi] <= tr.T[i] + smooth; hi++) sum += tr.T[hi] - ln.At(tr.Kp[hi]);
                for (; tr.T[lo] < tr.T[i] - smooth; lo++) sum -= tr.T[lo] - ln.At(tr.Kp[lo]);
                e[i] = sum / (hi - lo);
            }

            return e;
        }

        /// <summary>
        /// 4/4 bars start at beat indices = <see cref="Bars.First"/> (mod 4).
        /// </summary>
        private static Bars barPhase(Track tr, Line ln, float[] dl)
        {
            var b = new Bars();
            int[] n = new int[4];

            for (double m = Math.Ceiling(tr.Kp[0]); m <= tr.Kp[^1]; m++)
            {
                int j = (int)(m - 4 * Math.Floor(m / 4));
                b.P[j] += sigmoid(logitAt(dl, ln.At(m), tr.W));
                n[j]++;
            }

            int best = 0;

            for (int j = 0; j < 4; j++)
            {
                b.P[j] = n[j] > 0 ? b.P[j] / n[j] : 0;
                if (b.P[j] > b.P[best]) best = j;
            }

            double second = 0;

            for (int j = 0; j < 4; j++)
            {
                if (j != best)
                    second = Math.Max(second, b.P[j]);
            }

            if (b.P[best] >= bar_min && b.P[best] - second >= bar_margin)
                b.First = best;

            return b;
        }

        /// <summary>
        /// Red line time.
        /// first: the section's first solid beat.
        /// after: the red line's integer ms must be greater (the previous section's red line and last beat on its own grid, so that beat's note stays under the old timing).
        /// clear: the last detected beat before first that this section does not explain, or the song start;
        /// moving the line back to a bar start before it would claim that beat for the new tempo.
        /// Preference: the bar start at or before first if the bar phase is clear and the bar start is within both limits;
        /// else the beat at or before first; else the off-beat at or before it; else just after after.
        /// </summary>
        private static double placeLine(Line ln, Bars bars, double first, long after, double clear, List<string> notes, out int? firstDownbeat)
        {
            firstDownbeat = null;

            double kf = (first - ln.T0) / ln.P + 0.25; // beat index of `first`, with tolerance
            double beat = Math.Floor(kf);

            if (bars.First >= 0)
            {
                double d = beat - bars.First, bar = beat - (d - 4 * Math.Floor(d / 4));
                if (toMs(ln.At(bar)) > after && ln.At(bar) > clear)
                    return ln.At(bar);

                firstDownbeat = (int)toMs(ln.At(bar + 4));
            }
            else
                notes.Add("bar start unclear");

            if (toMs(ln.At(beat)) > after)
                return ln.At(beat);

            double half = Math.Floor(2 * kf) / 2;

            if (toMs(ln.At(half)) > after)
            {
                notes.Add("red line on an off-beat (previous section ends just before)");
                return ln.At(half);
            }

            notes.Add("red line forced after the previous section's last beat: grid phase is off");
            return (after + 1) / 1000.0;
        }

        /// <summary>
        /// The first kept beat followed by two more kept beats with nothing dropped in between (skips lone beats that only happen to fit the grid at the ragged start of a section)
        /// ... or the beat before it, if the previous section kept that one, it fits this grid too and the model left a gap (missed beats) after it:
        /// then the tempo change is most likely at that beat.
        /// </summary>
        /// <returns>An index into <paramref name="bt"/>.</returns>
        private static int firstSolidBeat(TempoGrid g, TempoGrid? prev, IReadOnlyList<double> bt)
        {
            int j = 0;
            while (j + 2 < g.Indices.Count && !(g.Indices[j + 1] == g.Indices[j] + 1 && g.Indices[j + 2] == g.Indices[j] + 2))
                j++;
            if (j + 2 >= g.Indices.Count)
                j = 0;

            int c = g.Indices[j];

            if (j == 0 && prev != null && c > 0)
            {
                bool prevKept = prev.Indices.BinarySearch(c - 1) >= 0;
                bool fits = Math.Abs(Math.IEEERemainder(bt[c - 1] - g.T0, g.Step)) <= Math.Max(2.5 * g.Sd, 0.020);
                if (prevKept && fits && bt[c] - bt[c - 1] >= 1.5 * 2 * g.Step)
                    return c - 1;
            }

            return c;
        }

        private static long toMs(double t) => (long)round(t * 1000);

        private static double round(double x) => Math.Round(x, MidpointRounding.AwayFromZero);

        private class Track
        {
            public readonly List<double> T = new List<double>(); // kept beat times, increasing
            public readonly List<double> Kp = new List<double>(); // their beat indices (.5 = off-beat), increasing
            public double AltBpm; // the rejected tempo octave if the beats support it too, else 0
            public double PhaseShare = 1; // beat probability on the chosen beat grid / (that + off-beat)
            public int W = 1; // logit sampling half-width (frames)
        }

        private class LineFit
        {
            public double T0, P;
            public bool[] In = Array.Empty<bool>(); // inliers
        }

        private class Line
        {
            public double T0, P; // beat index k is at T0 + k * P (rounded BPM)
            public double Bpm, RawBpm; // rounded and fitted BPM

            public double At(double k) => T0 + k * P;
        }

        private class Bars
        {
            public int First = -1; // -1 if unclear
            public readonly double[] P = new double[4]; // mean downbeat probability on beat j of the bar
        }

        private record Final(Track Track, Line Line, double[] Err, double Red);
    }
}

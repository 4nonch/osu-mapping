// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;

namespace osu.Game.Audio.BeatDetection
{
    /// <summary>
    /// Stage 1 of <see cref="TimingAnalysis"/>: beat times to sections of constant (or slowly drifting) tempo.
    /// </summary>
    /// <remarks>
    /// Pipeline (<see cref="Find"/>):
    /// 1. <see cref="localPeriods"/>: best constant period in a sliding window around every beat.
    /// 2. <see cref="candidates"/>: cluster the local periods into a few candidate tempos.
    /// 3. <see cref="segment"/>: dynamic programming over beats. Each section is one straight line "time = t0 + k * step" on a half-beat grid of one candidate
    ///    (so beat/off-beat flips and missing beats cost nothing), plus a penalty per section. Beats no grid explains become "junk" runs.
    /// 4. <see cref="refine"/>: robust least-squares fit per section (re-index, drop off-grid beats).
    /// 5. <see cref="mergeSections"/>: rejoin neighbours that are the same grid (split by a glitch or a flip) or a slowly drifting tempo (live band).
    /// </remarks>
    public static class TempoSections
    {
        /// <summary>
        /// Shortest constant-tempo section.
        /// </summary>
        public const int MIN_SECTION_BEATS = 8;

        public const double MIN_BPM = 50;
        public const double MAX_BPM = 320;

        /// <summary>
        /// Grid error a player notices (osu!mania's tightest judgement window is ±16 ms).
        /// </summary>
        public const double GRID_TOL = 0.016;

        // Times in seconds; DP costs in units of (residual / sigma)^2.
        private const double window = 3.5; // local tempo window: beats within ±window s
        private const double sigma = 0.020; // typical beat jitter (model + interpolation)
        private const double section_cost = 25; // per section: jitter alone never pays for a split
        private const double junk_beat = 6; // per beat no grid explains (~ a 49 ms misfit)
        private const double junk_run = 5; // per run of such beats
        private const double minority_cost = 1.5; // per beat on the minority half of the half-beat grid: keeps 3:2 related candidates apart
        private const double same_tempo = 0.01; // neighbours within 1 % may be one grid ...
        private const double same_grid_sd = 0.003; // ... if a joint fit adds < 3 ms of sd
        private const double drift_tempo = 0.05; // neighbours within 5 % may be one drifting tempo
        private const double phase_jump_tempo = 0.003; // see mergeSections

        /// <summary>
        /// Finds the sections, in time order, disjoint, each with at least <see cref="MIN_SECTION_BEATS"/> kept beats.
        /// Beats outside every section are unexplained.
        /// </summary>
        /// <param name="bt">Beat times in seconds, increasing.</param>
        public static List<TempoGrid> Find(IReadOnlyList<double> bt)
        {
            if (bt.Count < MIN_SECTION_BEATS)
                return new List<TempoGrid>();

            var sections = segment(bt, candidates(localPeriods(bt)));

            foreach (var g in sections)
            {
                fitLine(g, bt);
                refine(g, bt);
            }

            // sections where most beats ended up off the grid are junk after all
            sections.RemoveAll(g => g.Indices.Count < MIN_SECTION_BEATS || g.Indices.Count < 0.6 * (g.End - g.Start));

            mergeSections(sections, bt);
            return sections;
        }

        /// <summary>
        /// Least-squares line through (k, time) of the kept beats.
        /// </summary>
        private static void fitLine(TempoGrid g, IReadOnlyList<double> bt)
        {
            int n = g.Indices.Count;
            double mk = 0, mt = 0;

            for (int i = 0; i < n; i++)
            {
                mk += g.K[i];
                mt += bt[g.Indices[i]];
            }

            mk /= n;
            mt /= n;

            double skk = 0, skt = 0;

            for (int i = 0; i < n; i++)
            {
                double dk = g.K[i] - mk;
                skk += dk * dk;
                skt += dk * (bt[g.Indices[i]] - mt);
            }

            if (skk > 0)
                g.Step = skt / skk;
            g.T0 = mt - g.Step * mk;

            double sse = 0;

            for (int i = 0; i < n; i++)
            {
                double r = bt[g.Indices[i]] - g.T0 - g.Step * g.K[i];
                sse += r * r;
            }

            g.Sd = Math.Sqrt(sse / n);
        }

        /// <summary>
        /// Robust fit: re-index every beat of the section to the nearest grid point of the current line,
        /// keep beats within max(3 sd, 30 ms) (but under 0.4 step) of it, one per grid point, refit.
        /// </summary>
        private static void refine(TempoGrid g, IReadOnlyList<double> bt)
        {
            for (int it = 0; it < 10; it++)
            {
                double thr = Math.Min(Math.Max(3 * g.Sd, 0.030), 0.4 * g.Step);
                var idx = new List<int>();
                var k = new List<double>();
                var res = new List<double>();

                for (int i = g.Start; i < g.End; i++)
                {
                    double kk = round((bt[i] - g.T0) / g.Step), r = bt[i] - g.T0 - kk * g.Step;
                    if (Math.Abs(r) > thr)
                        continue;

                    if (k.Count > 0 && kk <= k[^1])
                    {
                        // duplicate: keep the closer beat
                        if (Math.Abs(r) < Math.Abs(res[^1]))
                        {
                            idx[^1] = i;
                            res[^1] = r;
                        }

                        continue;
                    }

                    idx.Add(i);
                    k.Add(kk);
                    res.Add(r);
                }

                if (idx.Count < 3)
                    return;

                bool same = idx.SequenceEqual(g.Indices);
                g.Indices = idx;
                g.K = k;
                fitLine(g, bt);
                if (same)
                    return;
            }
        }

        /// <summary>
        /// For each beat, the period that best explains the beats within ±<see cref="window"/> s: circular mean resultant length R(P) = |mean exp(2 pi i t / P)|.
        /// Every P/n also fits a P grid, but beat jitter lowers R for finer grids, and coarser grids (2P) fail unless half the beats are missing;
        /// we take the slowest local maximum of R within 0.08 of the best. 0 = no estimate.
        /// </summary>
        private static double[] localPeriods(IReadOnlyList<double> bt)
        {
            var per = new List<double>(); // trial periods, 0.25 % apart
            for (double p = 60.0 / MAX_BPM; p <= 60.0 / MIN_BPM; p *= 1.0025)
                per.Add(p);

            double[] est = new double[bt.Count];
            double[] r = new double[per.Count];
            int lo = 0, hi = 0;

            for (int i = 0; i < bt.Count; i++)
            {
                while (bt[lo] < bt[i] - window) lo++;
                while (hi < bt.Count && bt[hi] <= bt[i] + window) hi++;

                if (hi - lo < 6)
                    continue;

                double rMax = 0;

                for (int q = 0; q < per.Count; q++)
                {
                    double c = 0, s = 0, w = 2 * Math.PI / per[q];

                    for (int j = lo; j < hi; j++)
                    {
                        double ph = w * (bt[j] - bt[i]);
                        c += Math.Cos(ph);
                        s += Math.Sin(ph);
                    }

                    r[q] = double.Hypot(c, s) / (hi - lo);
                    rMax = Math.Max(rMax, r[q]);
                }

                if (rMax < 0.6)
                    continue;

                for (int q = per.Count - 2; q >= 1; q--)
                {
                    if (r[q] >= r[q - 1] && r[q] >= r[q + 1] && r[q] >= rMax - 0.08)
                    {
                        est[i] = per[q];
                        break;
                    }
                }
            }

            return est;
        }

        /// <summary>
        /// Candidate beat periods: greedy clustering of the local estimates (±1.5 %), each needing at least 6 supporting beats; at most 8.
        /// </summary>
        private static List<double> candidates(double[] est)
        {
            var p = est.Where(e => e > 0).ToList();
            var output = new List<double>();
            bool[] used = new bool[p.Count];

            while (output.Count < 8)
            {
                int best = -1, bestN = 0;

                for (int i = 0; i < p.Count; i++)
                {
                    if (used[i])
                        continue;

                    int n = 0;

                    for (int j = 0; j < p.Count; j++)
                    {
                        if (!used[j] && Math.Abs(p[j] / p[i] - 1) < 0.015)
                            n++;
                    }

                    if (n > bestN)
                    {
                        bestN = n;
                        best = i;
                    }
                }

                if (best < 0 || bestN < 6)
                    break;

                double sum = 0;
                int count = 0;

                for (int j = 0; j < p.Count; j++)
                {
                    if (!used[j] && Math.Abs(p[j] / p[best] - 1) < 0.015)
                    {
                        sum += p[j];
                        count++;
                    }
                }

                double c = sum / count;
                output.Add(c);

                for (int j = 0; j < p.Count; j++)
                {
                    if (Math.Abs(p[j] / c - 1) < 0.03)
                        used[j] = true;
                }
            }

            return output;
        }

        /// <summary>
        /// Change-point detection. For candidate period P every beat gets a half-beat index by rounding each inter-beat interval to a multiple of P/2
        /// (flips and gaps are just other multiples). Within any run of beats the least-squares line time-vs-index then has an O(1) residual from prefix sums,
        /// so the DP over all (start, end, candidate) is cheap.
        /// </summary>
        /// <returns>Sections (indices only, not yet refined) in time order. Beats not in any section are junk.</returns>
        private static List<TempoGrid> segment(IReadOnlyList<double> bt, List<double> cand)
        {
            int n = bt.Count, candidateCount = cand.Count;
            var prefixes = new Prefix[candidateCount];

            for (int c = 0; c < candidateCount; c++)
            {
                var p = prefixes[c] = new Prefix(n);
                double step = cand[c] / 2;

                for (int i = 1; i < n; i++)
                    p.K[i] = p.K[i - 1] + round((bt[i] - bt[i - 1]) / step);

                for (int i = 0; i < n; i++)
                {
                    double k = p.K[i], t = bt[i] - bt[0];
                    p.Sk[i + 1] = p.Sk[i] + k;
                    p.Skk[i + 1] = p.Skk[i] + k * k;
                    p.St[i + 1] = p.St[i] + t;
                    p.Stt[i + 1] = p.Stt[i] + t * t;
                    p.Skt[i + 1] = p.Skt[i] + k * t;
                    p.Odd[i + 1] = p.Odd[i] + (Math.Abs(k) % 2.0 == 1.0 ? 1 : 0);
                }
            }

            // beats [i, j) on one line of candidate c
            double cost(int c, int i, int j)
            {
                var p = prefixes[c];
                double m = j - i, sk = p.Sk[j] - p.Sk[i], st = p.St[j] - p.St[i];
                double vk = p.Skk[j] - p.Skk[i] - sk * sk / m;
                if (vk <= 0)
                    return double.PositiveInfinity;

                double cov = p.Skt[j] - p.Skt[i] - sk * st / m, vt = p.Stt[j] - p.Stt[i] - st * st / m;
                double sse = Math.Max(0.0, vt - cov * cov / vk), odd = p.Odd[j] - p.Odd[i];
                return sse / (sigma * sigma) + minority_cost * Math.Min(odd, m - odd) + section_cost;
            }

            double[] dp = new double[n + 1];
            int[] from = new int[n + 1];
            int[] candidateOf = new int[n + 1];
            Array.Fill(dp, double.PositiveInfinity);
            Array.Fill(candidateOf, -1);
            dp[0] = 0;

            for (int j = 1; j <= n; j++)
            {
                for (int i = 0; i < j; i++)
                {
                    double v = dp[i] + junk_run + junk_beat * (j - i);

                    if (v < dp[j])
                    {
                        dp[j] = v;
                        from[j] = i;
                        candidateOf[j] = -1;
                    }

                    if (j - i < MIN_SECTION_BEATS)
                        continue;

                    for (int c = 0; c < candidateCount; c++)
                    {
                        v = dp[i] + cost(c, i, j);

                        if (v < dp[j])
                        {
                            dp[j] = v;
                            from[j] = i;
                            candidateOf[j] = c;
                        }
                    }
                }
            }

            var output = new List<TempoGrid>();

            for (int j = n; j > 0; j = from[j])
            {
                int c = candidateOf[j], i = from[j];
                if (c < 0)
                    continue;

                var g = new TempoGrid { Start = i, End = j, Step = cand[c] / 2 };

                for (int q = i; q < j; q++)
                {
                    g.Indices.Add(q);
                    g.K.Add(prefixes[c].K[q] - prefixes[c].K[i]);
                }

                output.Add(g);
            }

            output.Reverse();
            return output;
        }

        /// <summary>
        /// Tempo ratio of two grid steps up to octaves: returns |ratio / 2^m - 1|, with the integer multiples so that x.Step * mx ~ y.Step * my (one of them is 1).
        /// </summary>
        private static double tempoDiff(TempoGrid x, TempoGrid y, out int mx, out int my)
        {
            double r = x.Step / y.Step;
            mx = my = 1;

            if (r >= 1)
                my = (int)round(r);
            else
                mx = (int)round(1 / r);

            if ((mx != 1 && mx != 2 && mx != 4) || (my != 1 && my != 2 && my != 4))
                return double.PositiveInfinity;

            return Math.Abs(x.Step * mx / (y.Step * my) - 1);
        }

        /// <summary>
        /// Joint robust fit of two neighbouring sections on the finer of their two grids.
        /// Indices of y are offset from x's by rounding the gap between x's last and y's first kept beat.
        /// </summary>
        private static TempoGrid join(TempoGrid x, TempoGrid y, IReadOnlyList<double> bt)
        {
            tempoDiff(x, y, out int mx, out int my);

            // finer step expressed in each section's units: x.Step / fx = y.Step / fy
            int fx = Math.Max(1, my / mx), fy = Math.Max(1, mx / my);
            double step = 0.5 * (x.Step / fx + y.Step / fy);

            var g = new TempoGrid { Start = x.Start, End = y.End };

            for (int i = 0; i < x.Indices.Count; i++)
            {
                g.Indices.Add(x.Indices[i]);
                g.K.Add(x.K[i] * fx);
            }

            double off = g.K[^1] + round((bt[y.Indices[0]] - bt[x.Indices[^1]]) / step) - y.K[0] * fy;

            for (int i = 0; i < y.Indices.Count; i++)
            {
                g.Indices.Add(y.Indices[i]);
                g.K.Add(y.K[i] * fy + off);
            }

            g.Step = step;
            fitLine(g, bt);
            refine(g, bt);
            return g;
        }

        /// <summary>
        /// Repeatedly merges the neighbour pair with the lowest joint sd that is either the same grid (tempo within 1 %, joint sd hardly worse)
        /// or one slowly drifting tempo (within 5 %, joint sd under step/6, i.e. 3 sd stay within half a grid step, so every beat still belongs to one grid point).
        /// A real tempo change gives a residual that grows far beyond that.
        /// A phase jump at equal tempo (both sides agree on the tempo within 0.3 % but their grids are offset by more than 4 sd and more than <see cref="GRID_TOL"/>)
        /// is a new red line, not drift.
        /// </summary>
        private static void mergeSections(List<TempoGrid> sections, IReadOnlyList<double> bt)
        {
            while (true)
            {
                int best = -1;
                double bestSd = double.PositiveInfinity;
                TempoGrid? bestGrid = null;

                for (int i = 0; i + 1 < sections.Count; i++)
                {
                    TempoGrid x = sections[i], y = sections[i + 1];
                    double d = tempoDiff(x, y, out _, out _);
                    if (d > drift_tempo)
                        continue;

                    var g = join(x, y, bt);
                    if (g.Indices.Count < 0.9 * (x.Indices.Count + y.Indices.Count))
                        continue;

                    bool same = d < same_tempo && g.Sd <= Math.Max(x.Sd, y.Sd) + same_grid_sd;
                    double off = 0.5 * (Math.Abs(Math.IEEERemainder(bt[y.Indices[0]] - x.T0, x.Step))
                                        + Math.Abs(Math.IEEERemainder(bt[x.Indices[^1]] - y.T0, y.Step)));
                    bool jump = d < phase_jump_tempo && off > Math.Max(4 * Math.Max(x.Sd, y.Sd), GRID_TOL);
                    bool drift = g.Sd <= g.Step / 6 && !jump;

                    if ((same || drift) && g.Sd < bestSd)
                    {
                        best = i;
                        bestSd = g.Sd;
                        bestGrid = g;
                    }
                }

                if (bestGrid == null)
                    return;

                sections[best] = bestGrid;
                sections.RemoveAt(best + 1);
            }
        }

        private static double round(double x) => Math.Round(x, MidpointRounding.AwayFromZero);

        private class Prefix
        {
            public readonly double[] K, Sk, Skk, St, Stt, Skt, Odd;

            public Prefix(int n)
            {
                K = new double[n];
                Sk = new double[n + 1];
                Skk = new double[n + 1];
                St = new double[n + 1];
                Stt = new double[n + 1];
                Skt = new double[n + 1];
                Odd = new double[n + 1];
            }
        }
    }

    /// <summary>
    /// A section found by <see cref="TempoSections"/>: its kept beats lie on the line t = T0 + k * Step.
    /// The step is half a beat of the tempo the section was found with, so beat/off-beat flips and missed beats are just other k.
    /// The tempo octave and which half of the grid holds the beats are decided later (<see cref="TimingAnalysis"/>).
    /// </summary>
    public class TempoGrid
    {
        /// <summary>
        /// Beats [Start, End) belong to it (kept or dropped).
        /// </summary>
        public int Start, End;

        public double T0, Step;

        /// <summary>
        /// Residual standard deviation of the kept beats, in seconds.
        /// </summary>
        public double Sd;

        /// <summary>
        /// Kept beats, increasing.
        /// </summary>
        public List<int> Indices = new List<int>();

        /// <summary>
        /// Integer grid index of each kept beat, strictly increasing.
        /// </summary>
        public List<double> K = new List<double>();
    }
}

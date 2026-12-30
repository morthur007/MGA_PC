// SPDX-License-Identifier: MPL-2.0
using System;
using static System.Math;
namespace MGA_PC
{
    using System.Threading;
    public readonly struct Progress
    {
        public readonly int Generation; public readonly Score Best;
        public Progress(int generation, Score best)
        {
            Generation = generation;
            Best = best;
        }
    }
    public static class DifferentialEvolution
    {
        public static Candidate Optimize(MgaProblem p, int seed, int generations = 80, CancellationToken token = default, Action<Progress> report = null, System.Collections.Generic.List<Candidate> pool = null) =>
            Optimize(p, seed, generations, token, report, pool, null);

        static Candidate Optimize(MgaProblem p, int seed, int generations, CancellationToken token,
            Action<Progress> report, System.Collections.Generic.List<Candidate> pool, double[] incumbent)
        {
            int d = p.Lower.Length, n = Max(32, 12 * d);
            var initial = p.Ballistic == null ? null : Optimize(p.Ballistic, seed, generations, token).X;
            var rng = new Random(seed);
            var pop = new Candidate[n];
            var trial = new double[d];
            for (int i = 0; i < n; i++)
            {
                token.ThrowIfCancellationRequested();
                var x = new double[d];
                for (int j = 0; j < d; j++)
                    x[j] = p.Lower[j] + rng.NextDouble() * (p.Upper[j] - p.Lower[j]);
                if (initial != null && i < n / 3)
                {
                    Array.Copy(initial, x, initial.Length);
                    for (int k = initial.Length; k < d; k += 4)
                    {
                        if (i == 0)
                            x[k] = .5;
                        for (int j = k + 1; j <= k + 3; j++)
                            x[j] *= i == 0 ? 0 : .05;
                    }
                }
                if (i == 0 && incumbent != null && incumbent.Length == d)
                    Array.Copy(incumbent, x, d);
                Audit.Inc(6); pop[i] = new Candidate(x, p.Evaluate(x, token));
            }
            for (int g = 0; g <= generations; g++)
            {if(g>0)Audit.Inc(7);
                Array.Sort(pop);
                report?.Invoke(new Progress(g, pop[0].Score));
                if (g == generations)
                    break;
                for (int i = 0; i < n; i++)
                {
                    token.ThrowIfCancellationRequested();
                    int a, b, c;
                    do
                        a = rng.Next(n);
                    while (a == i);
                    do
                        b = rng.Next(n);
                    while (b == i || b == a);
                    do
                        c = rng.Next(n);
                    while (c == i || c == a || c == b);
                    var old = pop[i];
                    double f = rng.NextDouble() < .1 ? .1 + .9 * rng.NextDouble() : old.F, cr = rng.NextDouble() < .1 ? rng.NextDouble() : old.Cr;
                    int forced = rng.Next(d);
                    for (int j = 0; j < d; j++)
                    {
                        double mutant = pop[a].X[j] + f * (pop[b].X[j] - pop[c].X[j]);
                        trial[j] = j == forced || rng.NextDouble() < cr ? MathCompat.Clamp(mutant, p.Lower[j], p.Upper[j]) : old.X[j];
                    }
                    Audit.Inc(6); var score = p.Evaluate(trial, null, null, token, old.Score.Valid ? old.Score.DeltaV : double.PositiveInfinity);
                    if (score.CompareTo(old.Score) < 0)
                    {
                        Array.Copy(trial, old.X, d);
                        old.Score = score;
                        old.F = f;
                        old.Cr = cr;
                    }
                }
            }
            var best = pop[0];
            pool?.AddRange(pop);
            int count = 0;
            for (int i = 0; i < n && count < 7; i++)
            {
                bool unique = true;
                for (int j = 0; j < i; j++)
                    if (Same(pop[i].X, pop[j].X))
                        unique = false;
                if (!unique)
                    continue;
                var local = NelderMead.Polish(p, pop[i], token);
                pool?.Add(local);
                count++;
                if (local.CompareTo(best) < 0)
                    best = local;
            }
            return best;
        }
        public static Candidate[] Top(MgaProblem problem, int seed, int generations, int k, CancellationToken token) =>
            Top(problem, seed, generations, k, token, out _);

        internal static Candidate[] Top(MgaProblem problem, int seed, int generations, int k,
            CancellationToken token, out Candidate closest, double[] incumbent = null)
        {
            if (k < 1 || k > 32)
                throw new ArgumentOutOfRangeException(nameof(k));
            var pool = new System.Collections.Generic.List<Candidate>();
            closest = Optimize(problem, seed, generations, token, null, pool, incumbent);
            pool.Sort();
            var chosen = new System.Collections.Generic.List<Candidate>(k);
            foreach (var item in pool)
            {
                if (!item.Score.Valid)
                    continue;
                bool duplicate = false;
                foreach (var other in chosen)
                {
                    if (Abs(other.Score.DeltaV - item.Score.DeltaV) >= 5)
                        continue;
                    double gap = 0;
                    for (int j = 0; j < item.X.Length; j++)
                        gap = Max(gap, Abs(item.X[j] - other.X[j]));
                    if (gap < 900)
                    {
                        duplicate = true;
                        break;
                    }
                }
                if (!duplicate)
                    chosen.Add(item);
                if (chosen.Count == k)
                    break;
            }
            return chosen.ToArray();
        }
        static bool Same(double[] a, double[] b)
        {
            for (int i = 0; i < a.Length; i++)
                if (a[i] != b[i])
                    return false;
            return true;
        }
    }
}

// SPDX-License-Identifier: MPL-2.0
using System;
using static System.Math;
namespace MGA_PC
{
    using System.Threading;
    public static class NelderMead
    {
        public static Candidate Polish(MgaProblem p, Candidate start, CancellationToken token)
        {
            int n = start.X.Length;
            var simplex = new Candidate[n + 1];
            simplex[0] = new Candidate((double[])start.X.Clone(), start.Score);
            var reflection = new Candidate(new double[n], default);
            var other = new Candidate(new double[n], default);
            var center = new double[n];
            Candidate Evaluate(Candidate candidate)
            {
                token.ThrowIfCancellationRequested();
                var x = candidate.X;
                for (int j = 0; j < n; j++)
                    x[j] = MathCompat.Clamp(x[j], p.Lower[j], p.Upper[j]);
                candidate.Score = p.Evaluate(x, token);
                return candidate;
            }
            Candidate Move(double scale, Candidate target, Candidate dest)
            {
                var x = dest.X;
                for (int j = 0; j < n; j++)
                    x[j] = center[j] + scale * (target.X[j] - center[j]);
                return Evaluate(dest);
            }
            for (int i = 0; i < n; i++)
            {
                var x = (double[])start.X.Clone();
                x[i] += (x[i] > (p.Lower[i] + p.Upper[i]) / 2 ? -.015 : .015) * (p.Upper[i] - p.Lower[i]);
                simplex[i + 1] = Evaluate(new Candidate(x, default));
            }
            for (int step = 0; step < 140; step++)
            {
                Array.Sort(simplex);
                Array.Clear(center, 0, n);
                for (int i = 0; i < n; i++)
                    for (int j = 0; j < n; j++)
                        center[j] += simplex[i].X[j] / n;
                var worst = simplex[n];
                void Accept(Candidate chosen)
                {
                    Array.Copy(chosen.X, worst.X, n);
                    worst.Score = chosen.Score;
                }
                var r = Move(-1, worst, reflection);
                if (r.CompareTo(simplex[0]) < 0)
                {
                    var e = Move(2, r, other);
                    Accept(e.CompareTo(r) < 0 ? e : r);
                }
                else if (r.CompareTo(simplex[n - 1]) < 0)
                    Accept(r);
                else
                {
                    var target = r.CompareTo(worst) < 0 ? r : worst;
                    var c = Move(.5, target, other);
                    if (c.CompareTo(target) < 0)
                        Accept(c);
                    else
                    {
                        Array.Copy(simplex[0].X, center, n);
                        for (int i = 1; i <= n; i++)
                            Move(.5, simplex[i], simplex[i]);
                    }
                }
            }
            Array.Sort(simplex);
            return simplex[0];
        }
    }
}

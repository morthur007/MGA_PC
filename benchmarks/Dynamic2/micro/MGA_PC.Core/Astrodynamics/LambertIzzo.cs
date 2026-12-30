// SPDX-License-Identifier: MPL-2.0
using System;
using static System.Math;
namespace MGA_PC
{
    public static class LambertIzzo
    {
        struct Time : IEquation
        {
            public double l, target, sign;
            public int n;
            public SolverStatus Root(double lo, double hi, out double x)
            {
                double cube = Pow(l, 3);
                x = lo < 0 && hi > 0 ? 0 : (lo + hi) / 2;
                for (int step = 0; step < 8; step++)
                {
                    double f = Eval(x, out double d1), z = 1 - x * x;
                    if (Abs(f) <= 4 * MathCompat.MachineEpsilon * target)
                        return SolverStatus.Success;
                    if (!MathCompat.IsFinite(f + d1) || Abs(z) < 1e-5)
                        break;
                    double y2 = 1 - l * l * z, k = sign * 2 * (1 - l * l) * cube / Pow(y2, 1.5);
                    double d2 = (3 * (f + sign * target) + 5 * x * d1 + k) / z;
                    double d3 = (7 * x * d2 + 8 * d1 - 3 * k * l * l * x / y2) / z;
                    double numerator = d1 * d1 - .5 * f * d2;
                    double denominator = d1 * (d1 * d1 - f * d2) + f * f * d3 / 6;
                    if (!MathCompat.IsFinite(denominator) || Abs(denominator) <= 32 * MathCompat.MachineEpsilon * Abs(d1 * d1 * d1))
                        break;
                    double next = x - f * numerator / denominator;
                    if (!(next > lo && next < hi) || next == x)
                        break;
                    x = next;
                }
                // Restart from the original bracket if the high-order step failed.
                return RootSolver.Solve(this, lo, hi, out x);
            }
            public double Eval(double x, out double derivative)
            {
                derivative = double.NaN;
                if (x <= -1 || n > 0 && x >= 1)
                    return double.NaN;
                double z = 1 - x * x, y = Sqrt(1 - l * l * z), t;
                if (n == 0 && Abs(x - 1) < .15)
                {
                    // Battin series for 2F1(3,1;5/2;s).
                    double eta = y - l * x, s = (1 - l - x * eta) / 2, sum = 1, term = 1;
                    for (int i = 0; i < 80; i++)
                    {
                        term *= s * (3 + i) / (2.5 + i);
                        sum += term;
                        if (Abs(term) < 1e-17)
                            break;
                    }
                    t = eta * (2 * l + 2 * eta * eta * sum / 3);
                }
                else
                {
                    double psi = z > 0 ? Acos(MathCompat.Unit(x * y + l * z)) : MathCompat.Asinh((y - l * x) * Sqrt(-z));
                    t = ((psi + n * PI) / Sqrt(Abs(z)) - x + l * y) / z;
                }
                if (Abs(z) > 1e-7)
                    derivative = sign * (3 * x * t - 2 + 2 * l * l * l * x / y) / z;
                return sign * (t - target);
            }
        }
        public static LambertResult Solve(Vec3d a, Vec3d b, double mu, double tof, bool cw = false, int maxRevs = 0)
        {
            var result = new LambertResult();
            result.Status = Run(a, b, mu, tof, cw, maxRevs, result, out _);
            return result;
        }
        public static SolverStatus Single(Vec3d a, Vec3d b, double mu, double tof, out LambertArc arc, bool cw = false) => Run(a, b, mu, tof, cw, 0, null, out arc);
        static SolverStatus Run(Vec3d a, Vec3d b, double mu, double tof, bool cw, int max, LambertResult result, out LambertArc first)
        {Audit.Inc(0);
            first = default;
            double r = a.Norm, q = b.Norm, c = (a - b).Norm, s = (r + q + c) / 2;
            if (!(mu > 0 && tof > 0 && r > 0 && q > 0 && max >= 0 && MathCompat.IsFinite(mu + tof + s)))
                return SolverStatus.InvalidInput;
            var u = a / r;
            var v = b / q;
            var h = u.Cross(v);
            if (c == 0 || h.Norm < 1e-14)
                return SolverStatus.DegenerateGeometry;
            bool flip = (h.Z < 0) != cw;
            h = (flip ? -1 : 1) * h.Normalized();
            double l = (flip ? -1 : 1) * Sqrt(Max(0, 1 - c / s)), rho = MathCompat.Unit((r - q) / c), sigma = Sqrt(1 - rho * rho), g = Sqrt(mu * s / 2);
            var eq = new Time { l = l, target = tof * Sqrt(2 * mu / s) / s, sign = -1 };
            const double edge = .9999999999999998;
            for (int n = 0; n <= max; n++)
            {
                eq.n = n;
                double mid = 0, hi = 1;
                if (n == 0)
                {
                    while (eq.Eval(hi, out _) < 0 && hi < 1e12)
                        hi *= 2;
                }
                else
                {
                    double left = 0, right = edge;
                    eq.sign = 1;
                    for (int j = 0; j < 58; j++)
                    {
                        mid = (left + right) / 2;
                        eq.Eval(mid, out double slope);
                        if (slope > 0)
                            right = mid;
                        else
                            left = mid;
                    }
                    if (eq.Eval(mid, out _) > 0)
                        break;
                    hi = mid;
                }
                for (int branch = 0; branch < (n == 0 ? 1 : 2); branch++)
                {
                    eq.sign = branch == 0 ? -1 : 1;
                    var status = eq.Root(branch == 0 ? -edge : mid, branch == 0 ? hi : edge, out double x);
                    if (status != SolverStatus.Success)
                        return status;
                    if (!(Abs(eq.Eval(x, out _)) <= 1e-10 * eq.target))
                        return SolverStatus.NonConvergence;
                    double y = Sqrt(1 - l * l * (1 - x * x)), p = l * y - x, d = l * y + x, k = sigma * (y + l * x);
                    var va = (g / r) * ((p - rho * d) * u + k * h.Cross(u));
                    var vb = (g / q) * ((-(p + rho * d)) * v + k * h.Cross(v));
                    if (!MathCompat.IsFinite(va.Norm + vb.Norm))
                        return SolverStatus.NumericalFailure;
                    var arc = new LambertArc(va, vb, x, n);
                    if (n == 0)
                        first = arc;
                    if (result != null)
                    {
                        result.Solutions.Add(arc);
                        result.Nmax = n;
                    }
                    if (n > 0 && x == mid)
                        break;
                }
            }
            return SolverStatus.Success;
        }
    }
}

// SPDX-License-Identifier: MPL-2.0
using System;
using static System.Math;
namespace MGA_PC
{
    public static class KeplerPropagator
    {
        public static void Stumpff(double z, out double c, out double s)
        {
            if (Abs(z) < 1e-4)
            {
                c = .5 - z * (1.0 / 24 - z * (1.0 / 720 - z * (1.0 / 40320 - z / 3628800)));
                s = 1.0 / 6 - z * (1.0 / 120 - z * (1.0 / 5040 - z * (1.0 / 362880 - z / 39916800)));
                return;
            }
            double u = Sqrt(Abs(z));
            c = (1 - (z > 0 ? Cos(u) : Cosh(u))) / z;
            s = (1 - (z > 0 ? Sin(u) : Sinh(u)) / u) / z;
        }
        // Length scaled by initial radius, velocity by circular speed.
        struct Orbit : IEquation
        {
            public double a, b, t;
            public bool classical;
            public void Terms(double x, out double p, out double q, out double h)
            {
                if (classical)
                {
                    double k = Sqrt(Abs(a)), u = k * x;
                    h = (a > 0 ? Sin(u) : Sinh(u)) / k;
                    p = (1 - (a > 0 ? Cos(u) : Cosh(u))) / a;
                    q = (x - h) / a;
                }
                else
                {
                    Stumpff(a * x * x, out double c, out double s);
                    p = x * x * c;
                    q = x * x * x * s;
                    h = x - a * q;
                }
            }
            public double Eval(double x, out double d)
            {
                Terms(x, out double p, out double q, out double h);
                d = 1 + b * h + (1 - a) * p;
                return b * p + (1 - a) * q + x - t;
            }
        }
        public static SolverStatus Lagrangian(StateVector state, double mu, double dt, out StateVector end) => Propagate(state, mu, dt, out end, true);
        public static SolverStatus Propagate(StateVector state, double mu, double dt, out StateVector end, bool classical = false)
        {Audit.Inc(1);
            end = default;
            double r = state.R.Norm, v = Sqrt(mu / r);
            if (!(mu > 0 && r > 0 && MathCompat.IsFinite(mu + r + state.V.NormSq + Abs(dt))))
                return SolverStatus.InvalidInput;
            if (dt == 0)
            {
                end = state;
                return SolverStatus.Success;
            }
            var u = state.R / r;
            var w = state.V / v;
            double a = 2 - w.NormSq, t = dt * v / r;
            if (a > 1e-6)
                t = IEEERemainder(t, 2 * PI / Pow(a, 1.5));
            var eq = new Orbit { a = a, b = u.Dot(w), t = t, classical = classical && Abs(a) > 1e-4 };
            double bound = (t < 0 ? -1 : 1) * Min(1, 2 * Abs(t));
            for (int i = 0; i < 100 && eq.Eval(bound, out _) * Sign(bound) < 0; i++)
                bound *= 2;
            var status = RootSolver.Solve(eq, Min(0, bound), Max(0, bound), out double x);
            if (status != SolverStatus.Success)
                return status;
            eq.Terms(x, out double p, out double q, out double h);
            var pos = (1 - p) * u + (t - q) * w;
            var vel = (-h / pos.Norm) * u + (1 - p / pos.Norm) * w;
            end = new StateVector(r * pos, v * vel);
            return MathCompat.IsFinite(end.R.Norm + end.V.Norm) ? SolverStatus.Success : SolverStatus.NumericalFailure;
        }
    }
}

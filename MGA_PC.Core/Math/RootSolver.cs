// SPDX-License-Identifier: MPL-2.0
using System;
using static System.Math;
namespace MGA_PC
{
    public interface IEquation
    {
        double Eval(double x, out double derivative);
    }
    public static class RootSolver
    {
        // Increasing function. NaN derivative requests bisection.
        public static SolverStatus Solve<T>(T eq, double lo, double hi, out double x) where T : struct, IEquation
        {
            x = lo < 0 && hi > 0 ? 0 : (hi + lo) * .5;
            if (!(eq.Eval(lo, out _) <= 0 && eq.Eval(hi, out _) >= 0))
                return SolverStatus.NoSolution;
            for (int i = 0; i < 128; i++)
            {
                double f = eq.Eval(x, out double d);
                if (!MathCompat.IsFinite(f))
                    return SolverStatus.NumericalFailure;
                if (f == 0)
                    return SolverStatus.Success;
                if (f < 0)
                    lo = x;
                else
                    hi = x;
                double next = x - f / d;
                if (d > 0 && next == x || hi - lo <= 4 * MathCompat.MachineEpsilon * Max(Abs(x), 1e-15))
                    return SolverStatus.Success;
                x = next > lo && next < hi ? next : (hi + lo) * .5;
            }
            return SolverStatus.NonConvergence;
        }
    }
}

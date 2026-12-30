// SPDX-License-Identifier: MPL-2.0
using System;
using static System.Math;
namespace MGA_PC
{
    public static class MathCompat
    {
        public const double MachineEpsilon = 2.220446049250313e-16;
        public static bool IsFinite(double x) => !double.IsInfinity(x) && !double.IsNaN(x);
        public static double Clamp(double x, double a, double b) => Max(a, Min(b, x));
        public static double Acosh(double x) => x > 1e150 ? Log(x) + Log(2) : Log(x + Sqrt((x - 1) * (x + 1)));
        public static double Asinh(double x) => x < 0 ? -Asinh(-x) : x < 1e-8 ? x : x > 1e150 ? Log(x) + Log(2) : Log(x + Sqrt(1 + x * x));
        public static double Atanh(double x) => Abs(x) < 1e-8 ? x : 0.5 * Log((1 + x) / (1 - x));
        public static double Unit(double x) => Abs(x) <= 1 + 32 * MachineEpsilon ? Clamp(x, -1, 1) : double.NaN;
    }
}

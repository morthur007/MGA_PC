// SPDX-License-Identifier: MPL-2.0
using System;
using static System.Math;
namespace MGA_PC
{
    public readonly struct LambertArc
    {
        public readonly Vec3d V0, V1;
        public readonly double X;
        public readonly int Revolutions;
        public LambertArc(Vec3d a, Vec3d b, double x, int n)
        {
            V0 = a;
            V1 = b;
            X = x;
            Revolutions = n;
        }
    }
    public sealed class LambertResult
    {
        public SolverStatus Status
        {
            get; internal set;
        }
        public int Nmax
        {
            get; internal set;
        }
        public readonly System.Collections.Generic.List<LambertArc> Solutions = new System.Collections.Generic.List<LambertArc>();
    }
}

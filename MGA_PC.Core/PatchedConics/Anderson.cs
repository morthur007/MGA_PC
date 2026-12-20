// SPDX-License-Identifier: MPL-2.0
using System;
using static System.Math;
namespace MGA_PC
{
    // Small regularized multisecant extrapolation over all SOI velocities.
    internal sealed class Anderson
    {
        const int M = 5;
        readonly Vec3d[,] f, g;
        readonly double[,] A = new double[M, M + 1];
        readonly int size;
        int count;
        double previous = double.PositiveInfinity;
        public Anderson(int legs)
        {
            size = 2 * legs;
            f = new Vec3d[M + 1, size];
            g = new Vec3d[M + 1, size];
        }
        public void Set(int leg, Vec3d a, Vec3d b, Vec3d da, Vec3d db, double damping)
        {
            int j = leg * 2;
            f[0, j] = da;
            f[0, j + 1] = db;
            g[0, j] = a + damping * da;
            g[0, j + 1] = b + damping * db;
        }
        public void Step(Vec3d[] outgoing, Vec3d[] incoming, double residual)
        {
            if (residual > previous * 4)
                count = 0;
            double scale = 0;
            for (int i = 0; i < count; i++)
            {
                for (int j = 0; j <= count; j++)
                {
                    double dot = 0;
                    for (int k = 0; k < size; k++)
                        dot += (f[0, k] - f[i + 1, k]).Dot(j == count ? f[0, k] : f[0, k] - f[j + 1, k]);
                    A[i, j] = dot;
                }
                scale = Max(scale, A[i, i]);
            }
            for (int i = 0; i < count; i++)
                A[i, i] += Max(1e-24, scale * 1e-11);
            for (int i = 0; i < count; i++)
            {
                double d = A[i, i];
                for (int j = i; j <= count; j++)
                    A[i, j] /= d;
                for (int l = 0; l < count; l++)
                    if (l != i)
                    {
                        double q = A[l, i];
                        for (int j = i; j <= count; j++)
                            A[l, j] -= q * A[i, j];
                    }
            }
            double norm = 0;
            for (int i = 0; i < count; i++)
                norm += Abs(A[i, count]);
            for (int k = 0; k < size; k++)
            {
                var next = g[0, k];
                if (norm <= 15)
                {
                    for (int j = 0; j < count; j++)
                        next = next + A[j, count] * (g[j + 1, k] - g[0, k]);
                }
                else if (residual > previous)
                    next = next - .35 * f[0, k];
                if (k % 2 == 0)
                    outgoing[k / 2] = next;
                else
                    incoming[k / 2 + 1] = next;
                for (int i = Min(count + 1, M); i >= 1; i--)
                {
                    f[i, k] = f[i - 1, k];
                    g[i, k] = g[i - 1, k];
                }
            }
            previous = residual;
            count = Min(M, count + 1);
        }
    }
}

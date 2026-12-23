// SPDX-License-Identifier: MPL-2.0
using System;
using static System.Math;
namespace MGA_PC
{
    public readonly struct Vec3d
    {
        public readonly double X, Y, Z;
        public Vec3d(double x, double y, double z = 0)
        {
            X = x;
            Y = y;
            Z = z;
        }
        public double Dot(Vec3d b) => X * b.X + Y * b.Y + Z * b.Z;
        public Vec3d Cross(Vec3d b) => new Vec3d(Y * b.Z - Z * b.Y, Z * b.X - X * b.Z, X * b.Y - Y * b.X);
        public double NormSq => Dot(this);
        public double Norm => Sqrt(NormSq);
        public Vec3d Normalized()
        {
            double n = Norm;
            if (!(n > 0 && MathCompat.IsFinite(n)))
                throw new ArithmeticException();
            return this / n;
        }
        public static Vec3d operator +(Vec3d a, Vec3d b) => new Vec3d(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static Vec3d operator -(Vec3d a, Vec3d b) => a + (-1) * b;
        public static Vec3d operator *(double s, Vec3d a) => new Vec3d(s * a.X, s * a.Y, s * a.Z);
        public static Vec3d operator *(Vec3d a, double s) => new Vec3d(s * a.X, s * a.Y, s * a.Z);
        public static Vec3d operator /(Vec3d a, double s) => (1 / s) * a;
    }
}

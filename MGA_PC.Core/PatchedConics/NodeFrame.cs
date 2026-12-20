// SPDX-License-Identifier: MPL-2.0
using System;
namespace MGA_PC
{
    // KSP radial is orthogonal to velocity even off periapsis.
    public readonly struct NodeFrame
    {
        readonly Vec3d radial, normal, prograde;
        public NodeFrame(StateVector state)
        {
            prograde = state.V.Normalized();
            normal = state.R.Cross(prograde).Normalized();
            radial = prograde.Cross(normal);
        }
        public Vec3d Encode(Vec3d v) => new Vec3d(v.Dot(radial), v.Dot(normal), v.Dot(prograde));
        public Vec3d Decode(Vec3d v) => v.X * radial + v.Y * normal + v.Z * prograde;
        public const double DefaultThreshold = .01;
        public static bool NeedsCorrection(double dv, double threshold)
        {
            if (!(threshold >= 0 && threshold <= 10 && dv >= 0 && MathCompat.IsFinite(dv)))
                throw new ArgumentException("Limiar TCM deve ficar entre 0 e 10 m/s e o impulso deve ser finito");
            return dv > 0 && dv >= threshold;
        }
    }
}

// SPDX-License-Identifier: MPL-2.0
using System;
using static System.Math;
namespace MGA_PC
{
    public readonly struct SoiCrossing
    {
        public readonly double Dt;
        public readonly StateVector Relative;
        public bool Inbound => Relative.R.Dot(Relative.V) < 0;
        SoiCrossing(double dt, StateVector s)
        {
            Dt = dt;
            Relative = s;
        }
        public static double Transit(double mu, double rp, double soi, double speed)
        {
            if (!(mu > 0 && rp > 0 && soi > rp && speed > 0))
                return double.NaN;
            double a = mu / (speed * speed), e = 1 + rp / a, H = MathCompat.Acosh((1 + soi / a) / e);
            return a / speed * (e * Sinh(H) - H);
        }
        public static SolverStatus Create(BodySnapshot b, double rp, double speed, Vec3d radial, Vec3d tangent, bool inbound, out SoiCrossing crossing)
        {
            crossing = default;
            if (!(rp >= b.Safe && rp < b.Soi && speed > 0 && Abs(radial.Norm - 1) < 1e-10 && Abs(tangent.Norm - 1) < 1e-10 && Abs(radial.Dot(tangent)) < 1e-10))
                return SolverStatus.InvalidInput;
            double dt = (inbound ? -1 : 1) * Transit(b.Mu, rp, b.Soi, speed);
            double e = 1 + rp * speed * speed / b.Mu, p = rp * (1 + e), c = MathCompat.Unit((p / b.Soi - 1) / e), s = (inbound ? -1 : 1) * Sqrt(1 - c * c);
            var r = b.Soi * (c * radial + s * tangent);
            var v = Sqrt(b.Mu / p) * ((-s) * radial + (e + c) * tangent);
            crossing = new SoiCrossing(dt, new StateVector(r, v));
            return MathCompat.IsFinite(dt + r.Norm + v.Norm) && dt * r.Dot(v) > 0 ? SolverStatus.Success : SolverStatus.NumericalFailure;
        }
    }
}

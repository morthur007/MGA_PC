// SPDX-License-Identifier: MPL-2.0
using System;
using static System.Math;
namespace MGA_PC
{
    public static class EjectionSolver
    {
        // Oriented angle between actual and planned angular momentum, radians.
        public static double PlaneResidual(StateVector vessel, StateVector departure)
        {
            var a = vessel.R.Cross(vessel.V).Normalized();
            var b = departure.R.Cross(departure.V).Normalized();
            return Atan2(a.Cross(b).Norm, a.Dot(b));
        }
        // Projection maximizes alignment with the parking normal among planes containing vinf.
        public static SolverStatus Basis(Vec3d vinf, Vec3d normal, double mu, double rp, bool inbound, out Vec3d radial, out Vec3d tangent)
        {
            radial = tangent = default;
            if (!(mu > 0 && rp > 0 && vinf.Norm > 0 && normal.Norm > 0))
                return SolverStatus.InvalidInput;
            var u = vinf.Normalized();
            var perpendicular = normal.Cross(u);
            if (perpendicular.Norm < 1e-13 * normal.Norm)
                return SolverStatus.DegenerateGeometry;
            var w = perpendicular.Normalized();
            double a = (inbound ? 1 : -1) * Flyby.Half(vinf.Norm, mu, rp);
            radial = Sin(a) * u - Cos(a) * w;
            tangent = Cos(a) * u + Sin(a) * w;
            return SolverStatus.Success;
        }
        public static SolverStatus Circular(Vec3d vinf, Vec3d parkingNormal, double mu, double rp, out Vec3d position, out Vec3d burn)
        {
            position = burn = default;
            var st = Basis(vinf, parkingNormal, mu, rp, false, out var r, out var t);
            if (st != SolverStatus.Success)
                return st;
            position = rp * r;
            // A tilted escape from a fixed parking plane must burn at a node.
            var n = parkingNormal.Normalized();
            var u = vinf.Normalized();
            double s = Sin(Flyby.Half(vinf.Norm, mu, rp)), k = n.Cross(u).Norm;
            if (s > k)
                return SolverStatus.NoSolution;
            r = (-s / k) * (u - u.Dot(n) * n).Normalized() - Sqrt(1 - s * s / (k * k)) * n.Cross(u).Normalized();
            t = (u + s * r).Normalized();
            position = rp * r;
            burn = Flyby.Peri(vinf.Norm, mu, rp) * t - Sqrt(mu / rp) * n.Cross(r);
            return SolverStatus.Success;
        }
    }
}

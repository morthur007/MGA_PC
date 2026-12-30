// SPDX-License-Identifier: MPL-2.0
using System;
using System.Linq;
using static System.Math;
namespace MGA_PC
{
    // KSP can turn its inertial axes about the pole (Orbit.xyz +Z) between
    // sessions. Stored vectors must be turned with them before they are compared
    // with, or burned against, live orbits. Scalars and node-local components do not change.
    public static class FrameAlignment
    {
        // Angle below this is numerical noise.
        public const double Still = 1e-8;
        // Allowed mismatch after turning, relative to the body's distance.
        public const double Tolerance = 1e-6;

        // Angle that takes the saved position to the live one, about the pole.
        public static double Angle(Vec3d saved, Vec3d live) =>
            Atan2(saved.X * live.Y - saved.Y * live.X, saved.X * live.X + saved.Y * live.Y);

        // False when a turn about the pole cannot explain the live position.
        public static bool Explains(Vec3d saved, Vec3d live, double angle) =>
            (Turn(saved, angle) - live).Norm <= Tolerance * live.Norm;

        public static Vec3d Turn(Vec3d v, double angle)
        {
            double c = Cos(angle), s = Sin(angle);
            return new Vec3d(c * v.X - s * v.Y, s * v.X + c * v.Y, v.Z);
        }
        static double[] Turn(double[] v, double angle) =>
            v == null || v.Length != 3 ? v : FlightPlan.V(Turn(new Vec3d(v[0], v[1], v[2]), angle));

        public static EjectionPlan Turn(EjectionPlan p, double angle)
        {
            if (p == null) return null;
            var q = p.Copy();
            q.position = Turn(p.position, angle);
            q.velocity = Turn(p.velocity, angle);
            q.burn = Turn(p.burn, angle);
            q.exitPosition = Turn(p.exitPosition, angle);
            q.exitVelocity = Turn(p.exitVelocity, angle);
            return q;
        }
        public static FlightNode Turn(FlightNode n, double angle) => n == null ? null : new FlightNode
        {
            kind = n.kind, body = n.body, ut = n.ut, closedLoopCorrectionDv = n.closedLoopCorrectionDv,
            burn = Turn(n.burn, angle)
        };

        // Replaces the plan's members, keeping the plan object itself: the UI and
        // the node chain hold references to it.
        public static void TurnInPlace(FlightPlan p, double angle)
        {
            int bodies = p.departure?.sequence?.Length ?? 0;
            if (p.plane.Active()) p.plane.SetIncoming(EjectionPlan.Read(Turn(FlightPlan.V(p.plane.Incoming()),angle)));
            if (p.directPlane.Active()) p.directPlane.SetIncoming(EjectionPlan.Read(Turn(FlightPlan.V(p.directPlane.Incoming()),angle)));
            p.directNodes = p.directNodes?.Select(n => Turn(n, angle)).ToArray();
            p.departure = Turn(p.departure, angle);
            p.nodes = p.nodes?.Select(n => Turn(n, angle)).ToArray();
            p.directCapture = p.directCapture?.Select(n => Turn(n, angle)).ToArray();
            p.encounters = p.encounters?.Select(e => e == null ? null : new Encounter
            {
                body = e.body, ut = e.ut, pe = e.pe, radius = e.radius, atmosphere = e.atmosphere, dv = e.dv,
                position = Turn(e.position, angle), velocity = Turn(e.velocity, angle)
            }).ToArray();
            p.boundaries = p.boundaries?.Select(b => b == null ? null : new Boundary
            {
                body = b.body, side = b.side, leg = b.leg, ut = b.ut, drM = b.drM, dvMps = b.dvMps,
                localR = Turn(b.localR, angle), localV = Turn(b.localV, angle),
                primaryR = Turn(b.primaryR, angle), primaryV = Turn(b.primaryV, angle),
                lambertR = Turn(b.lambertR, angle), lambertV = Turn(b.lambertV, angle)
            }).ToArray();
            p.brakeOptions = p.brakeOptions?.Select(b => Turn(b, angle)).ToArray();
            if (p.resonantPair > 0 && p.returnSolution != null)
            {
                // Two asymptotic velocities per leg precede scalar time corrections.
                var q = (double[])p.returnSolution.Clone();
                for (int i = 0; i < 6*(bodies-1) && i+2 < q.Length; i += 3)
                {
                    var v = Turn(new Vec3d(q[i], q[i+1], q[i+2]), angle);
                    q[i] = v.X;
                    q[i+1] = v.Y;
                }
                p.returnSolution = q;
            }
            // DSM genes are (time fraction, inertial velocity offset) after the leg times.
            if (p.seed != null && bodies > 0)
            {
                var x = (double[])p.seed.Clone();
                for (int k = bodies; k + 3 < x.Length; k += 4)
                {
                    var v = Turn(new Vec3d(x[k + 1], x[k + 2], x[k + 3]), angle);
                    x[k + 1] = v.X;
                    x[k + 2] = v.Y;
                }
                p.seed = x;
            }
        }
        static Search.BrakePlan Turn(Search.BrakePlan b, double angle)
        {
            if (b == null) return null;
            var q = b.Copy();
            q.EntryR = Turn(b.EntryR, angle);
            q.EntryV = Turn(b.EntryV, angle);
            q.Aim = Turn(b.Aim, angle);
            q.Burn = Turn(b.Burn, angle);
            q.ReturnR = Turn(b.ReturnR, angle);
            q.ReturnV = Turn(b.ReturnV, angle);
            return q;
        }
    }
}

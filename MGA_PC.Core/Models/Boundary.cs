// SPDX-License-Identifier: MPL-2.0
using System;
namespace MGA_PC
{
    [Serializable]
    public sealed class Boundary
    {
        public string body, side;
        public int leg;
        public double ut, drM, dvMps;
        public double[] localR, localV, primaryR, primaryV, lambertR, lambertV;
        internal static Boundary Create(BodySnapshot b, Trajectory tr, int index, bool inbound)
        {
            var arc = tr.Legs[index];
            int i = inbound ? index + 1 : index;
            var t = inbound ? arc.End : arc.Start;
            var local = inbound ? tr.LocalEntry[i] : tr.LocalExit[i];
            var lambert = inbound ? arc.Arrival : arc.Departure;
            var planet = b.At(t);
            var r = planet.R + local.R;
            var v = planet.V + local.V;
            return new Boundary
            {
                body = b.Name,
                side = inbound ? "entry" : "exit",
                leg = index + 1,
                ut = b.ReferenceUT + t,
                localR = FlightPlan.V(local.R),
                localV = FlightPlan.V(local.V),
                primaryR = FlightPlan.V(r),
                primaryV = FlightPlan.V(v),
                lambertR = FlightPlan.V(lambert.R),
                lambertV = FlightPlan.V(lambert.V),
                drM = (r - lambert.R).Norm,
                dvMps = (v - lambert.V).Norm
            };
        }
    }
}

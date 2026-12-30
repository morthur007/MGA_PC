// SPDX-License-Identifier: MPL-2.0
using System;
using static System.Math;
namespace MGA_PC
{
    // Replay without resetting the spacecraft to the nominal Lambert state at each SOI.
    public sealed class BallisticReplay
    {
        public double EntryTime, PeError, EntryError, EntryVelocityError, ExitJump;
        public StateVector LocalEntry;
        static StateVector Coast(StateVector a, double gm, double dt)
        {
            if (KeplerPropagator.Propagate(a, gm, dt, out var b) != SolverStatus.Success)
                throw new ArithmeticException("Propagation failed");
            return b;
        }
        public static BallisticReplay[] Run(BodySnapshot[] bodies, Trajectory tr)
        {
            var rows = new BallisticReplay[tr.Legs.Length];
            StateVector local = tr.Ejection;
            for (int i = 0; i < rows.Length; i++)
            {
                var leg = tr.Legs[i];
                var origin = bodies[i];
                var target = bodies[i + 1];
                double burn = tr.Tau[i];
                if (i > 0)
                {
                    var before = Coast(rows[i - 1].LocalEntry, origin.Mu, burn - rows[i - 1].EntryTime);
                    local = new StateVector(before.R, before.V + tr.Burns[i]);
                }
                double start = tr.OutTime[i];
                StateVector Exit(double t) => Coast(local, origin.Mu, t - burn);
                if (!Cross(Exit, origin.Soi, 1, ref start))
                    break;
                var e = Exit(start);
                var o = origin.At(start);
                var ship = new StateVector(o.R + e.R, o.V + e.V);
                double jump = (ship.V - leg.Departure.V).Norm;
                if (leg.Dsm.Offset > 0)
                {
                    double t = leg.Start + leg.Dsm.Offset;
                    var s = Coast(ship, origin.CentralMu, t - start);
                    ship = new StateVector(s.R, s.V + leg.Dsm.Burn);
                    start = t;
                }
                StateVector Relative(double t)
                {
                    var s = Coast(ship, origin.CentralMu, t - start);
                    var b = target.At(t);
                    return new StateVector(s.R - b.R, s.V - b.V);
                }
                double end = leg.End;
                if (!Cross(Relative, target.Soi, -1, ref end) || end <= start)
                    break;
                var entry = Relative(end);
                var h = entry.R.Cross(entry.V);
                double pe = h.NormSq / target.Mu / (1 + (entry.V.Cross(h) / target.Mu - entry.R.Normalized()).Norm);
                var planet = target.At(leg.End);
                rows[i] = new BallisticReplay
                {
                    EntryTime = end,
                    LocalEntry = entry,
                    ExitJump = jump,
                    PeError = pe - tr.Periapsis[i + 1],
                    EntryError = (entry.R - (leg.Arrival.R - planet.R)).Norm,
                    EntryVelocityError = (entry.V - (leg.Arrival.V - planet.V)).Norm
                };
                if (pe < target.Safe)
                    break;
            }
            return rows;
        }
        static bool Cross(Func<double, StateVector> at, double radius, int sign, ref double time)
        {
            for (int i = 0; i < 24; i++)
            {
                var s = at(time);
                double gap = s.R.Norm - radius;
                double speed = s.R.Normalized().Dot(s.V);
                if (!(sign * speed > 0))
                    return false;
                if (Abs(gap) < Max(.001, 1e-12 * radius))
                    return true;
                time -= gap / speed;
            }
            return false;
        }
    }
}

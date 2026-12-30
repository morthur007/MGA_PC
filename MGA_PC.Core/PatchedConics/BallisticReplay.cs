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
        public static BallisticReplay[] Run(BodySnapshot[] bodies, Trajectory tr) => Replay(bodies,tr,null,null);
        internal static BallisticReplay[] Replay(BodySnapshot[] bodies,Trajectory tr,
            Func<int,StateVector,Vec3d> flyby,Func<int,StateVector,Vec3d> dsm)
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
                    local = new StateVector(before.R, before.V + (flyby==null?tr.Burns[i]:flyby(i,before)));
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
                    ship = new StateVector(s.R, s.V + (dsm==null?leg.Dsm.Burn:dsm(i,s)));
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
        // Apply the same nominal-UT targeting used by the node chain. The state
        // passed between patches is propagated, never reset to a stored arrival.
        public static BallisticReplay[] WithNodes(BodySnapshot[] bodies,Trajectory tr,FlightPlan plan)
        {
            return Replay(bodies,tr,(i,state)=>{
                var node=Array.Find(plan.nodes,a=>a.kind=="Flyby" && Abs(a.ut-plan.departure.epochs[i])<.001);
                if(node==null)throw new ArithmeticException("flyby");
                var delta=tr.Legs[i].Dsm.Offset>0 ?
                    LiveTarget.EncounterBurn(state,bodies[i].Mu,null,plan.boundaries[2*i],node) :
                    CourseCorrection.Assist(state,node.ut,tr.Burns[i],bodies[i],null,0,0,plan.boundaries[2*i].ut,
                        plan.boundaries[2*i+1],bodies[i+1].Mu,plan.departure.epochs[i+1],plan);
                if(!((delta-tr.Burns[i]).Norm<=10))throw new ArithmeticException("flyby correction");
                return delta;
            },(i,state)=>{
                var leg=tr.Legs[i];
                var end=plan.boundaries[2*i+1];
                double ut=bodies[0].ReferenceUT+(leg.Start+leg.Dsm.Offset);
                LambertArc arc;
                if(plan.IsReturn(i+1) ? !plan.ResolveSplit(state,end,bodies[i].CentralMu,ut,out arc) :
                    LambertIzzo.Single(state.R,EjectionPlan.Read(end.primaryR),bodies[i].CentralMu,end.ut-ut,out arc)!=SolverStatus.Success)
                    throw new ArithmeticException("DSM branch");
                var delta=arc.V0-state.V;
                if(!((delta-leg.Dsm.Burn).Norm<=10))throw new ArithmeticException("DSM correction");
                return delta;
            });
        }
        public bool OnTarget(double expectedTime) =>
            Abs(EntryTime-expectedTime)<=.001 && EntryError<=1 && EntryVelocityError<=1e-5 && Abs(PeError)<=1;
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

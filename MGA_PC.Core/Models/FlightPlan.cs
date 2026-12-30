// SPDX-License-Identifier: MPL-2.0
using System;
using System.Linq;
using System.Collections.Generic;
using static System.Math;
namespace MGA_PC
{
    [Serializable]
    public sealed class FlightNode
    {
        public string kind, body;
        public double ut, closedLoopCorrectionDv;
        public double[] burn;
    }
    [Serializable]
    public sealed class Encounter
    {
        public string body;
        public double ut, pe, radius, atmosphere, dv;
        public double[] position, velocity;
    }
    [Serializable]
    public sealed class FlightPlan
    {
        public int version = 2;
        public string searchVersion, searchPhase;
        public ArrivalPlane plane;
        public Search.CaptureAssistMode captureMode;
        public string selectedMoon;
        public Search.BrakePlan[] brakeOptions;
        public FlightNode[] directCapture;
        public Search.BrakePlan Brake => captureMode == Search.CaptureAssistMode.SingleMoon ?
            brakeOptions?.FirstOrDefault(x => x != null && x.Moon == selectedMoon) : null;
        // A mode switch never mutates the already tracked flight plan.
        public FlightNode[] directNodes;
        public ArrivalPlane directPlane;

        public FlightPlan Choose(string moon, ArrivalPlane locked = default)
        {
            var copy = (FlightPlan)MemberwiseClone();
            if (plane.Active())
            {
                if (Brake != null)
                {
                    copy.nodes = directNodes;
                    copy.plane = directPlane;
                    copy.directNodes = null;
                    copy.directPlane = default;
                    copy.selectedMoon = null;
                    copy.captureMode = Search.CaptureAssistMode.Disabled;
                    copy.departure = departure.Copy();
                    copy.departure.total = copy.nodes.Sum(n => EjectionPlan.Read(n.burn).Norm);
                    return copy.Choose(moon,locked);
                }
                if (string.IsNullOrEmpty(moon)) return this;
                // The direct approach TCM would miss the planned lunar corridor.
                copy.plane = default;
                copy.nodes = nodes.Where(n => n.kind != "TCM" || n.ut <= boundaries[boundaries.Length-2].ut).ToArray();
                var via = copy.Choose(moon);
                via.directNodes = nodes;
                via.directPlane = plane;
                if (!ArrivalPlane.Configure(via,0,plane.requested,locked))
                    throw new InvalidOperationException("Incompatible lunar plane");
                return via;
            }
            copy.directCapture = directCapture?.Length == 1 ? directCapture : new[] { nodes.Single(n => n.kind == "Capture") };
            copy.captureMode = string.IsNullOrEmpty(moon) ? Search.CaptureAssistMode.Disabled : Search.CaptureAssistMode.SingleMoon;
            copy.selectedMoon = moon;
            var list = nodes.Where(n => n.kind != "Capture" && n.kind != "MoonAim" && n.kind != "Circularize").ToList();
            if (copy.captureMode == Search.CaptureAssistMode.Disabled)
                list.Add(copy.directCapture[0]);
            else
            {
                var m = copy.Brake ?? throw new ArgumentException("Lua sem solução");
                if (m.Planet != departure.sequence.Last() || m.AimUT <= list.Last().ut || !(m.PeUT > m.ExitUT && m.ExitUT > m.EntryUT && m.EntryUT > m.AimUT))
                    throw new ArgumentException("Ordem da passagem lunar inválida");
                list.Add(new FlightNode { kind = "MoonAim", body = m.Planet, ut = m.AimUT, burn = m.Aim });
                if (!m.Ballistic)
                    list.Add(new FlightNode { kind = "Capture", body = m.Planet, ut = m.PeUT, burn = m.Burn });
            }
            if (copy.CircleRadius > 0)
                copy.ScheduleParking(list);
            copy.nodes = list.ToArray();
            copy.departure = departure.Copy();
            copy.departure.total = copy.nodes.Sum(n => EjectionPlan.Read(n.burn).Norm);
            return copy;
        }
        public double[] altitudes, seed;
        // Zero pair denotes legacy/non-resonant plans. Pair indexes the first
        // flyby in departure.sequence. Epochs store the fitted encounter times.
        public int resonantPair, returnYears, returnBranch, returnSeed;
        public double[] returnSolution;
        // Invariant under rotation of the KSP frame. See ReturnArc.Save.
        public double[] returnArc;
        public bool ResolveSplit(StateVector state,Boundary entry,double mu,double ut,out LambertArc result)
        {
            result=default;
            var split=ReturnArc.Load(this);
            return split!=null && IsReturn(entry.leg) &&
                split.Resolve(state.R,EjectionPlan.Read(entry.primaryR),mu,entry.ut-ut,out result);
        }
        public bool IsReturn(int leg) => resonantPair > 0 && leg == resonantPair+1;
        public int RequiredEncounters => (encounters?.Length ?? 0) + (Brake == null ? 0 : 1);
        public double captureApo, parkingRadius, arrivalMu;
        // Low circular stores its requested radius in the direct encounter.
        // Legacy plans without a stored GM are completed on selected refit.
        public double CircleRadius => arrivalMu <= 0 ? 0 : parkingRadius > 0 ? parkingRadius :
            captureApo <= 0 && Brake != null ? encounters.Last().pe : 0;

        void ScheduleParking(List<FlightNode> list)
        {
            var b = Brake;
            var e = encounters.Last();
            double ut = b?.PeUT ?? directCapture[0].ut;
            var start = new StateVector(EjectionPlan.Read(b?.ReturnR ?? e.position),
                                        EjectionPlan.Read(b?.ReturnV ?? e.velocity));
            if (KeplerPropagator.Propagate(start, arrivalMu, ut - (b?.ExitUT ?? e.ut), out var at) != SolverStatus.Success)
                throw new ArithmeticException("Parking approach");
            double p = b?.Pe ?? e.pe, r = CircleRadius;
            if (!(p > 0 && r > 0 && MathCompat.IsFinite(p+r+arrivalMu)))
                throw new ArithmeticException("Parking radius");
            // When the arrival Pe is above the requested low circle, this
            // burn becomes the transfer's apoapsis and the final burn is retrograde.
            var tangent = at.R.Cross(at.V).Cross(at.R).Normalized();
            if (b != null)
            {
                list.RemoveAll(n => n.kind == "Capture");
                var dv = Search.MoonBrake.Capture(at, arrivalMu, r);
                if (dv.Norm > 1e-8)
                    list.Add(new FlightNode { kind="Capture", body=e.body, ut=ut, burn=V(dv) });
            }
            double change = Sqrt(arrivalMu/r) - Sqrt(2*arrivalMu*p/(r*(p+r)));
            if (Abs(change) > 1e-8)
                list.Add(new FlightNode { kind="Circularize", body=e.body,
                    ut=ut+Search.Arrival.HalfPeriod(arrivalMu,p,r), burn=V(-change*tangent) });
        }
        public double ParkingCost(Search.BrakePlan via = null) => parkingRadius <= 0 ? 0 :
            Search.Arrival.ViaPe(arrivalMu, via?.Pe ?? encounters.Last().pe, via?.Ap ?? captureApo, parkingRadius);
        public double ArrivalSaving(Search.BrakePlan via) => plane.Active() ?
            Choose(null).departure.total - (Brake == via ? departure.total : Choose(via.Moon).departure.total) :
            captureApo <= 0 ? via.CircularSaving :
            EjectionPlan.Read((directCapture?.FirstOrDefault() ?? nodes.Last(n => n.kind == "Capture")).burn).Norm
            + ParkingCost() - via.MoonAssistedEllipticalCaptureDv - ParkingCost(via);
        public Search.SecondaryMoonEncounter[] secondaryMoonEncounters;
        public EjectionPlan departure;
        public FlightNode[] nodes;
        public Encounter[] encounters;
        public double planeDeg;
        public Boundary[] boundaries;
        public double gateCResidual, initialResidual;
        public int iterations;
        public static double[] V(Vec3d a) => new[] { a.X, a.Y, a.Z };
        public static EjectionPlan Create(BodySnapshot[] bodies, Trajectory path, string vessel, string parent)
        {
            if (path.Status != SolverStatus.Success || !path.SynchronizedDeparture.HasValue)
                throw new InvalidOperationException("Exportação exige partida sincronizada convergente");
            var d = path.SynchronizedDeparture.Value;
            var b = bodies[0];
            var origin = b.At(path.OutTime[0]);
            var leg = path.Legs[0].Departure;
            return new EjectionPlan
            {
                schema = 1,
                frame = "Orbit.xyz",
                vessel = vessel,
                body = b.Name,
                parent = parent,
                sequence = bodies.Select(x => x.Name).ToArray(),
                epochs = path.Tau.Select(t => b.ReferenceUT + t).ToArray(),
                position = V(d.Before.R),
                velocity = V(d.Before.V),
                burn = V(d.Burn),
                exitPosition = V(leg.R - origin.R),
                exitVelocity = V(leg.V - origin.V),
                ut = b.ReferenceUT + d.Tau,
                exitUT = b.ReferenceUT + path.OutTime[0],
                mu = b.Mu,
                soi = b.Soi,
                total = path.DeltaV
            };
        }
        public static FlightPlan Build(BodySnapshot[] bodies, Trajectory tr, string vessel, string primary)
        {
            var plan = new FlightPlan { departure = Create(bodies, tr, vessel, primary), encounters = new Encounter[bodies.Length - 1] };
            var d = tr.SynchronizedDeparture.Value;
            plan.planeDeg = 180 / PI * Acos(MathCompat.Unit(d.Before.R.Cross(d.Before.V).Normalized().Dot(d.After.R.Cross(d.After.V).Normalized())));
            var list = new List<FlightNode>();
            double epoch = bodies[0].ReferenceUT;
            void Add(string kind, string body, double time, Vec3d delta)
            {
                // A ballistic flyby still needs a live correction at periapsis.
                if (kind == "Flyby" || delta.Norm > 1e-8)
                    list.Add(new FlightNode { kind = kind, body = body, ut = epoch + time, burn = V(delta) });
            }
            for (int i = 0; i < bodies.Length; i++)
            {
                var b = bodies[i];
                if (i > 0)
                {
                    var leg = tr.Legs[i - 1];
                    var local = b.At(leg.End);
                    if (leg.Dsm.Offset > 0)
                        Add("DSM", primary, leg.Start + leg.Dsm.Offset, leg.Dsm.Burn);
                    plan.encounters[i - 1] = new Encounter
                    {
                        body = b.Name,
                        ut = epoch + leg.End,
                        pe = tr.Periapsis[i],
                        radius = b.Radius,
                        atmosphere = b.Atmosphere,
                        dv = tr.Burns[i].Norm,
                        position = V(leg.Arrival.R - local.R),
                        velocity = V(leg.Arrival.V - local.V)
                    };
                }
                Add(i == 0 ? "Ejection" : i == bodies.Length - 1 ? "Capture" : "Flyby", b.Name, tr.Tau[i], tr.Burns[i]);
            }
            plan.nodes = list.ToArray();
            plan.resonantPair = tr.Pair;
            plan.returnYears = tr.Years;
            plan.returnBranch = tr.Branch;
            plan.returnSolution = tr.Solution;
            plan.returnArc = tr.Split?.Save();
            plan.gateCResidual = tr.Residual;
            plan.initialResidual = tr.InitialResidual;
            plan.iterations = tr.Iterations;
            plan.boundaries = new Boundary[2 * tr.Legs.Length];
            for (int j = 0; j < tr.Legs.Length; j++)
            {
                plan.boundaries[2 * j] = Boundary.Create(bodies[j], tr, j, false);
                plan.boundaries[2 * j + 1] = Boundary.Create(bodies[j + 1], tr, j, true);
            }
            return plan;
        }
        public static double BurnSeconds(double mass, double thrust, double isp, double dv)
        {
            if (!(mass > 0 && thrust > 0 && isp > 0 && dv >= 0))
                return double.NaN;
            double ve = 9.80665 * isp;
            return mass * ve / thrust * (1 - Exp(-dv / ve));
        }
    }
}

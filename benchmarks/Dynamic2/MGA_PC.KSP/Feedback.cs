// SPDX-License-Identifier: MPL-2.0
using System;
using System.Linq;
using UnityEngine;
namespace MGA_PC.KSP
{
    internal sealed partial class NodeChain
    {
        internal static string UnsafePatch(Orbit o)
        {
            if (o?.referenceBody==null) return MgaLoc.T("Sem patch para conferir o periastro.");
            return Search.PeriapsisSafety.Issue(KspBodySnapshot.Capture(o.referenceBody,o.StartUT),o.PeR,o.StartUT);
        }
        internal static void RequireSafe(Orbit o)
        {
            string error=UnsafePatch(o);
            if(error!=null) throw new InvalidOperationException(error);
        }
        internal string EncounterWarning { get; private set; }

        void CheckAccuracy(FlightPlan plan,int leg,Orbit patch)
        {
            var expected=plan.encounters[leg-1];
            // Inclined arrivals intentionally target a different final SOI point.
            if (plan.plane.Applies(leg,plan) && plan.plane.aim!=0) return;
            var actual=KspOrbitAdapter.At(patch,patch.StartUT);
            double dt=patch.StartUT-expected.ut;
            double dr=(actual.R-EjectionPlan.Read(expected.position)).Norm;
            double dv=(actual.V-EjectionPlan.Read(expected.velocity)).Norm;
            double dp=patch.PeR-expected.pe;
            if (Math.Abs(dt)<=.001 && dr<=1 && dv<=1e-5 && Math.Abs(dp)<=1) return;
            string warning=MgaLoc.Format("Encontro {0} com {1} fora do alvo. Δt {2:G4} s, Δr {3:G4} m, Δv {4:G4} m/s, ΔPe {5:G4} m. Revise a TCM.",
                leg,expected.body,dt,dr,dv,dp);
            Debug.LogWarning("[MGA_PC] "+warning);
            EncounterWarning=warning;
        }

        // Check the prefix through the flyby about to be inserted. Its outgoing
        // orbit (and the next SOI) can only be checked after the solver rebuild.
        internal static string CheckReturns(FlightPlan plan, System.Collections.Generic.IEnumerable<Orbit> patches,
            int firstLeg, out Orbit arrival, int throughLeg=int.MaxValue)
        {
            arrival = null;
            int leg = firstLeg;
            string Missing() => MgaLoc.Format("Encontro {0} com {1} não confirmado. Confira os trechos antes de queimar.",
                leg,plan.encounters[leg-1].body);
            double since = plan.boundaries.Single(b => b.leg == leg && b.side == "exit").ut;
            double lastEnd = double.NegativeInfinity;
            foreach (var o in Current(patches))
            {
                if (o.referenceBody == null || o.StartUT <= since ||
                    o.patchStartTransition == Orbit.PatchTransitionType.MANEUVER ||
                    o.referenceBody.bodyName == plan.departure.parent) continue;
                var expected = plan.encounters[leg-1];
                // Reject an early return and never substitute the second encounter
                // for a missing first one. Allow one SOI transit of timing drift.
                double transit = plan.departure.epochs[leg] - expected.ut;
                if (o.referenceBody.bodyName != expected.body || o.StartUT < lastEnd ||
                    Math.Abs(o.StartUT-expected.ut) > transit) return Missing();
                if (UnsafePatch(o) != null)
                    return MgaLoc.Format("Periastro inseguro no encontro {0} com {1}. Não execute a próxima queima. Revise a TCM.",
                        leg, expected.body);
                if (leg == plan.encounters.Length || leg == throughLeg)
                {
                    arrival = o;
                    return null;
                }
                lastEnd = o.EndUT;
                leg++;
            }
            return Missing();
        }

        // Split returns retain the branch identified on the finite ballistic parent.
        internal static FlightNode TargetDsm(FlightPlan plan, FlightNode node, StateVector actual, double mu)
        {
            var entry = plan.boundaries.FirstOrDefault(b => b.side == "entry" && b.ut > node.ut);
            LambertArc arc;
            if (entry == null || !(plan.boundaries[2 * (entry.leg - 1)].ut < node.ut) ||
                (plan.IsReturn(entry.leg)
                    ? !plan.ResolveSplit(actual,entry,mu,node.ut,out arc)
                    : LambertIzzo.Single(actual.R,EjectionPlan.Read(entry.primaryR),mu,entry.ut-node.ut,out arc)!=SolverStatus.Success))
                throw new InvalidOperationException(MgaLoc.T("A transferência não fechou. Amplie a janela ou revise os corpos."));
            var dv = arc.V0 - actual.V;
            double delta = (dv - EjectionPlan.Read(node.burn)).Norm;
            if (!(delta <= 10))
                throw new InvalidOperationException(MgaLoc.Format("Correção fora do limite em {0} Δ={1:R} m/s",node.body,delta));
            return new FlightNode { kind=node.kind, body=node.body, ut=node.ut, burn=FlightPlan.V(dv), closedLoopCorrectionDv=delta };
        }

        FlightNode Correct(FlightNode nominal)
        {
            var brake = source.Brake;
            Orbit verifiedArrival = null;
            if (source.resonantPair > 0 && nominal.kind=="Flyby")
            {
                int through=Array.FindIndex(source.departure.epochs,t=>Math.Abs(t-nominal.ut)<.001);
                if (through<1) throw new InvalidOperationException(MgaLoc.T("Época de encontro desconhecida"));
                var reason=CheckReturns(source,ship.patchedConicSolver.flightPlan,1,out verifiedArrival,through);
                if (reason!=null) throw new InvalidOperationException(reason);
            }
            if (source.resonantPair > 0 && (nominal.kind == "MoonAim" || nominal.kind == "Capture" && brake == null))
            {
                var reason = CheckReturns(source, ship.patchedConicSolver.flightPlan, 1, out verifiedArrival);
                if (reason != null) throw new InvalidOperationException(reason);
            }
            if (nominal.kind == "Circularize")
            {
                var first = owned.Last();
                if (scheduled[next-1].kind == "Capture")
                    return LunarFlight.Circularize(source, nominal, first.nextPatch, first.UT);
                var back = LunarFlight.Return(brake, ship.patchedConicSolver.flightPlan);
                return LunarFlight.Circularize(source, nominal, back, brake.PeUT);
            }
            if (brake != null && (nominal.kind == "MoonAim" || nominal.kind == "Capture"))
            {
                var actual = ship.patchedConicSolver.flightPlan;
                if (nominal.kind == "Capture")
                    return LunarFlight.Capture(brake, LunarFlight.Return(brake, actual), nominal, source.CircleRadius, plan: source);
                var arrivalPatch = verifiedArrival ?? actual.FirstOrDefault(o => o?.referenceBody?.bodyName == brake.Planet && o.StartUT > owned.Last().UT && o.patchStartTransition != Orbit.PatchTransitionType.MANEUVER);
                if (arrivalPatch == null)
                    throw new InvalidOperationException(MgaLoc.Format("Sem entrada em {0}",brake.Planet));
                RequireSafe(arrivalPatch);
                LunarFlight.Corridor(actual.Where(o => o?.referenceBody?.bodyName != source.departure.parent), brake, verifiedArrival?.StartUT ?? owned.Last().UT, brake.AimUT, false);
                var moon = FlightGlobals.Bodies.Single(b => b.bodyName == brake.Moon);
                return LunarFlight.Aim(brake, arrivalPatch, KspBodySnapshot.Capture(moon, brake.AimUT), nominal);
            }
            if (nominal.kind == "TCM" && FinalCorrection(nominal))
            {
                var incoming = ship.patchedConicSolver.flightPlan.Last(o => o?.referenceBody?.bodyName == nominal.body &&
                    o.StartUT <= nominal.ut && (o.EndUT >= nominal.ut || o.patchEndTransition == Orbit.PatchTransitionType.FINAL));
                var trim = source.plane.Aim(source,KspOrbitAdapter.At(incoming,nominal.ut),incoming.referenceBody.gravParameter,
                    nominal.ut,source.boundaries.Last(),source.arrivalMu,source.departure.epochs.Last());
                return new FlightNode {kind=nominal.kind,body=nominal.body,ut=nominal.ut,burn=FlightPlan.V(trim)};
            }
            if (nominal.kind != "Flyby" && nominal.kind != "Capture")
                return nominal;
            var patches = ship.patchedConicSolver.flightPlan;
            var dep = source.departure;
            int leg = Array.FindIndex(dep.epochs, t => Math.Abs(t - nominal.ut) < .001);
            if (leg < 1)
                throw new InvalidOperationException(MgaLoc.T("Época de encontro desconhecida"));
            var lower = verifiedArrival == null ? owned.Last().UT : source.boundaries[2*(leg-1)].ut;
            foreach (var o in patches)
            {
                if (o == null || o.referenceBody == null || o.StartUT <= lower || o.StartUT >= nominal.ut)
                    continue;
                var name = o.referenceBody.bodyName;
                if (name == dep.parent || name == nominal.body)
                    continue;
                var before = KspOrbitAdapter.At(o, o.StartUT);
                double mu = o.referenceBody.gravParameter;
                double speed2 = before.V.NormSq - 2 * mu / before.R.Norm;
                double effect = speed2 > 0 ? 2 * Math.Sqrt(speed2) / (1 + o.PeR * speed2 / mu) : double.NaN;
                throw new InvalidOperationException(MgaLoc.Format("SOI secundária {0} UT={1:R} PeR={2:R} efeito assintótico estimado={3:R} m/s antes de {4}",name,o.StartUT,o.PeR,effect,nominal.kind));
            }
            var patch = verifiedArrival ?? patches.FirstOrDefault(o => o != null && o.referenceBody != null && o.referenceBody.bodyName == nominal.body && o.StartUT > lower && o.patchStartTransition != Orbit.PatchTransitionType.MANEUVER);
            if (patch == null)
                throw new InvalidOperationException(MgaLoc.Format("Sem patch real para {0}",nominal.body));
            var body = patch.referenceBody;
            RequireSafe(patch);
            CheckAccuracy(source,leg,patch);
            var planned = EjectionPlan.Read(nominal.burn);
            double ut = nominal.ut;
            Vec3d dv;
            if (nominal.kind == "Capture")
            {
                ut = patch.epoch - patch.meanAnomalyAtEpoch / patch.meanMotion;
                if (patch.eccentricity < 1 && patch.period > 0)
                    ut += Math.Ceiling((patch.StartUT - ut) / patch.period) * patch.period;
                if (!(ut >= patch.StartUT && ut > Planetarium.GetUniversalTime()))
                    throw new InvalidOperationException(MgaLoc.T("Pe real indisponível"));
                dv = source.plane.Active() ? source.plane.Capture(source,KspOrbitAdapter.At(patch,ut),body.gravParameter) : source.CircleRadius > 0 ?
                    Search.MoonBrake.Capture(KspOrbitAdapter.At(patch,ut),body.gravParameter,source.CircleRadius) :
                    LiveTarget.EncounterBurn(KspOrbitAdapter.At(patch, ut), body.gravParameter, source.boundaries[2 * leg - 1], null, nominal);
            }
            else
            {
                var outbound = source.boundaries[2 * leg];
                var arrival = source.boundaries[2 * leg + 1];
                var dest = FlightGlobals.Bodies.First(b => b.bodyName == arrival.body);
                var state = KspOrbitAdapter.At(patch, ut);
                dv = source.nodes.Any(n => n.kind == "DSM" && n.ut > ut && n.ut < arrival.ut) ?
                LiveTarget.EncounterBurn(state, body.gravParameter, null, outbound, nominal) :
                CourseCorrection.Assist(state, ut, planned, KspBodySnapshot.Capture(body, ut), null, 0, 0, outbound.ut, arrival, dest.gravParameter, dep.epochs[leg + 1],source);
            }
            double delta = (dv - planned).Norm;
            if (!(delta <= 10))
                throw new InvalidOperationException(MgaLoc.Format("Correção fora do limite em {0} Δ={1:R} m/s",nominal.body,delta));
            Debug.Log($"[MGA_PC] {nominal.kind} {nominal.body} UT={ut:R} closedLoopCorrectionDv={delta:R}");
            return new FlightNode { body = nominal.body, kind = nominal.kind, ut = ut, burn = FlightPlan.V(dv), closedLoopCorrectionDv = delta };
        }
    }
}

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
        FlightNode Correct(FlightNode nominal)
        {
            var brake = source.Brake;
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
                    return LunarFlight.Capture(brake, LunarFlight.Return(brake, actual), nominal, source.CircleRadius);
                var arrivalPatch = actual.FirstOrDefault(o => o?.referenceBody?.bodyName == brake.Planet && o.StartUT > owned.Last().UT && o.patchStartTransition != Orbit.PatchTransitionType.MANEUVER);
                if (arrivalPatch == null)
                    throw new InvalidOperationException(MgaLoc.Format("Sem entrada em {0}",brake.Planet));
                RequireSafe(arrivalPatch);
                LunarFlight.Corridor(actual.Where(o => o?.referenceBody?.bodyName != source.departure.parent), brake, owned.Last().UT, brake.AimUT, false);
                var moon = FlightGlobals.Bodies.Single(b => b.bodyName == brake.Moon);
                return LunarFlight.Aim(brake, arrivalPatch, KspBodySnapshot.Capture(moon, brake.AimUT), nominal);
            }
            if (nominal.kind != "Flyby" && nominal.kind != "Capture")
                return nominal;
            var patches = ship.patchedConicSolver.flightPlan;
            var dep = source.departure;
            int leg = Array.FindIndex(dep.epochs, t => Math.Abs(t - nominal.ut) < .001);
            if (leg < 1)
                throw new InvalidOperationException(MgaLoc.T("Época de encontro desconhecida"));
            var lower = owned.Last().UT;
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
            var patch = patches.FirstOrDefault(o => o != null && o.referenceBody != null && o.referenceBody.bodyName == nominal.body && o.StartUT > lower && o.patchStartTransition != Orbit.PatchTransitionType.MANEUVER);
            if (patch == null)
                throw new InvalidOperationException(MgaLoc.Format("Sem patch real para {0}",nominal.body));
            var body = patch.referenceBody;
            RequireSafe(patch);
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
                dv = source.CircleRadius > 0 ?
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
                CourseCorrection.Assist(state, ut, planned, KspBodySnapshot.Capture(body, ut), null, 0, 0, outbound.ut, arrival, dest.gravParameter, dep.epochs[leg + 1]);
            }
            double delta = (dv - planned).Norm;
            if (!(delta <= 10))
                throw new InvalidOperationException(MgaLoc.Format("Correção fora do limite em {0} Δ={1:R} m/s",nominal.body,delta));
            Debug.Log($"[MGA_PC] {nominal.kind} {nominal.body} UT={ut:R} closedLoopCorrectionDv={delta:R}");
            return new FlightNode { body = nominal.body, kind = nominal.kind, ut = ut, burn = FlightPlan.V(dv), closedLoopCorrectionDv = delta };
        }
    }
}

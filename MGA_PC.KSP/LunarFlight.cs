// SPDX-License-Identifier: MPL-2.0
using System;
using System.Collections.Generic;
using System.Linq;
using MGA_PC.Search;
using UnityEngine;
namespace MGA_PC.KSP
{
    internal static class LunarFlight
    {
        // Use the near-body radius, not the much larger SOI, to bound absolute drift.
        internal static double PeLimit(double radius) => Math.Min(25, Math.Max(5, 2e-7 * radius));
        static InvalidOperationException Stop(Orbit o, string reason) => new InvalidOperationException(FormattableString.Invariant(
            $"{reason} {o.referenceBody.bodyName} UT={o.StartUT:R} Pe alt.={(o.PeR - o.referenceBody.Radius) / 1000:F3} km"));
        static void CheckSafe(Orbit o, double margin)
        {
            NodeChain.RequireSafe(o);
            var b = o.referenceBody;
            if (!(o.PeR > b.Radius + (b.atmosphere ? b.atmosphereDepth : 0) + margin))
                throw Stop(o, MgaLoc.T("Passagem insegura"));
        }
        // recovery: keep every safety floor but drop the match against the nominal pass.
        internal static void Corridor(IEnumerable<Orbit> patches, BrakePlan b, double since, double until, bool allowMoon, bool recovery = false)
        {
            int hits = 0;
            foreach (var o in patches)
            {
                if (o?.referenceBody == null || o.StartUT <= since || o.StartUT >= until)
                    continue;
                string name = o.referenceBody.bodyName;
                if (name == b.Planet)
                    continue;
                if (allowMoon && name == b.Moon && ++hits == 1)
                {
                    var moon = KspBodySnapshot.Capture(o.referenceBody, o.StartUT);
                    double floor = MoonBrake.SafeRadius(moon, b.Clearance);
                    if (!(o.PeR > floor && o.PeR < moon.Soi && b.MoonPe > floor &&
                        o.StartUT < b.MoonPeUT && b.MoonPeUT < o.EndUT))
                        throw Stop(o, MgaLoc.Format("Freio inseguro, Pe mínimo {0} em",Human.Alt(floor, moon.Radius)));
                    if (!MoonBrake.SafeInbound(KspOrbitAdapter.At(o, o.StartUT), moon.Mu, floor, out var fromState) ||
                        Math.Abs(fromState - o.PeR) > PeLimit(moon.Radius))
                        throw Stop(o, MgaLoc.T("Estado de entrada lunar incompatível em"));
                    Debug.Log(FormattableString.Invariant($"[MGA_PC] moonSafety body={moon.Name} actualMoonPeR={o.PeR:R} statePeR={fromState:R} minSafePeR={floor:R}"));
                    if (!recovery && !(Math.Abs(o.PeR - b.MoonPe) < PeLimit(o.referenceBody.Radius) && Math.Abs(o.StartUT - b.EntryUT) < 1))
                        throw Stop(o, MgaLoc.T("Mira fora da tolerância em"));
                    continue;
                }
                throw Stop(o, MgaLoc.T("SOI secundária"));
            }
            if (allowMoon && hits != 1)
                throw new InvalidOperationException(MgaLoc.Format("Passagem por {0} ausente na trajetória do jogo. Confira a mira lunar e os trechos no mapa.",b.Moon));
        }
        internal static FlightNode Aim(BrakePlan b, Orbit patch, BodySnapshot moon, FlightNode n)
        {
            if (patch == null || patch.referenceBody.bodyName != b.Planet || n.ut < patch.StartUT ||
                (n.ut > patch.EndUT + 1 && patch.patchEndTransition != Orbit.PatchTransitionType.FINAL))
                throw new InvalidOperationException(MgaLoc.Format("Sem trecho de mira em {0}",b.Planet));
            var state = KspOrbitAdapter.At(patch, n.ut);
            var dv = MoonBrake.Retarget(state, n.ut, moon, b);
            var test = LunarPolicy.Find(moon, new StateVector(state.R, state.V + dv), n.ut, b.MoonPeUT - n.ut);
            double floor = MoonBrake.SafeRadius(moon, b.Clearance);
            if (test == null || !(b.MoonPe > floor && test.PeR > floor && Math.Abs(test.PeR - b.MoonPe) < PeLimit(moon.Radius)))
            {
                double before = test?.PeR ?? double.NaN;
                bool solved = b.MoonPe > floor && MoonBrake.TryRetargetPe(state, n.ut, moon, b, floor, b.MoonPe, out dv, out double after, out int iters);
                Debug.Log(FormattableString.Invariant($"[MGA_PC] moonAim_resolve body={b.Moon} converged={solved} peBefore={before:R} goalPe={b.MoonPe:R} minSafePeR={floor:R}"));
                if (!solved)
                    throw new InvalidOperationException(MgaLoc.Format("Mira lunar insegura em {0}",b.Moon));
            }
            return Updated(n, n.ut, dv);
        }
        static FlightNode Updated(FlightNode n, double ut, Vec3d dv, double limit = 10)
        {
            double delta = (dv - EjectionPlan.Read(n.burn)).Norm;
            if (!(delta <= limit && dv.Norm > 0))
                throw new InvalidOperationException(MgaLoc.T("Correção lunar fora do limite"));
            Debug.Log(FormattableString.Invariant($"[MGA_PC] {n.kind} {n.body} UT={ut:R} closedLoopCorrectionDv={delta:R}"));
            return new FlightNode { kind = n.kind, body = n.body, burn = FlightPlan.V(dv), ut = ut, closedLoopCorrectionDv = delta };
        }
        internal static Orbit Return(BrakePlan b, IEnumerable<Orbit> patches, bool recovery = false)
        {
            Corridor(patches, b, b.AimUT, recovery ? double.MaxValue : b.PeUT, true, recovery);
            var back = patches.FirstOrDefault(o => o?.referenceBody?.bodyName == b.Planet && o.StartUT > b.MoonPeUT && o.patchStartTransition != Orbit.PatchTransitionType.MANEUVER);
            if (back == null)
                throw new InvalidOperationException(MgaLoc.T("Retorno ao planeta ausente. Confira os trechos no mapa."));
            CheckSafe(back, b.Margin);
            var expected = new StateVector(EjectionPlan.Read(b.ReturnR), EjectionPlan.Read(b.ReturnV));
            if (KeplerPropagator.Propagate(expected, back.referenceBody.gravParameter, back.StartUT - b.ExitUT, out var aligned) != SolverStatus.Success)
                throw Stop(back, MgaLoc.T("Retorno inválido em"));
            var state = KspOrbitAdapter.At(back, back.StartUT);
            double dr = (state.R - aligned.R).Norm, dp = back.PeR - b.Pe;
            Debug.Log(FormattableString.Invariant($"[MGA_PC] Freio {b.Moon} balístico lunar dv=0 m/s retorno {b.Planet} drM={dr:R} dPe={dp:R}"));
            if (!recovery && !(dr <= 2 * PeLimit(back.referenceBody.Radius) && Math.Abs(dp) <= PeLimit(back.referenceBody.Radius)))
                throw Stop(back, MgaLoc.T("Desvio pós-lua em"));
            return back;
        }
        internal static FlightNode Capture(BrakePlan b, Orbit back, FlightNode n, double parking = 0, bool recovery = false, FlightPlan plan = null)
        {
            double ut = back.epoch - back.meanAnomalyAtEpoch / back.meanMotion;
            if (back.eccentricity < 1 && back.period > 0)
                ut += Math.Ceiling((back.StartUT - ut) / back.period) * back.period;
            if (!(ut > Planetarium.GetUniversalTime() && (recovery || Math.Abs(ut - b.PeUT) < 5)))
                throw Stop(back, MgaLoc.T("Instante de captura inválido em"));
            // A recovered pass is budgeted by the caller as a terminal burn, not as a trim.
            var at = KspOrbitAdapter.At(back,ut);
            double mu = back.referenceBody.gravParameter;
            var dv = plan != null && plan.plane.Active() ? plan.plane.Capture(plan,at,mu) :
                MoonBrake.Capture(at,mu,parking > 0 ? parking : b.Ap);
            if (plan != null && plan.plane.Active() && plan.plane.strategy != 3 &&
                !plan.plane.OnTarget(ArrivalPlane.Inclination(new StateVector(at.R,at.V+dv))))
                throw Stop(back,MgaLoc.T("Inclinação incompatível após a lua. Use a captura direta."));
            return Updated(n, ut, dv, recovery ? double.PositiveInfinity : 10);
        }
        // Recompute the second impulse from the actual post-burn conic.
        // A moon crossing the radial range alone does not imply an encounter.
        internal static FlightNode Circularize(FlightPlan plan, FlightNode n, Orbit transfer, double start, double replacedUT = double.NaN)
        {
            double r = plan.CircleRadius;
            if (transfer?.referenceBody?.bodyName != n.body || !(transfer.eccentricity < 1 && r > 0))
                throw new InvalidOperationException(MgaLoc.T("Sem elipse de transferência. Confira os encontros."));
            NodeChain.RequireSafe(transfer);
            double mu = transfer.referenceBody.gravParameter;
            var first = KspOrbitAdapter.At(transfer, start);
            double ut = start + Arrival.HalfPeriod(mu,first.R.Norm,r);
            // An arc that ends at the circularization node being replaced is not interrupted by it.
            bool endsAtReplaced = transfer.patchEndTransition == Orbit.PatchTransitionType.MANEUVER &&
                Math.Abs(transfer.EndUT - replacedUT) < 1;
            if (ut <= Planetarium.GetUniversalTime() || (transfer.patchEndTransition != Orbit.PatchTransitionType.FINAL &&
                !endsAtReplaced && ut > transfer.EndUT + .001))
                throw Stop(transfer.nextPatch ?? transfer, MgaLoc.T("Transferência interrompida antes da circularização em"));
            var state = KspOrbitAdapter.At(transfer,ut);
            if (!(Math.Abs(state.R.Norm-r) <= RadiusTolerance(r)))
                throw Stop(transfer, MgaLoc.T("Raio de estacionamento incorreto em"));
            var dv = plan.plane.Active() ? plan.plane.Burn(state,Math.Sqrt(mu/state.R.Norm),true) : Arrival.CircularBurn(state,mu);
            if (plan.Brake != null && plan.plane.Active() &&
                !plan.plane.OnTarget(ArrivalPlane.Inclination(new StateVector(state.R,state.V+dv))))
                throw Stop(transfer,MgaLoc.T("Inclinação incompatível após a lua. Use a captura direta."));
            return Updated(n,ut,dv);
        }
        static double RadiusTolerance(double r) => Math.Max(.1, 1e-9*r);
        internal static string CircleIssue(Orbit final, double r)
        {
            // A safe circle at a different altitude is reported by the arrival
            // readout. A missing or non-circular orbit still fails validation.
            if (final?.referenceBody == null || !(r > 0 && final.eccentricity >= 0 && final.eccentricity <= 1e-8))
                return MgaLoc.T("Órbita de estacionamento fora da tolerância.");
            return NodeChain.UnsafePatch(final);
        }
        internal static double Verify(BrakePlan b, IEnumerable<Orbit> patches, double parking = 0, ArrivalPlane plane = default)
        {
            var back = Return(b, patches);
            if (parking > 0)
            {
                var circle = patches.LastOrDefault(o => o?.referenceBody?.bodyName == b.Planet &&
                    o.patchStartTransition == Orbit.PatchTransitionType.MANEUVER && o.StartUT >= b.PeUT-5);
                string issue = CircleIssue(circle, parking);
                if (issue != null) throw new InvalidOperationException(issue);
                if (plane.Active() && !plane.OnTarget(circle.inclination))
                    throw Stop(circle,MgaLoc.T("Inclinação incompatível após a lua. Use a captura direta."));
                return circle.PeR - parking;
            }
            var final = b.Ballistic ? back : patches.FirstOrDefault(o => o?.referenceBody?.bodyName == b.Planet && o.patchStartTransition == Orbit.PatchTransitionType.MANEUVER && Math.Abs(o.StartUT - b.PeUT) < 5);
            if (final == null)
                throw new InvalidOperationException(MgaLoc.T("Sem trecho de captura no planeta"));
            NodeChain.RequireSafe(final);
            if (plane.Active() && !plane.OnTarget(final.inclination))
                throw Stop(final,MgaLoc.T("Inclinação incompatível após a lua. Use a captura direta."));
            double ap = final.PeR * (1 + final.eccentricity) / (1 - final.eccentricity);
            double da = ap - b.Ap, dp = final.PeR - b.Pe;
            Debug.Log(FormattableString.Invariant($"[MGA_PC] pós-lua {b.Planet} dPe={dp:R} Ap={ap:R} dAp={da:R} ballistic={b.Ballistic}"));
            if (!(final.eccentricity < 1 && Math.Abs(da) < Math.Max(10, 1e-7 * b.Ap)))
                throw Stop(final, MgaLoc.T("Órbita final fora da tolerância em"));
            return dp;
        }
    }
}

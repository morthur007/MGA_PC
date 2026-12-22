// SPDX-License-Identifier: MPL-2.0
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
namespace MGA_PC.KSP
{
    internal sealed partial class NodeChain
    {
        double prefixFloor;
        public double TcmBudget = 10, MinBurnable = .05;
        public bool Busy => source != null && (frames < 5 || ManualEjection.Waiting || chain && next < scheduled.Length);

        public void BeforeClear()
        {
            if (source == null || ship == null || ship != FlightGlobals.ActiveVessel ||
                Aligned == null || Aligned.ut > Planetarium.GetUniversalTime() || ManualEjection.Waiting)
            {
                Stop();
                return;
            }
            // Preserve the itinerary after departure, without retaining deleted handles.
            verified = null;
            rebuildOrbit = null;
            chain = All = false;
            owned.Clear();
            components.Clear();
            count = next = 0;
            frames = 5;
            Status = "Nós removidos. Confirme o ajuste para reconstruir as etapas futuras.";
        }
        // Explicitly requested one-shot update. Preserve the ejection, itinerary, DSM and elapsed events.
        public void Adjust(FlightPlan plan, double minimum, bool nextOnly = false)
        {
            var v = FlightGlobals.ActiveVessel;
            if (!ManualEjection.Armed || ManualEjection.Waiting || v == null || v != ship || plan != source || frames < 5 || chain && next < scheduled.Length)
                throw new InvalidOperationException("Aguarde a cadeia ativa da mesma nave.");
            if (plan == null || plan.boundaries == null || plan.boundaries.Length == 0)
                throw new InvalidOperationException("Plano sem fronteiras.");
            NodeFrame.NeedsCorrection(0, minimum);
            var solver = v.patchedConicSolver;
            if (solver == null || solver.maneuverNodes == null || solver.flightPlan == null || v.orbit == null)
                throw new InvalidOperationException("Solver ou órbita indisponível. Aguarde a nave ativa.");
            double now = Planetarium.GetUniversalTime();
            var entries = new List<(ManeuverNode node, FlightNode step)>();
            string Info(string kind, double ut, double? diff) =>
                $"kind={kind} nodeUT={ut:R} nowUT={now:R} dvDiffMps={(diff.HasValue ? diff.Value.ToString("R", System.Globalization.CultureInfo.InvariantCulture) : "n/a")}";
            // A removed node may hold a recycled UT. Read timestamps only from live nodes
            // or the immutable schedule, never from stale references in owned.
            foreach (var n in solver.maneuverNodes)
            {
                if (n == null)
                    continue;
                int i = owned.FindIndex(item => ReferenceEquals(item, n));
                string kind = i < 0 ? "unknown" : scheduled[i].kind;
                if (n.UT <= now)
                {
                    Debug.Log("[MGA_PC] passado ignorado " + Info(kind, n.UT, null));
                    continue;
                }
                if (i < 0)
                    throw new InvalidOperationException("Nó externo " + Info(kind, n.UT, null));
                double diff = (n.DeltaV - components[i]).magnitude;
                if (!(Math.Abs(n.UT - scheduled[i].ut) <= .001 && diff <= 1e-5))
                    throw new InvalidOperationException("Nó editado " + Info(kind, n.UT, diff));
                entries.Add((n, scheduled[i]));
            }
            foreach (var step in scheduled)
            {
                if (step.ut <= now || entries.Any(e => ReferenceEquals(e.step, step)))
                    continue;
                if (step.kind == "DSM" || step.kind == "Ejection")
                    throw new InvalidOperationException("Impulso futuro necessário ausente " + Info(step.kind, step.ut, null));
                Debug.Log("[MGA_PC] reavaliar nó ausente " + Info(step.kind, step.ut, null));
            }
            var existing = entries.Select(e => e.node).ToArray();
            var saved = existing.Select(n => n.DeltaV).ToArray();
            var added = new List<ManeuverNode>();
            var changed = new List<int>();
            var report = new List<string>();
            double floor = now < Aligned.ut ? Aligned.ut - .001 : double.NegativeInfinity;
            double priorFloor = prefixFloor;
            prefixFloor = floor;
            Orbit At(string name, double ut)
            {
                var patch = solver.flightPlan.LastOrDefault(o => o != null && o.referenceBody != null && o.referenceBody.bodyName == name && o.StartUT < ut && (o.EndUT >= ut || o.patchEndTransition == Orbit.PatchTransitionType.FINAL));
                // KSP can expose only the natural chain when no future nodes remain.
                if (patch == null && !entries.Any(e => e.node.UT < ut))
                {
                    var seen = new HashSet<Orbit>();
                    for (var o = v.orbit; o != null && o.referenceBody != null && seen.Add(o); o = o.nextPatch)
                    {
                        bool final = o.patchEndTransition == Orbit.PatchTransitionType.FINAL;
                        if (o.referenceBody.bodyName == name && o.StartUT < ut && (o.EndUT >= ut || final))
                            return o;
                        if (final)
                            break;
                    }
                }
                return patch;
            }
            void Set(string kind, double ut, Orbit patch, Vec3d burn, Vec3d nominal)
            {
                if (kind == "TCM" && !CourseCorrection.Allowed(Planetarium.GetUniversalTime(), ut,
                    plan.boundaries.First(b => b.side == "entry" && b.ut > ut).ut))
                    throw new InvalidOperationException("Janela TCM expirada");
                var step = new FlightNode { kind = kind, body = patch.referenceBody.bodyName, ut = ut, burn = FlightPlan.V(burn) };
                double delta = (burn - nominal).Norm;
                string expired = ReviewPolicy.Excess(plan, now, kind, delta);
                if (expired != null) throw new InvalidOperationException(expired);
                if (!(delta <= (kind == "TCM" ? TcmBudget : 10) && burn.Norm > 0))
                    throw new InvalidOperationException($"{kind}: ajuste fora da faixa (Δ={delta:F4} m/s)");
                int idx = entries.FindIndex(e => e.step.kind == kind && Math.Abs(e.node.UT - ut) < .001);
                var before = Prefix(ut);
                ManeuverNode node;
                if (idx >= 0)
                {
                    node = entries[idx].node;
                    changed.Add(Array.IndexOf(existing, node));
                    node.DeltaV = ManeuverNodeAdapter.Components(KspOrbitAdapter.At(patch, ut), burn);
                    solver.UpdateFlightPlan();
                    entries[idx] = (node, step);
                }
                else
                {
                    node = ManeuverNodeAdapter.Add(ship, ut, burn, patch);
                    added.Add(node);
                    entries.Add((node, step));
                }
                var after = Prefix(ut);
                if ((before.Length > 0 || idx >= 0) && (after.Length != before.Length || before.Where((s, i) => !s.Matches(after[i], out _)).Any()))
                    throw new InvalidOperationException("Ajuste alterou trecho anterior a " + kind);
                if (node.patch == null || node.nextPatch == null || node.patch.referenceBody.bodyName != step.body ||
                    !((KspOrbitAdapter.FromWorld(node.GetBurnVector(node.patch)) - burn).Norm <= 1e-4))
                    throw new InvalidOperationException("Leitura incompatível para " + kind);
                report.Add($"{kind} {step.body} UT={ut:F3} Δajuste={delta:G5} m/s");
            }
            try
            {
                solver.UpdateFlightPlan();
                foreach (var entry in plan.boundaries.Where(b => b.side == "entry"))
                {
                    int leg = entry.leg;
                    var exit = plan.boundaries.Single(b => b.leg == leg && b.side == "exit");
                    double encounterUT = plan.departure.epochs[leg];
                    if (encounterUT <= now + 30)
                        continue;
                    string primary = plan.departure.parent;
                    report.Add("Próximo encontro " + entry.body);
                    double begin = exit.ut;
                    var prior = entries.FirstOrDefault(e => e.step.kind == "TCM" && e.node.UT > exit.ut && e.node.UT < entry.ut);
                    var dsm = plan.nodes.LastOrDefault(n => n.kind == "DSM" && n.ut > exit.ut && n.ut < entry.ut);
                    if (dsm != null)
                        begin = Math.Max(begin, dsm.ut + 1);
                    var target = FlightGlobals.Bodies.FirstOrDefault(b => b != null && b.bodyName == entry.body);
                    if (target == null)
                        throw new InvalidOperationException("Corpo indisponível " + entry.body);
                    var liveEntry = solver.flightPlan.FirstOrDefault(o => o != null && o.referenceBody != null && o.referenceBody.bodyName == entry.body &&
                        o.StartUT > exit.ut && o.StartUT < encounterUT && o.patchStartTransition != Orbit.PatchTransitionType.MANEUVER);
                    double deadline = Math.Min(entry.ut, liveEntry?.StartUT ?? entry.ut);
                    Vec3d? Evaluate(double t)
                    {
                        var coast = At(primary, t);
                        if (coast == null)
                            return null;
                        return LiveTarget.AimEncounter(KspOrbitAdapter.At(coast, t), coast.referenceBody.gravParameter, t, entry, target.gravParameter, encounterUT);
                    }
                    if (CourseCorrection.Select(now, begin, deadline, TcmBudget, Math.Max(minimum, MinBurnable), Evaluate,
                        out var tc, out var correction, out var reason, prior.node?.UT))
                    {
                        var coast = At(primary, tc);
                        var old = prior.node == null ? default : KspOrbitAdapter.FromWorld(prior.node.GetBurnVector(coast));
                        if (NodeFrame.NeedsCorrection((correction - old).Norm, minimum))
                        {
                            if (!CourseCorrection.Allowed(Planetarium.GetUniversalTime(), tc, deadline))
                                throw new InvalidOperationException("Janela TCM expirada");
                            Set("TCM", tc, coast, correction, old);
                        }
                    }
                    else
                        report.Add(reason);
                    // Keep the ordinary interplanetary TCM. The planet's original
                    // unassisted periapsis is no longer the capture burn epoch.
                    var brake = plan.Brake;
                    if (brake != null && leg == plan.encounters.Length)
                    {
                        if (brake.AimUT > now + 30)
                        {
                            var aimNode = plan.nodes.Single(n => n.kind == "MoonAim");
                            var parentPatch = At(brake.Planet, brake.AimUT);
                            if (parentPatch == null)
                                throw new InvalidOperationException("Sem trecho para mira lunar");
                            LunarFlight.Corridor(solver.flightPlan, brake, parentPatch.StartUT, brake.AimUT, false);
                            var satellite = FlightGlobals.Bodies.Single(b => b.bodyName == brake.Moon);
                            var adjusted = LunarFlight.Aim(brake, parentPatch, KspBodySnapshot.Capture(satellite, brake.AimUT), aimNode);
                            Set("MoonAim", adjusted.ut, parentPatch, EjectionPlan.Read(adjusted.burn), EjectionPlan.Read(aimNode.burn));
                            entries.Single(e => e.step.kind == "MoonAim").step.closedLoopCorrectionDv = adjusted.closedLoopCorrectionDv;
                        }
                        if (plan.nodes.Any(n => n.kind == "Capture") && brake.PeUT > now + 30)
                        {
                            var original = plan.nodes.Single(n => n.kind == "Capture");
                            var returned = LunarFlight.Return(brake, solver.flightPlan);
                            var corrected = LunarFlight.Capture(brake, returned, original, plan.CircleRadius);
                            var oldCapture = entries.FirstOrDefault(e => e.step.kind == "Capture");
                            if (oldCapture.node != null && Math.Abs(oldCapture.node.UT - corrected.ut) >= .001)
                                throw new InvalidOperationException("Captura mudou de horário. Remova o nó de captura e recalcule.");
                            Set("Capture", corrected.ut, returned, EjectionPlan.Read(corrected.burn), EjectionPlan.Read(original.burn));
                            entries.Single(e => e.step.kind == "Capture").step.closedLoopCorrectionDv = corrected.closedLoopCorrectionDv;
                        }
                        if (plan.CircleRadius <= 0) LunarFlight.Verify(brake, solver.flightPlan);
                        break;
                    }
                    var nominal = plan.nodes.SingleOrDefault(n => (n.kind == "Capture" || n.kind == "Flyby") && Math.Abs(n.ut - encounterUT) < .001);
                    if (nominal == null)
                    {
                        if (nextOnly)
                            break;
                        continue;
                    }
                    // The chain may have moved capture to the measured Pe. Reuse that
                    // tracked UT so Set updates the existing node instead of adding a duplicate.
                    if (nominal.kind == "Capture")
                    {
                        var tracked = entries.SingleOrDefault(e => e.step.kind == "Capture" && e.step.body == entry.body);
                        if (tracked.node != null)
                            encounterUT = tracked.node.UT;
                    }
                    var approach = At(entry.body, encounterUT);
                    if (approach == null)
                    {
                        report.Add("Sem patch para " + entry.body);
                        break;
                    }
                    var state = KspOrbitAdapter.At(approach, encounterUT);
                    var body = approach.referenceBody;
                    if (approach.PeR < body.Radius + (body.atmosphere ? body.atmosphereDepth : 0))
                        throw new InvalidOperationException("Aproximação insegura em " + entry.body);
                    var outbound = plan.boundaries.SingleOrDefault(b => b.leg == leg + 1 && b.side == "exit");
                    var impulse = nominal.kind == "Capture" && plan.CircleRadius > 0 ?
                        Search.MoonBrake.Capture(state, body.gravParameter, plan.CircleRadius) :
                        LiveTarget.EncounterBurn(state, body.gravParameter, entry, outbound, nominal);
                    if (nextOnly && nominal.kind == "Flyby" && outbound != null)
                    {
                        var moonPatch = solver.flightPlan.FirstOrDefault(o => o != null && o.referenceBody != null &&
                            o.referenceBody.referenceBody == body && o.referenceBody != body && o.StartUT > encounterUT && o.StartUT < outbound.ut);
                        if (moonPatch != null)
                        {
                            var destination = plan.boundaries.Single(b => b.side == "entry" && b.leg == leg + 1);
                            if (plan.nodes.Any(n => n.kind == "DSM" && n.ut > encounterUT && n.ut < destination.ut))
                                throw new InvalidOperationException("Trecho secundário com DSM requer replanejamento");
                            var nextBody = FlightGlobals.Bodies.Single(b => b.bodyName == destination.body);
                            impulse = CourseCorrection.Assist(state, encounterUT, EjectionPlan.Read(nominal.burn),
                                KspBodySnapshot.Capture(body, encounterUT), KspBodySnapshot.Capture(moonPatch.referenceBody, encounterUT),
                                moonPatch.StartUT, moonPatch.EndUT, outbound.ut, destination, nextBody.gravParameter, plan.departure.epochs[leg + 1]);
                            report.Add("SOI secundária " + moonPatch.referenceBody.bodyName);
                        }
                    }
                    Set(nominal.kind, encounterUT, approach, impulse, EjectionPlan.Read(nominal.burn));
                    if (nextOnly)
                        break;
                }
                var circle = plan.nodes.FirstOrDefault(n => n.kind == "Circularize");
                if (circle != null && !nextOnly && circle.ut > now + 30)
                {
                    var first = entries.FirstOrDefault(e => e.step.kind == "Capture").node;
                    double t = first?.UT ?? plan.Brake?.PeUT ?? plan.departure.epochs.Last();
                    var arc = first?.nextPatch ?? At(circle.body, circle.ut);
                    var corrected = LunarFlight.Circularize(plan, circle, arc, t);
                    var old = entries.FirstOrDefault(e => e.step.kind == circle.kind).node;
                    if (old != null && Math.Abs(old.UT - corrected.ut) >= .001)
                        throw new InvalidOperationException(MgaLoc.T("Circularização mudou de horário. Remova o nó e recalcule."));
                    Set(circle.kind, corrected.ut, arc, EjectionPlan.Read(corrected.burn), EjectionPlan.Read(circle.burn));
                    var issue = LunarFlight.CircleIssue(entries.Single(e => e.step.kind == circle.kind).node.nextPatch,plan.CircleRadius);
                    if (issue != null) throw new InvalidOperationException(issue);
                }
            }
            catch
            {
                for (int j = added.Count - 1; j >= 0; j--)
                    added[j].RemoveSelf();
                foreach (int i in changed)
                    existing[i].DeltaV = saved[i];
                solver.UpdateFlightPlan();
                prefixFloor = priorFloor;
                throw;
            }
            var ordered = entries.OrderBy(e => e.node.UT).ToArray();
            owned.Clear();
            components.Clear();
            foreach (var item in ordered)
            {
                owned.Add(item.node);
                components.Add(item.node.DeltaV);
            }
            verified = null;
            Drifted = false;
            RecordRebuild();
            scheduled = ordered.Select(e => e.step).ToArray();
            next = count = owned.Count;
            chain = false;
            blocked = false;
            frames = 0;
            Threshold = minimum;
            CorrectionRequested = true;
            Status = report.Count == 0 ? "Sem ajuste futuro" : string.Join(" | ", report);
            Debug.Log("[MGA_PC] ajuste " + Status);
        }
    }
}

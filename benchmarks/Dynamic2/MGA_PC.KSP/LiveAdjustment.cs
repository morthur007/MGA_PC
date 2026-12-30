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
        public bool Busy => Probing || source != null && (frames < 5 || ManualEjection.Waiting || chain && next < scheduled.Length);

        public void BeforeClear()
        {
            if (source == null || ship == null || ship != FlightGlobals.ActiveVessel ||
                Aligned == null || Aligned.ut > Planetarium.GetUniversalTime() || ManualEjection.Waiting)
            {
                Stop();
                return;
            }
            ClearProbes();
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
            AlignFrame(plan);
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
            foreach (var n in solver.maneuverNodes.Where(item=>!IsProbe(item)))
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
                if (!(delta <= (kind == "TCM" ? TcmBudget : 10) && (burn.Norm > 0 || kind == "Flyby" && burn.Norm == 0)))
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
                    var liveEntry = Current(solver.flightPlan).FirstOrDefault(o => o != null && o.referenceBody != null && o.referenceBody.bodyName == entry.body &&
                        o.StartUT > exit.ut && o.StartUT < encounterUT && o.patchStartTransition != Orbit.PatchTransitionType.MANEUVER);
                    double deadline = Math.Min(entry.ut, liveEntry?.StartUT ?? entry.ut);
                    Vec3d? Evaluate(double t)
                    {
                        var coast = At(primary, t);
                        if (coast == null)
                            return null;
                        var at = KspOrbitAdapter.At(coast, t);
                        return plan.IsReturn(leg)
                            ? LiveTarget.AimReturn(at, coast.referenceBody.gravParameter, t, entry, target.gravParameter, plan.encounters[leg-1].pe,plan)
                            : plan.plane.Aim(plan, at, coast.referenceBody.gravParameter, t, entry, target.gravParameter, encounterUT);
                    }
                    double safety = Search.PeriapsisSafety.ComputeSafePeriapsisRadius(KspBodySnapshot.Capture(target,now));
                    bool optional = TcmCheck.OptionalTrim("TCM",leg==plan.encounters.Length,prior.node!=null,liveEntry?.PeR,safety);
                    bool aligned = optional && MatchesPlane(plan,leg,liveEntry) &&
                        TcmCheck.IsOnTarget(liveEntry.PeR,plan.encounters[leg-1].pe,safety,target.Radius,out _,true);
                    if (aligned) report.Add(MgaLoc.T("No alvo — nenhuma correção necessária."));
                    else if (CourseCorrection.Select(now, begin, deadline, TcmBudget, optional ? 0 : Math.Max(minimum,MinBurnable), Evaluate,
                        out var tc, out var correction, out var reason, prior.node?.UT))
                    {
                        var coast = At(primary, tc);
                        var old = prior.node == null ? default : KspOrbitAdapter.FromWorld(prior.node.GetBurnVector(coast));
                        if (optional && (TcmCheck.SkipTrim(true,correction.Norm) || correction.Norm < MinBurnable))
                            report.Add(MgaLoc.T("Ajuste de chegada abaixo do mínimo. Confira a órbita."));
                        else if (NodeFrame.NeedsCorrection((correction - old).Norm, minimum))
                        {
                            if (!CourseCorrection.Allowed(Planetarium.GetUniversalTime(), tc, deadline))
                                throw new InvalidOperationException("Janela TCM expirada");
                            Set("TCM", tc, coast, correction, old);
                        }
                    }
                    else
                        report.Add(reason);
                    if (plan.resonantPair > 0)
                    {
                        solver.UpdateFlightPlan();
                        string warning = CheckReturns(plan,solver.flightPlan,leg,out _,leg);
                        if (warning != null) throw new InvalidOperationException(warning);
                    }
                    // Keep the ordinary interplanetary TCM. The planet's original
                    // unassisted periapsis is no longer the capture burn epoch.
                    var brake = plan.Brake;
                    if (brake != null && leg == plan.encounters.Length)
                    {
                        if (brake.AimUT > now + 30)
                        {
                            var aimNode = plan.nodes.Single(n => n.kind == "MoonAim");
                            // Never the patch after a live MoonAim: it already holds the burn.
                            var held = entries.FirstOrDefault(e => e.step.kind == "MoonAim").node;
                            var parentPatch = held?.patch?.referenceBody?.bodyName == brake.Planet ? held.patch : At(brake.Planet, brake.AimUT);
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
                            var corrected = LunarFlight.Capture(brake, returned, original, plan.CircleRadius, plan: plan);
                            var oldCapture = entries.FirstOrDefault(e => e.step.kind == "Capture");
                            if (oldCapture.node != null && Math.Abs(oldCapture.node.UT - corrected.ut) >= .001)
                                throw new InvalidOperationException("Captura mudou de horário. Remova o nó de captura e recalcule.");
                            Set("Capture", corrected.ut, returned, EjectionPlan.Read(corrected.burn), EjectionPlan.Read(original.burn));
                            entries.Single(e => e.step.kind == "Capture").step.closedLoopCorrectionDv = corrected.closedLoopCorrectionDv;
                        }
                        if (plan.CircleRadius <= 0) LunarFlight.Verify(brake, solver.flightPlan, plane: plan.plane);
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
                    var fit = NextEncounterBurn(plan, solver.flightPlan, leg, approach, encounterUT, nominal);
                    if (fit.HasValue)
                    {
                        LogFit(leg, entry.body, encounterUT, fit.Value);
                        if (!fit.Value.Converged)
                            throw new InvalidOperationException("Flyby sem convergência até o próximo encontro: " + entry.body);
                    }
                    var impulse = fit.HasValue ? fit.Value.Burn : nominal.kind == "Capture" && plan.plane.Active()
                            ? plan.plane.Capture(plan,state,body.gravParameter) : nominal.kind == "Capture" && plan.CircleRadius > 0 ?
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
                                moonPatch.StartUT, moonPatch.EndUT, outbound.ut, destination, nextBody.gravParameter, plan.departure.epochs[leg + 1],plan);
                            report.Add("SOI secundária " + moonPatch.referenceBody.bodyName);
                        }
                    }
                    Set(nominal.kind, encounterUT, approach, impulse, EjectionPlan.Read(nominal.burn));
                    if (plan.resonantPair > 0 && fit.HasValue)
                    {
                        solver.UpdateFlightPlan();
                        var warning = CheckReturns(plan, solver.flightPlan, leg + 1, out var seen, leg + 1);
                        if (warning != null) throw new InvalidOperationException(warning);
                        CheckAccuracy(plan, leg + 1, seen);
                    }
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

        // Angle (rad, about the pole) from the plan's stored axes to the live ones.
        // Throws when no such turn explains the live bodies: nothing may be written then.
        static double MeasureFrame(FlightPlan plan)
        {
            if (plan?.boundaries == null) return 0;
            double now = Planetarium.GetUniversalTime(), angle = 0;
            bool measured = false;
            foreach (var b in plan.boundaries)
            {
                if (b?.primaryR == null || b.localR == null) continue;
                var body = FlightGlobals.Bodies.FirstOrDefault(x => x != null && x.bodyName == b.body);
                if (body == null) continue;
                var snap = KspBodySnapshot.Capture(body, now);
                var live = snap.At(b.ut - snap.ReferenceUT).R;
                var saved = EjectionPlan.Read(b.primaryR) - EjectionPlan.Read(b.localR);
                if (!measured)
                {
                    angle = FrameAlignment.Angle(saved, live);
                    measured = true;
                }
                if (!FrameAlignment.Explains(saved, live, angle))
                    throw new InvalidOperationException(FormattableString.Invariant(
                        $"Frame mismatch at {b.side} leg={b.leg} body={b.body} drM={(live - FrameAlignment.Turn(saved, angle)).Norm:F0}; nodes left unchanged. Replan from the current orbit."));
            }
            return Math.Abs(angle) > FrameAlignment.Still ? angle : 0;
        }

        // Turn the plan, and the chain state built from it, into the live axes.
        internal void AlignFrame(FlightPlan plan)
        {
            double angle = MeasureFrame(plan);
            if (angle == 0) return;
            var departure = plan.departure;
            FrameAlignment.TurnInPlace(plan, angle);
            if (source == plan)
            {
                Aligned = ReferenceEquals(Aligned, departure) ? plan.departure : FrameAlignment.Turn(Aligned, angle);
                if (scheduled != null)
                    scheduled = scheduled.Select(s => FrameAlignment.Turn(s, angle)).ToArray();
            }
            Debug.Log(FormattableString.Invariant($"[MGA_PC] frame_align angleDeg={angle * 180 / Math.PI:F4}"));
        }

        // A saved session holds the plan, the refitted departure and the steps in the same axes.
        internal void AlignMemory(FlightMemory memory)
        {
            double angle = MeasureFrame(memory?.tracked);
            if (angle == 0) return;
            var departure = memory.tracked.departure;
            FrameAlignment.TurnInPlace(memory.tracked, angle);
            // An unset aligned departure deserializes as an empty object, not null.
            if (memory.aligned != null)
                memory.aligned = ReferenceEquals(memory.aligned, departure) || memory.aligned.position == null
                    ? memory.tracked.departure : FrameAlignment.Turn(memory.aligned, angle);
            if (memory.steps != null)
                memory.steps = memory.steps.Select(s => s?.step == null ? s :
                    new SavedStep { step = FrameAlignment.Turn(s.step, angle), signature = s.signature, status = s.status }).ToArray();
            Debug.Log(FormattableString.Invariant($"[MGA_PC] frame_align restored angleDeg={angle * 180 / Math.PI:F4}"));
        }

        // KSP can list the unmodified parking orbit as INITIAL -> FINAL
        // before the first maneuver root. Only bridge that specific boundary.
        internal static IEnumerable<Orbit> Current(IEnumerable<Orbit> patches)
        {
            bool first = true;
            Orbit parking = null;
            foreach (var o in patches)
            {
                if (o == null) continue;
                if (parking != null && (o.patchStartTransition != Orbit.PatchTransitionType.MANEUVER ||
                    o.referenceBody != parking.referenceBody || o.StartUT < parking.StartUT)) yield break;
                yield return o;
                parking = null;
                if (o.patchEndTransition == Orbit.PatchTransitionType.FINAL)
                {
                    if (!first || o.patchStartTransition != Orbit.PatchTransitionType.INITIAL) yield break;
                    parking = o;
                }
                first = false;
            }
        }

        // Flyby impulse that reaches the next planned encounter. Null when the leg
        // has a DSM, which owns the retargeting, or there is no following encounter.
        static FlybyFit? NextEncounterBurn(FlightPlan plan, IEnumerable<Orbit> patches, int leg, Orbit approach,
            double burnUT, FlightNode nominal)
        {
            var outbound = plan.boundaries.SingleOrDefault(b => b.leg == leg + 1 && b.side == "exit");
            var next = plan.boundaries.SingleOrDefault(b => b.leg == leg + 1 && b.side == "entry");
            if (nominal.kind != "Flyby" || outbound == null || next?.primaryR == null ||
                plan.nodes.Any(n => n.kind == "DSM" && n.ut > burnUT && n.ut < next.ut))
                return null;
            var body = approach.referenceBody;
            var moon = patches.FirstOrDefault(o => o != null && o.referenceBody != null && o.referenceBody.referenceBody == body &&
                o.referenceBody != body && o.StartUT > burnUT && o.StartUT < outbound.ut);
            var target = FlightGlobals.Bodies.First(b => b.bodyName == next.body);
            return FlybyRefit.Solve(KspOrbitAdapter.At(approach, burnUT), burnUT, EjectionPlan.Read(nominal.burn),
                KspBodySnapshot.Capture(body, burnUT), moon == null ? null : KspBodySnapshot.Capture(moon.referenceBody, burnUT),
                moon?.StartUT ?? 0, moon?.EndUT ?? 0, outbound.ut, next, target.gravParameter, plan.departure.epochs[leg + 1],plan);
        }

        static void LogFit(int leg, string body, double burnUT, FlybyFit fit) =>
            Debug.Log(FormattableString.Invariant($"[MGA_PC] flyby_refit leg={leg} body={body} UT={burnUT:F2} converged={fit.Converged} iters={fit.Iterations} residualMps={fit.ResidualMps:G4} reqDv={fit.Burn.Norm:F4} nextDtS={fit.NextDtS:F3} nextDrM={fit.NextDrM:F1} nextDPeM={fit.NextDPeM:F1}"));

        // Resilient post-burn / post-load reconciliation.
        // Unlike strict Adjust(), this accepts MechJeb2-edited, residual, or deleted nodes,
        // uses the detected FlightStage to skip already-flown legs, commits a valid TCM even if
        // a later encounter exceeds budget, and replaces moved Capture/Circularize node UTs cleanly.
        internal sealed class ReconcileResult
        {
            public bool TcmApplied;
            public bool OnTarget;
            public double TcmDv;
            public double TcmUT;
            public double Sensitivity;
            public int NodesUpdated;
            public int NodesRemoved;
            public string Warning = "";
            public string Summary = "";
        }

        internal ReconcileResult Reconcile(FlightPlan plan, StageReport stage, double minimum, double tcmBudget,
            bool rebuildRemaining, int patchLimit)
        {
            var v = FlightGlobals.ActiveVessel;
            if (!ManualEjection.Armed || ManualEjection.Waiting || v == null || v.patchedConicSolver == null || v.orbit == null)
                throw new InvalidOperationException("Solver ou órbita indisponível. Aguarde a nave ativa.");
            if (plan == null || plan.boundaries == null || plan.boundaries.Length == 0 || plan.departure?.epochs == null)
                throw new InvalidOperationException("Plano sem fronteiras.");

            if (source != plan || ship != v)
            {
                source = plan;
                ship = v;
                Aligned = plan.departure;
            }
            // Before any node is touched: a mismatch throws here.
            AlignFrame(plan);

            var solver = v.patchedConicSolver;
            double now = Planetarium.GetUniversalTime();
            double downBudget = Math.Max(10.0, tcmBudget);
            var result = new ReconcileResult();
            var report = new List<string>();
            var entries = new List<(ManeuverNode node, FlightNode step)>();

            // Audit live nodes tolerantly: ignore past/residual nodes (e.g., MechJeb2 leftovers),
            // and keep track of unmatched nodes so we can cleanly replace stale future nodes.
            var staleToRemove = new List<ManeuverNode>();
            foreach (var n in solver.maneuverNodes.Where(item=>!IsProbe(item)).ToArray())
            {
                if (n == null) continue;
                int idx = owned.FindIndex(item => ReferenceEquals(item, n));
                if (n.UT <= now)
                {
                    Debug.Log(FormattableString.Invariant($"[MGA_PC] reconcile residual_node_ignored UT={n.UT:F2} now={now:F2} dv={n.DeltaV.magnitude:G5}"));
                    // KSP keeps a past node in the patched conics, which traps later nodes in
                    // ghost patches. Keep it only while the engine may still be flying it.
                    if (rebuildRemaining && !(v.ctrlState.mainThrottle > 0))
                    {
                        staleToRemove.Add(n);
                        report.Add(FormattableString.Invariant($"removed past node UT={n.UT:F0} dv={n.DeltaV.magnitude:G5} m/s"));
                    }
                    continue;
                }
                FlightNode matched = idx >= 0 && scheduled != null && idx < scheduled.Length ? scheduled[idx] : null;
                if (matched == null)
                {
                    // Try matching by UT against planned future nodes after load/MechJeb2 edit.
                    matched = plan.nodes.FirstOrDefault(p => p != null && p.ut > now && Math.Abs(p.ut - n.UT) <= 1.0);
                }
                if (matched != null)
                {
                    double dvDiff = idx >= 0 && idx < components.Count ? (n.DeltaV - components[idx]).magnitude : double.NaN;
                    if (MathCompat.IsFinite(dvDiff) && dvDiff > 1e-5)
                        Debug.Log(FormattableString.Invariant($"[MGA_PC] reconcile node_edited_adopted kind={matched.kind} body={matched.body} UT={n.UT:F2} dvDiff={dvDiff:G5}"));
                    entries.Add((n, matched));
                }
                else
                {
                    Debug.Log(FormattableString.Invariant($"[MGA_PC] reconcile external_or_stale_node UT={n.UT:F2} dv={n.DeltaV.magnitude:G5} remove={rebuildRemaining}"));
                    if (rebuildRemaining && n.DeltaV.magnitude>0)
                        staleToRemove.Add(n);
                }
            }

            if (rebuildRemaining && staleToRemove.Count > 0)
            {
                foreach (var old in staleToRemove)
                {
                    if (solver.maneuverNodes.Contains(old))
                    {
                        old.RemoveSelf();
                        result.NodesRemoved++;
                    }
                }
            }

            double priorFloor = prefixFloor;
            prefixFloor = double.NegativeInfinity;
            Orbit At(string name, double ut, bool strictlyBefore = false)
            {
                var patch = Current(solver.flightPlan).LastOrDefault(o => o.referenceBody != null && o.referenceBody.bodyName == name &&
                    (strictlyBefore ? o.StartUT < ut : o.StartUT <= ut) &&
                    (o.EndUT >= ut || o.patchEndTransition == Orbit.PatchTransitionType.FINAL));
                if (patch == null)
                {
                    var seen = new HashSet<Orbit>();
                    for (var o = v.orbit; o != null && o.referenceBody != null && seen.Add(o); o = o.nextPatch)
                    {
                        bool final = o.patchEndTransition == Orbit.PatchTransitionType.FINAL;
                        if (o.referenceBody.bodyName == name && (strictlyBefore ? o.StartUT < ut : o.StartUT <= ut) && (o.EndUT >= ut || final))
                            return o;
                        if (final)
                            break;
                    }
                }
                return patch;
            }

            // Helper: identify whether a maneuver node is a TCM (rather than Ejection/DSM/Flyby/Capture/MoonAim/Circularize)
            // inside [exitUT, entryUT). Used to replace/remove existing TCMs so they never stack.
            bool IsLegTcm((ManeuverNode node, FlightNode step) item, double legExit, double legEntry)
            {
                if (item.node == null) return false;
                if (item.step != null && item.step.kind == "TCM")
                    return item.node.UT >= legExit - 1.0 && item.node.UT <= legEntry + 1.0;
                if (item.node.UT > legExit + 1.0 && item.node.UT < legEntry - 1.0)
                {
                    bool matchesNominal = plan.nodes.Any(p => p != null && p.kind != "TCM" && Math.Abs(p.ut - item.node.UT) <= 5.0);
                    return !matchesNominal;
                }
                return false;
            }

            void RemoveLegTcms(double legExit, double legEntry)
            {
                for (int i = entries.Count - 1; i >= 0; i--)
                {
                    if (!IsLegTcm(entries[i], legExit, legEntry)) continue;
                    var oldNode = entries[i].node;
                    if (oldNode != null && solver.maneuverNodes.Contains(oldNode))
                    {
                        oldNode.RemoveSelf();
                        result.NodesRemoved++;
                        Debug.Log(FormattableString.Invariant($"[MGA_PC] reconcile removed_leg_tcm UT={oldNode.UT:F2} dv={oldNode.DeltaV.magnitude:G5}"));
                    }
                    entries.RemoveAt(i);
                }
                // Also sweep any orphaned TCM node still in solver.maneuverNodes for this leg.
                foreach (var n in solver.maneuverNodes.Where(item=>!IsProbe(item)).ToArray())
                {
                    if (n == null || n.UT <= now) continue;
                    if (n.DeltaV.magnitude>0 && n.UT > legExit + 1.0 && n.UT < legEntry - 1.0 &&
                        !plan.nodes.Any(p => p != null && p.kind != "TCM" && Math.Abs(p.ut - n.UT) <= 5.0))
                    {
                        n.RemoveSelf();
                        result.NodesRemoved++;
                        Debug.Log(FormattableString.Invariant($"[MGA_PC] reconcile swept_leg_tcm UT={n.UT:F2} dv={n.DeltaV.magnitude:G5}"));
                    }
                }
                solver.UpdateFlightPlan();
            }

            var refit = new HashSet<ManeuverNode>();
            bool incomplete = false;

            ManeuverNode Upsert(string kind, double ut, Orbit patch, Vec3d burn, Vec3d nominal, double allowedDelta, out bool changedNode, bool allowCheaperOrSimilarMag = false, ManeuverNode held = null)
            {
                changedNode = false;
                double delta = (burn - nominal).Norm;
                double netMagDelta = burn.Norm - nominal.Norm;
                if (!((burn.Norm > 0 || kind=="Flyby") && MathCompat.IsFinite(burn.Norm)))
                    throw new InvalidOperationException($"{kind}: burn inválido");
                // Capture/Circularize are terminal: nothing downstream depends on them, and leaving
                // them stale is worse than a larger correction.
                double budget = allowedDelta;
                if (kind == "Capture" || kind == "Circularize")
                    allowedDelta = Math.Max(2.0 * budget, 0.25 * nominal.Norm);
                bool withinVector = delta <= allowedDelta;
                bool withinNet = allowCheaperOrSimilarMag && netMagDelta <= allowedDelta && burn.Norm <= Math.Max(30.0, nominal.Norm + allowedDelta);
                if (!withinVector && !withinNet)
                    throw new InvalidOperationException(FormattableString.Invariant($"{kind}: ajuste fora da faixa (Δ={delta:F4} m/s, req={burn.Norm:F4}, nom={nominal.Norm:F4}, limite={allowedDelta:F2} m/s)"));
                var step = new FlightNode { kind = kind, body = patch.referenceBody.bodyName, ut = ut, burn = FlightPlan.V(burn), closedLoopCorrectionDv = delta };
                int idx = held != null
                    ? entries.FindIndex(e => ReferenceEquals(e.node, held))
                    : entries.FindIndex(e => e.step.kind == kind && e.step.body == step.body && Math.Abs(e.node.UT - ut) < 1.0);
                if (idx < 0 && (kind == "Capture" || kind == "Circularize"))
                {
                    // Replace stale Capture/Circularize node cleanly if periapsis/apoapsis UT shifted.
                    int oldIdx = entries.FindIndex(e => e.step.kind == kind && e.step.body == step.body);
                    if (oldIdx >= 0)
                    {
                        var oldNode = entries[oldIdx].node;
                        if (oldNode != null && solver.maneuverNodes.Contains(oldNode))
                        {
                            oldNode.RemoveSelf();
                            result.NodesRemoved++;
                        }
                        entries.RemoveAt(oldIdx);
                        Debug.Log(FormattableString.Invariant($"[MGA_PC] reconcile replaced_moved_node kind={kind} body={step.body} newUT={ut:F2}"));
                    }
                }
                ManeuverNode node;
                if (idx >= 0)
                {
                    node = entries[idx].node;
                    var comp = ManeuverNodeAdapter.Components(KspOrbitAdapter.At(patch, ut), burn);
                    if (Math.Abs(node.UT - ut) > .001)
                        node.OnGizmoUpdated(comp, ut);
                    else
                        node.DeltaV = comp;
                    solver.UpdateFlightPlan();
                    entries[idx] = (node, step);
                    changedNode = true;
                }
                else
                {
                    node = ManeuverNodeAdapter.Add(ship, ut, burn, patch);
                    entries.Add((node, step));
                    changedNode = true;
                }
                if (node.patch == null || node.nextPatch == null || node.patch.referenceBody.bodyName != step.body)
                    throw new InvalidOperationException("Patch ausente após inserir " + kind + " em " + step.body);
                var actualBurn = KspOrbitAdapter.FromWorld(node.GetBurnVector(node.patch));
                double readErr = (actualBurn - burn).Norm;
                // On-rails requires tight readback (1 mm/s); unpacked hyperbolic drift between Add and
                // UpdateFlightPlan can jitter by ~0.01–0.02 m/s without a real frame mismatch.
                double readTol = v.packed ? 1e-3 : 0.05;
                if (!(readErr <= readTol))
                {
                    int patchIdx = solver.flightPlan.IndexOf(node.patch);
                    throw new InvalidOperationException(FormattableString.Invariant(
                        $"Leitura incompatível para {kind} err={readErr:G5} tol={readTol:G3} packed={v.packed} body={step.body} UT={ut:F2} patchStart={node.patch.StartUT:F2} patchIdx={patchIdx} exp=[{burn.X:F4},{burn.Y:F4},{burn.Z:F4}] act=[{actualBurn.X:F4},{actualBurn.Y:F4},{actualBurn.Z:F4}]"));
                }
                if (readErr > 1e-3)
                {
                    Debug.LogWarning(FormattableString.Invariant(
                        $"[MGA_PC] reconcile readback_unpacked_drift kind={kind} body={step.body} err={readErr:G5} tol={readTol:G3} UT={ut:F2} patchStart={node.patch.StartUT:F2}"));
                }
                result.NodesUpdated++;
                refit.Add(node);
                report.Add(FormattableString.Invariant($"{kind} {step.body} UT={ut:F1} Δ={delta:G5} m/s"));
                if (delta > budget && allowedDelta > budget)
                {
                    string above = FormattableString.Invariant($"{kind} Δ={delta:F2} m/s above budget {budget:F2}; check fuel");
                    report.Add(above);
                    Debug.LogWarning("[MGA_PC] reconcile " + above);
                }
                Debug.Log(FormattableString.Invariant($"[MGA_PC] reconcile set kind={kind} body={step.body} UT={ut:F2} dv={burn.Norm:G6} delta={delta:G5} err={readErr:G5} packed={v.packed}"));
                return node;
            }

            try
            {
                solver.UpdateFlightPlan();
                int startLeg = Math.Max(1, stage != null ? stage.LegIndex : 1);
                if (stage != null && stage.Stage == FlightStage.FlybySoi && stage.Phase != "inbound")
                    startLeg = Math.Min(plan.encounters.Length, stage.LegIndex + 1);

                var entriesBoundary = plan.boundaries.Where(b => b.side == "entry").OrderBy(b => b.leg).ToArray();
                if (patchLimit > 0 && entriesBoundary.Count(b => b.leg >= startLeg) + (plan.nodes.Any(n => n.kind == "Circularize") ? 1 : 0) > patchLimit)
                {
                    result.Warning = FormattableString.Invariant($"patch limit ({patchLimit}) too low for all remaining encounters; updating visible legs");
                    Debug.LogWarning("[MGA_PC] reconcile " + result.Warning);
                }

                bool insideTarget = stage != null && stage.Stage == FlightStage.TargetSoi;
                bool insideFlybyInbound = stage != null && stage.Stage == FlightStage.FlybySoi && stage.Phase == "inbound";
                bool tcmDone = false;
                bool captureUpdated = false;

                foreach (var entry in entriesBoundary)
                {
                    int leg = entry.leg;
                    if (leg < startLeg)
                        continue;
                    double encounterUT = plan.departure.epochs[leg];
                    if (encounterUT <= now + 30 && !insideTarget)
                        continue;
                    var exit = plan.boundaries.Single(b => b.leg == leg && b.side == "exit");
                    var target = FlightGlobals.Bodies.FirstOrDefault(b => b != null && b.bodyName == entry.body);
                    if (target == null)
                    {
                        result.Warning = "body unavailable: " + entry.body;
                        report.Add(result.Warning);
                        break;
                    }

                    // Saved boundary vectors must be in the frame the live bodies are read in.
                    // A turned frame leaves Pe and time right but every vector wrong.
                    if (entry.primaryR != null)
                    {
                        var live = KspBodySnapshot.Capture(target, now);
                        var liveR = live.At(entry.ut - live.ReferenceUT).R;
                        var savedR = EjectionPlan.Read(entry.primaryR) - EjectionPlan.Read(entry.localR);
                        double frameDeg = Math.Acos(MathCompat.Unit(liveR.Normalized().Dot(savedR.Normalized()))) * 180 / Math.PI;
                        Debug.Log(FormattableString.Invariant($"[MGA_PC] reconcile frame_check leg={leg} body={entry.body} angleDeg={frameDeg:F4} drM={(liveR - savedR).Norm:F0}"));
                    }

                    // 1. Compute & commit TCM first when still outside target/flyby SOI.
                    if (!tcmDone && !insideTarget && !insideFlybyInbound)
                    {
                        tcmDone = true;
                        string primary = plan.departure.parent;
                        double begin = exit.ut;
                        var dsm = plan.nodes.LastOrDefault(n => n.kind == "DSM" && n.ut > exit.ut && n.ut < entry.ut);
                        if (dsm != null)
                            begin = Math.Max(begin, dsm.ut + 1);
                        var liveEntry = Current(solver.flightPlan).FirstOrDefault(o => o != null && o.referenceBody != null && o.referenceBody.bodyName == entry.body &&
                            o.StartUT > exit.ut && o.StartUT < encounterUT && o.patchStartTransition != Orbit.PatchTransitionType.MANEUVER);
                        double deadline = Math.Min(entry.ut, liveEntry?.StartUT ?? entry.ut);

                        // Deadband check: if the live encounter already hits the target safely inside tolerance,
                        // keep any working TCM and proceed directly to downstream encounter health / rebuild.
                        double targetPe = plan.encounters[leg - 1].pe;
                        double safePe = Search.PeriapsisSafety.ComputeSafePeriapsisRadius(KspBodySnapshot.Capture(target, now));
                        if (liveEntry != null && NodeChain.MatchesPlane(plan,entry.leg,liveEntry) && TcmCheck.IsOnTarget(liveEntry.PeR, targetPe, safePe, target.Radius, out double missM, leg==plan.encounters.Length))
                        {
                            result.OnTarget = true;
                            report.Add(FormattableString.Invariant($"on target {entry.body} (dPe={missM:F0} m, limit ±{(leg==plan.encounters.Length ? TcmCheck.ArrivalTolerance(targetPe-target.Radius) : TcmCheck.DeadbandMeters(target.Radius)):F0} m, dtS={liveEntry.StartUT - entry.ut:F0}): no TCM needed, refitting downstream nodes"));
                            Debug.Log(FormattableString.Invariant($"[MGA_PC] reconcile on_target body={entry.body} actualPe={liveEntry.PeR:F1} targetPe={targetPe:F1} missM={missM:F1} dtS={liveEntry.StartUT - entry.ut:F3}"));
                        }
                        else
                        {
                            // Snapshot any existing TCMs on this leg so we can restore them if search fails,
                            // then remove them cleanly before evaluating so stale TCMs never corrupt patches or stack.
                            var savedTcms = entries.Where(e => IsLegTcm(e, exit.ut, entry.ut))
                                .Select(e => (ut: e.node.UT, dv: e.node.DeltaV, step: e.step))
                                .ToArray();
                            RemoveLegTcms(exit.ut, entry.ut);

                            bool optional = TcmCheck.OptionalTrim("TCM",leg==plan.encounters.Length,savedTcms.Length>0,liveEntry?.PeR,safePe);
                            double minDv = Math.Max(minimum,MinBurnable);
                            bool avoidExitBoundary = stage != null && stage.Stage == FlightStage.EscapingOrigin;
                            var targetSnapCheck = KspBodySnapshot.Capture(target, now);
                            bool turn = optional && !MatchesPlane(plan,leg,liveEntry);
                            Vec3d? Evaluate(double t)
                            {
                                var coast = At(primary, t);
                                if (coast == null) return null;
                                var stateAt = KspOrbitAdapter.At(coast, t);
                                var dv = plan.IsReturn(leg)
                                    ? LiveTarget.AimReturn(stateAt, coast.referenceBody.gravParameter, t, entry, target.gravParameter, targetPe,plan)
                                    : plan.plane.Aim(plan, stateAt, coast.referenceBody.gravParameter, t, entry, target.gravParameter, encounterUT);
                                // Reject candidates that do not actually produce a safe finite encounter Pe.
                                double? predPe = PreviewReadout.PredictedPe(targetSnapCheck, stateAt, dv, t, encounterUT);
                                if (!predPe.HasValue || !MathCompat.IsFinite(predPe.Value) || predPe.Value < safePe)
                                    return null;
                                if (optional && !TcmCheck.ImprovesArrival(liveEntry.PeR,predPe.Value,targetPe,target.Radius,turn))
                                    return null;
                                return dv;
                            }
                            double EvalSens(double t, Vec3d dv)
                            {
                                var coast = At(primary, t);
                                if (coast == null) return double.NaN;
                                var baseState = KspOrbitAdapter.At(coast, t);
                                var targetSnap = KspBodySnapshot.Capture(target, t);
                                var unit = dv.Norm > 0 ? dv.Normalized() : new Vec3d(1, 0, 0);
                                return TcmCheck.EstimateSensitivity(d =>
                                {
                                    var peVal = PreviewReadout.PredictedPe(targetSnap, baseState, dv + d * unit, t, encounterUT);
                                    return peVal.HasValue ? peVal.Value : double.NaN;
                                });
                            }
                            bool foundTrim = CourseCorrection.SelectBest(now, begin, deadline, tcmBudget, optional ? 0 : minDv, Evaluate, EvalSens,
                                out var tc, out var correction, out var chosenSens, out bool belowMin, out var reason, avoidExitBoundary);
                            if (optional && (belowMin || foundTrim && (TcmCheck.SkipTrim(true,correction.Norm) || correction.Norm < minDv)))
                            {
                                result.Warning = MgaLoc.T("Ajuste de chegada abaixo do mínimo. Confira a órbita.");
                                report.Add(result.Warning);
                            }
                            else if (foundTrim)
                            {
                                var coast = At(primary, tc);
                                if (coast != null)
                                {
                                    Upsert("TCM", tc, coast, correction, default, tcmBudget, out _);
                                    result.TcmApplied = true;
                                    result.TcmDv = correction.Norm;
                                    result.TcmUT = tc;
                                    result.Sensitivity = chosenSens;
                                    if (MathCompat.IsFinite(result.Sensitivity) && result.Sensitivity > TcmCheck.ExtremeSensitivityMPerMps)
                                    {
                                        result.Warning = avoidExitBoundary && result.Sensitivity > 5e7
                                            ? FormattableString.Invariant($"extreme sensitivity ({result.Sensitivity / 1e6:F1} Mm per m/s) — warp past origin SOI exit for cleaner TCM")
                                            : FormattableString.Invariant($"high sensitivity ({result.Sensitivity / 1e6:F1} Mm per m/s)");
                                        Debug.LogWarning("[MGA_PC] reconcile " + result.Warning);
                                    }
                                }
                            }
                            else if (belowMin && savedTcms.Length==0 && liveEntry!=null && liveEntry.PeR>=safePe && plan.resonantPair == 0 && !plan.plane.Applies(leg,plan))
                            {
                                // Sub-floor correction (< floorTcm): treat as on-target, no TCM needed,
                                // and still proceed to verify/rebuild downstream nodes.
                                result.OnTarget = true;
                                report.Add("on target (below min burn)");
                                Debug.Log("[MGA_PC] reconcile tcm_below_floor treated as on_target; verifying downstream nodes");
                            }
                            else
                            {
                                // Restore prior TCMs if no replacement was found so we don't silently drop a working node.
                                foreach (var old in savedTcms)
                                {
                                    var patch = At(primary, old.ut);
                                    if (patch == null) continue;
                                    ManeuverNodeAdapter.RequireRails(ship);
                                    var restoredNode = solver.AddManeuverNode(old.ut);
                                    restoredNode.OnGizmoUpdated(old.dv, old.ut);
                                    entries.Add((restoredNode, old.step));
                                }
                                if (savedTcms.Length > 0)
                                    solver.UpdateFlightPlan();
                                if (belowMin) result.Warning = MgaLoc.T("Correção abaixo do mínimo. Confira o periastro e o limite de queima.");
                                report.Add(reason);
                                Debug.Log("[MGA_PC] reconcile tcm_skipped reason=" + reason + " restoredPrior=" + savedTcms.Length);
                            }
                        }

                        if (plan.resonantPair > 0)
                        {
                            // The following passage depends on the flyby node yet to be refitted.
                            solver.UpdateFlightPlan();
                            var warning = CheckReturns(plan,solver.flightPlan,leg,out _,leg);
                            if (warning != null)
                            {
                                result.Warning = warning;
                                result.OnTarget = false;
                                incomplete = true;
                                report.Add(warning);
                                break;
                            }
                        }

                        // Log per-encounter health monotonically across visible future patches so
                        // revisited bodies (e.g., A -> B -> A) never match the earlier encounter patch.
                        int prevPatchIdx = -1;
                        for (int k = leg; k <= plan.encounters.Length; k++)
                        {
                            var enc = plan.encounters[k - 1];
                            int foundIdx = -1;
                            for (int pIdx = prevPatchIdx + 1; pIdx < solver.flightPlan.Count; pIdx++)
                            {
                                var o = solver.flightPlan[pIdx];
                                if (o != null && o.referenceBody != null && o.referenceBody.bodyName == enc.body &&
                                    o.StartUT > exit.ut && o.patchStartTransition != Orbit.PatchTransitionType.MANEUVER)
                                {
                                    foundIdx = pIdx;
                                    break;
                                }
                            }
                            if (foundIdx < 0)
                            {
                                Debug.Log(FormattableString.Invariant($"[MGA_PC] reconcile encounter_health leg={k} body={enc.body} visible=False"));
                            }
                            else
                            {
                                prevPatchIdx = foundIdx;
                                var ep = solver.flightPlan[foundIdx];
                                var es = KspOrbitAdapter.At(ep, ep.StartUT);
                                double dr = (es.R - EjectionPlan.Read(enc.position)).Norm;
                                double dv = (es.V - EjectionPlan.Read(enc.velocity)).Norm;
                                Debug.Log(FormattableString.Invariant($"[MGA_PC] reconcile encounter_health leg={k} body={enc.body} visible=True patchIdx={foundIdx} dtS={ep.StartUT - enc.ut:F3} drM={dr:F1} dvMps={dv:F4} dPeM={ep.PeR - enc.pe:F1} actualPe={ep.PeR:F1} expectedPe={enc.pe:F1}"));
                            }
                        }
                    }

                    // 2. Downstream nodes: do NOT roll back a valid TCM if a later node exceeds budget or patch limit.
                    try
                    {
                        var brake = plan.Brake;
                        if (brake != null && leg == plan.encounters.Length)
                        {
                            if (brake.AimUT > now + 30)
                            {
                                var aimNode = plan.nodes.Single(n => n.kind == "MoonAim");
                                // Never the patch after a live MoonAim: it already holds the burn.
                                var heldAim = entries.FirstOrDefault(e => e.step.kind == "MoonAim").node;
                                var parentPatch = heldAim?.patch?.referenceBody?.bodyName == brake.Planet ? heldAim.patch
                                    : At(brake.Planet, brake.AimUT, strictlyBefore: true);
                                if (parentPatch == null)
                                    throw new InvalidOperationException("Sem trecho para mira lunar em " + brake.Planet);
                                LunarFlight.Corridor(solver.flightPlan, brake, parentPatch.StartUT, brake.AimUT, false);
                                var satellite = FlightGlobals.Bodies.Single(b => b.bodyName == brake.Moon);
                                var adjusted = LunarFlight.Aim(brake, parentPatch, KspBodySnapshot.Capture(satellite, brake.AimUT), aimNode);
                                Upsert("MoonAim", adjusted.ut, parentPatch, EjectionPlan.Read(adjusted.burn), EjectionPlan.Read(aimNode.burn), downBudget, out _);
                            }
                            if (plan.nodes.Any(n => n.kind == "Capture") && brake.PeUT > now + 30 && (!insideTarget || stage.Phase == "inbound" || stage.Phase == "lunar_inbound" || stage.Phase == "lunar_outbound"))
                            {
                                var original = plan.nodes.Single(n => n.kind == "Capture");
                                Orbit returned;
                                FlightNode corrected;
                                try
                                {
                                    returned = LunarFlight.Return(brake, solver.flightPlan);
                                    corrected = LunarFlight.Capture(brake, returned, original, plan.CircleRadius, plan: plan);
                                }
                                catch (InvalidOperationException strict)
                                {
                                    // Still refuses an unsafe moon pass or return.
                                    returned = LunarFlight.Return(brake, solver.flightPlan, true);
                                    corrected = LunarFlight.Capture(brake, returned, original, plan.CircleRadius, true, plan);
                                    result.Warning = "lunar pass off nominal, capture refitted to the real return; verify before burning: " + strict.Message;
                                    report.Add(result.Warning);
                                    Debug.LogWarning("[MGA_PC] reconcile " + result.Warning);
                                }
                                Upsert("Capture", corrected.ut, returned, EjectionPlan.Read(corrected.burn), EjectionPlan.Read(original.burn), downBudget, out _, allowCheaperOrSimilarMag: true);
                                captureUpdated = true;
                            }
                            break;
                        }

                        var nominal = plan.nodes.SingleOrDefault(n => (n.kind == "Capture" || n.kind == "Flyby") && Math.Abs(n.ut - encounterUT) < .001);
                        if (nominal == null)
                            continue;
                        if (insideTarget && stage.Phase != "inbound")
                            continue;
                        // Strictly pre-node approach patch (StartUT < encounterUT) so we never grab the
                        // post-maneuver patch starting AT encounterUT (which already contains the old burn).
                        // If that leg's node already sits earlier than the nominal epoch, look before it.
                        var nextExit = plan.boundaries.SingleOrDefault(b => b.leg == leg + 1 && b.side == "exit");
                        var held = entries.FirstOrDefault(e => e.step.kind == nominal.kind && e.step.body == entry.body &&
                            e.node.UT > exit.ut && (nextExit == null || e.node.UT < nextExit.ut)).node;
                        var approach = At(entry.body, held == null ? encounterUT : Math.Min(encounterUT, held.UT), strictlyBefore: true);
                        if (approach == null)
                        {
                            incomplete = true;
                            string msg = "Sem patch para " + entry.body;
                            report.Add(msg);
                            result.Warning = msg;
                            Debug.LogWarning("[MGA_PC] reconcile " + msg);
                            break;
                        }
                        double burnUT = encounterUT;
                        if (nominal.kind == "Capture")
                        {
                            double peUt = approach.epoch - approach.meanAnomalyAtEpoch / approach.meanMotion;
                            if (approach.eccentricity < 1 && approach.period > 0)
                                peUt += Math.Ceiling((approach.StartUT - peUt) / approach.period) * approach.period;
                            if (peUt >= approach.StartUT && peUt > now)
                                burnUT = peUt;
                        }
                        var state = KspOrbitAdapter.At(approach, burnUT);
                        var body = approach.referenceBody;
                        string safety = UnsafePatch(approach);
                        if (safety != null)
                            throw new InvalidOperationException(safety);
                        var outbound = plan.boundaries.SingleOrDefault(b => b.leg == leg + 1 && b.side == "exit");
                        var fit = NextEncounterBurn(plan, solver.flightPlan, leg, approach, burnUT, nominal);
                        // A late or early arrival makes the burn at the planned time expensive;
                        // over budget, try the measured periapsis as capture does.
                        if (fit.HasValue && (!fit.Value.Converged || (fit.Value.Burn - EjectionPlan.Read(nominal.burn)).Norm > downBudget))
                        {
                            double peUt = approach.epoch - approach.meanAnomalyAtEpoch / approach.meanMotion;
                            if (MathCompat.IsFinite(peUt) && Math.Abs(peUt - burnUT) > 1 && peUt > now + 30 && peUt > approach.StartUT &&
                                (outbound == null || peUt < outbound.ut))
                            {
                                var atPe = NextEncounterBurn(plan, solver.flightPlan, leg, approach, peUt, nominal);
                                if (atPe.HasValue && atPe.Value.Converged && (!fit.Value.Converged ||
                                    (atPe.Value.Burn - EjectionPlan.Read(nominal.burn)).Norm < (fit.Value.Burn - EjectionPlan.Read(nominal.burn)).Norm))
                                {
                                    Debug.Log(FormattableString.Invariant($"[MGA_PC] flyby_refit leg={leg} body={entry.body} moved_to_pe plannedUT={burnUT:F2} peUT={peUt:F2}"));
                                    fit = atPe;
                                    burnUT = peUt;
                                    state = KspOrbitAdapter.At(approach, burnUT);
                                }
                            }
                        }
                        if (fit.HasValue)
                        {
                            LogFit(leg, entry.body, burnUT, fit.Value);
                            if (!fit.Value.Converged)
                                throw new InvalidOperationException("Flyby sem convergência até o próximo encontro");
                        }
                        var impulse = fit.HasValue ? fit.Value.Burn : nominal.kind == "Capture" && plan.plane.Active()
                            ? plan.plane.Capture(plan,state,body.gravParameter) : nominal.kind == "Capture" && plan.CircleRadius > 0
                            ? Search.MoonBrake.Capture(state, body.gravParameter, plan.CircleRadius)
                            : LiveTarget.EncounterBurn(state, body.gravParameter, entry, outbound, nominal);
                        double nomDv = EjectionPlan.Read(nominal.burn).Norm;
                        double dPe = approach.PeR - plan.encounters[leg - 1].pe;
                        // Inside the SOI the patch starts "now", which says nothing about the entry time.
                        string dtStart = approach.StartUT <= now ? "inSoi" : (approach.StartUT - entry.ut).ToString("F3", System.Globalization.CultureInfo.InvariantCulture);
                        Debug.Log(FormattableString.Invariant($"[MGA_PC] reconcile downstream_eval leg={leg} kind={nominal.kind} body={entry.body} dtStartS={dtStart} dPeM={dPe:F1} nomDv={nomDv:F4} reqDv={impulse.Norm:F4} deltaDv={(impulse - EjectionPlan.Read(nominal.burn)).Norm:F4}"));
                        Upsert(nominal.kind, burnUT, approach, impulse, EjectionPlan.Read(nominal.burn), downBudget, out _, allowCheaperOrSimilarMag: nominal.kind == "Flyby" || nominal.kind == "Capture",
                            held: nominal.kind == "Flyby" ? held : null);
                        if (nominal.kind == "Capture")
                            captureUpdated = true;
                        else if (fit.HasValue)
                        {
                            // What the game itself predicts after the node, not our propagation.
                            var nextEntry = plan.boundaries.Single(b => b.side == "entry" && b.leg == leg + 1);
                            var seen = Current(solver.flightPlan).FirstOrDefault(o => o.referenceBody != null && o.referenceBody.bodyName == nextEntry.body &&
                                o.StartUT > burnUT && o.patchStartTransition != Orbit.PatchTransitionType.MANEUVER);
                            var expected = plan.encounters[leg];
                            if (plan.resonantPair > 0)
                            {
                                var warning = CheckReturns(plan, solver.flightPlan, leg + 1, out seen, leg + 1);
                                if (warning != null) throw new InvalidOperationException(warning);
                            }
                            if (seen!=null) CheckAccuracy(plan,leg+1,seen);
                            Debug.Log(seen == null
                                ? FormattableString.Invariant($"[MGA_PC] reconcile flyby_after leg={leg} next={nextEntry.body} visible=False")
                                : FormattableString.Invariant($"[MGA_PC] reconcile flyby_after leg={leg} next={nextEntry.body} visible=True nextDtS={seen.StartUT - nextEntry.ut:F3} nextDrM={(KspOrbitAdapter.At(seen, seen.StartUT).R - EjectionPlan.Read(expected.position)).Norm:F1} nextDPeM={seen.PeR - expected.pe:F1}"));
                        }
                    }
                    catch (Exception downstreamEx)
                    {
                        string msg = entry.body + ": " + downstreamEx.Message;
                        if (plan.Brake != null && leg == plan.encounters.Length && !refit.Any(node => entries.Any(e => ReferenceEquals(e.node, node) && e.step.kind == "MoonAim")))
                            msg += " | no usable lunar pass: switch arrival to direct capture and resync, do not fly MoonAim";
                        incomplete = true;
                        Debug.LogWarning("[MGA_PC] reconcile downstream_stopped " + msg);
                        report.Add(msg);
                        result.Warning = msg;
                        // Keep the already-applied TCM and stop modifying further legs.
                        break;
                    }
                }

                // 3. Circularization node: only evaluate when Capture was updated in this pass or we are inside the target SOI.
                var circle = plan.nodes.FirstOrDefault(n => n.kind == "Circularize");
                if (circle != null && (stage == null || stage.Phase != "complete") && (insideTarget || captureUpdated))
                {
                    var first = entries.FirstOrDefault(e => e.step.kind == "Capture").node;
                    var arc = first?.nextPatch ?? (insideTarget ? At(circle.body, circle.ut) : null);
                    if (arc != null && arc.eccentricity < 1)
                    {
                        try
                        {
                            double startT = first != null ? first.UT : arc.StartUT;
                            if (first == null && arc.period > 0)
                            {
                                double peUt = arc.epoch - arc.meanAnomalyAtEpoch / arc.meanMotion;
                                peUt += Math.Ceiling((now - peUt) / arc.period) * arc.period;
                                startT = peUt > now ? peUt : now;
                            }
                            var replaced = entries.FirstOrDefault(e => e.step.kind == "Circularize").node;
                            var corrected = LunarFlight.Circularize(plan, circle, arc, startT, replaced?.UT ?? double.NaN);
                            Upsert(circle.kind, corrected.ut, arc, EjectionPlan.Read(corrected.burn), EjectionPlan.Read(circle.burn), downBudget, out _);
                        }
                        catch (Exception circEx)
                        {
                            incomplete = true;
                            Debug.LogWarning("[MGA_PC] reconcile circularize_skipped " + circEx.Message);
                            report.Add("Circularize: " + circEx.Message);
                            if (string.IsNullOrEmpty(result.Warning))
                                result.Warning = circEx.Message;
                        }
                    }
                }
            }
            finally
            {
                prefixFloor = priorFloor;
            }

            if (incomplete)
            {
                var stale = entries.Where(e => e.node.UT > now && !refit.Contains(e.node) &&
                        (e.step.kind == "Flyby" || e.step.kind == "MoonAim" || e.step.kind == "Capture" || e.step.kind == "Circularize"))
                    .Select(e => e.step.kind + " " + e.step.body).ToArray();
                if (stale.Length > 0)
                {
                    string msg = "STALE, do not execute before another resync: " + string.Join(", ", stale);
                    report.Add(msg);
                    result.Warning = string.IsNullOrEmpty(result.Warning) ? msg : result.Warning + " | " + msg;
                    Debug.LogWarning("[MGA_PC] reconcile " + msg);
                }
            }

            ReconcileOwnedAfterRebuild(entries, plan.nodes.Where(n => n != null && n.ut <= now).ToArray());
            if (!incomplete && string.IsNullOrEmpty(result.Warning))
            {
                Incomplete=null;
                monitor=true;
                deadline=monitorAt=0;
            }
            Threshold = minimum;
            CorrectionRequested = true;
            result.Summary = report.Count == 0 ? "Sem ajuste futuro" : string.Join(" | ", report);
            Status = result.Summary;
            Debug.Log(FormattableString.Invariant($"[MGA_PC] reconcile done tcm={result.TcmApplied} onTarget={result.OnTarget} updated={result.NodesUpdated} removed={result.NodesRemoved} summary={result.Summary}"));
            return result;
        }
    }
}

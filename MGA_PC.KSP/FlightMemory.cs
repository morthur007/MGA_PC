// SPDX-License-Identifier: MPL-2.0
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
namespace MGA_PC.KSP
{
    [Serializable]
    internal sealed class FlightMemory
    {
        public string id = "", system = "", status = "", max = "10", floor = "0.05", threshold = "0.01", start = "", width = "", budget = "", margin = "", apo = "", legs = "", ms = "";
        public string language="en";
        public string parkingKm = "0", planeDegrees = "30";
        public int planeMode;
        public bool retrograde;
        public int tab = 0, selected = 0, to = 0, capture = 1;
        public bool keep = false, autoDump = false, earth = false, tcm = false, open = false, multi = true, dsm = false, grid = false, verified = false;
        // Optional UI payload. Existing saves default to compact mode.
        public bool timedSearch;
        public bool positioned, minimized, expanded, wide, clean, customVia, previewMoon;
        public float windowX, windowY;
        public int order;
        public string[] via = new string[0];
        public bool exactOrder;
        public string[] flybyOrder = Array.Empty<string>();
        public FlightPlan[] results;
        public string[] summaries;
        public FlightPlan tracked;
        public EjectionPlan aligned;
        public SavedStep[] steps;
        public ProbeMark[] probeMarks;
        public bool watchEncounters;
        public string incomplete;

        // Identical encounter times need not imply the same arrival orbit.
        internal static bool SameRoute(FlightPlan a, FlightPlan b) =>
            a?.departure?.epochs != null && b?.departure?.epochs != null &&
            a.departure.sequence != null && b.departure.sequence != null &&
            a.resonantPair == b.resonantPair && a.returnYears == b.returnYears &&
            (a.returnArc==null ? b.returnArc==null : b.returnArc!=null && a.returnArc.SequenceEqual(b.returnArc)) &&
            a.searchVersion==b.searchVersion &&
            a.returnBranch == b.returnBranch && a.returnSeed == b.returnSeed &&
            a.plane.strategy == b.plane.strategy && a.plane.aim == b.plane.aim &&
            a.plane.branch == b.plane.branch && a.plane.approach == b.plane.approach &&
            a.plane.requested == b.plane.requested && a.plane.fraction == b.plane.fraction &&
            a.captureMode == b.captureMode && a.selectedMoon == b.selectedMoon &&
            a.captureApo == b.captureApo && a.parkingRadius == b.parkingRadius &&
            a.encounters?.LastOrDefault()?.pe == b.encounters?.LastOrDefault()?.pe &&
            a.nodes?.Any(n => n.kind == "Capture") == b.nodes?.Any(n => n.kind == "Capture") &&
            a.departure.epochs.SequenceEqual(b.departure.epochs) &&
            a.departure.sequence.SequenceEqual(b.departure.sequence);
    }
    [Serializable]
    internal sealed class SavedStep
    {
        public FlightNode step;
        public double[] signature;
        public string status;
    }
    // Plain data only. No references to the solver, scene, or UI.
    internal sealed class FlightStore
    {
        readonly Dictionary<string, FlightMemory> items = new Dictionary<string, FlightMemory>();
        readonly Queue<string> recent = new Queue<string>();
        public FlightMemory Find(string id) => id != null && items.TryGetValue(id, out var value) ? value : null;
        public void Put(FlightMemory m)
        {
            if (m == null || string.IsNullOrEmpty(m.id))
                return;
            if (!items.ContainsKey(m.id))
            {
                while (recent.Count >= 32)
                    items.Remove(recent.Dequeue());
                recent.Enqueue(m.id);
            }
            items[m.id] = m;
        }
        public void Save(ConfigNode root, FlightMemory current)
        {
            foreach (var m in items.Values.Where(x => x.id != current?.id).Concat(new[] { current }))
            {
                if (m == null)
                    continue;
                var node = root.AddNode("MGA_FLIGHT");
                node.AddValue("vessel", m.id);
                // Chunk to keep even a large multi-leg plan clear of ConfigNode line limits.
                string data = Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonUtility.ToJson(m)));
                for (int i = 0; i < data.Length; i += 2048)
                    node.AddValue("part", data.Substring(i, Math.Min(2048, data.Length - i)));
            }
        }
        public void Load(ConfigNode root)
        {
            items.Clear();
            recent.Clear();
            foreach (var node in root.GetNodes("MGA_FLIGHT"))
            {
                try
                {
                    var json = Encoding.UTF8.GetString(Convert.FromBase64String(string.Concat(node.GetValues("part"))));
                    var m = JsonUtility.FromJson<FlightMemory>(json);
                    if (m != null && m.id == node.GetValue("vessel"))
                        Put(m);
                }
                catch (Exception e) { Debug.LogWarning("[MGA_PC] registro de voo inválido " + e.Message); }
            }
        }
    }

    internal sealed partial class NodeChain
    {
        // Map deletion bypasses BeforeClear. Keep a missing chain recoverable
        // for TCM until a new search replaces the unflown preview.
        internal bool ReleaseDeletedPreview(double now)
        {
            if (source == null || Aligned == null || !(Aligned.ut > now) || Busy ||
                ship == null || ship != FlightGlobals.ActiveVessel ||
                ship.patchedConicSolver?.maneuverNodes?.Count != 0)
                return false;
            Stop();
            return true;
        }

        public void Snapshot(FlightMemory memory, double now)
        {
            if (source == null || scheduled == null || RebindPending)
                return;
            memory.tracked = source;
            memory.watchEncounters=monitor || Probing;
            memory.incomplete=Incomplete;
            if (Probing && !duringFlight && next<scheduled.Length)
                memory.incomplete=MgaLoc.Format("INCOMPLETO — confirme a passagem por {0} antes de continuar.",
                    (pending ?? testingRemoval).target);
            memory.probeMarks=probes.Where(p=>IsProbe(p.node)).Select(p=>new ProbeMark {
                body=p.body, target=p.target, entry=p.entry, leg=p.leg, ut=p.ut, keep=p.keep }).ToArray();
            memory.aligned = Aligned;
            memory.status = Status;
            var solver = ship == null ? null : ship.patchedConicSolver;
            memory.steps = scheduled.Select((s, i) =>
            {
                bool known = i < components.Count;
                bool present = known && solver != null && solver.maneuverNodes != null && solver.maneuverNodes.Contains(owned[i]);
                var c = known ? components[i] : default;
                return new SavedStep
                {
                    step = s,
                    signature = known ? new[] { c.x, c.y, c.z } : null,
                    status = s.ut <= now ? "elapsed" : present ? "live" : known ? "removed" : "pending"
                };
            }).ToArray();
        }
        internal bool RebindPending { get; private set; }
        public void Rebind(FlightMemory memory, Vessel vessel, string vesselId, double now)
        {
            Stop();
            RebindPending = false;
            if (memory == null || memory.id != vesselId)
            {
                Debug.Log(FormattableString.Invariant($"[MGA_PC] rebind skipped reason=vessel_mismatch saved={memory?.id ?? "null"} active={vesselId ?? "null"}"));
                return;
            }
            if (memory.tracked?.departure == null || vessel == null || vessel.patchedConicSolver == null)
            {
                Debug.Log(FormattableString.Invariant($"[MGA_PC] rebind skipped reason=missing_plan_or_solver tracked={memory.tracked?.departure != null} vessel={vessel != null} solver={vessel?.patchedConicSolver != null}"));
                return;
            }
            try { AlignMemory(memory); }
            catch (Exception e) { Debug.LogWarning("[MGA_PC] rebind " + e.Message); }
            source = memory.tracked;
            ship = vessel;
            Aligned = memory.aligned ?? memory.tracked.departure;
            var savedSteps = memory.steps ?? (memory.tracked.nodes ?? new FlightNode[0]).Select(n => new SavedStep { step = n, status = n.ut <= now ? "elapsed" : "pending" }).ToArray();
            var raw=vessel.patchedConicSolver.maneuverNodes;
            Incomplete=memory.incomplete;
            monitor=memory.watchEncounters;
            foreach (var mark in memory.probeMarks ?? Array.Empty<ProbeMark>())
            {
                if (mark==null || mark.leg<0 || mark.leg>source.encounters.Length) continue;
                if (mark.leg==0 ? source.Brake?.Moon!=mark.target || source.Brake.EntryUT!=mark.entry :
                    source.encounters[mark.leg-1].body!=mark.target || source.encounters[mark.leg-1].ut!=mark.entry) continue;
                var matches=raw.Where(mark.Matches).ToArray();
                if (matches.Length!=1 || IsProbe(matches[0])) continue;
                mark.node=matches[0];
                probes.Add(mark);
                if (mark.ut<=now+10) RemoveProbe(mark);
            }
            var liveNodes = raw.Where(n=>!IsProbe(n)).ToList();
            var list = new List<FlightNode>();
            int edited = 0, matchedByUt = 0, missing = 0, futureSaved = 0;
            // KSP may fire Bind/onVesselChange before populating patchedConicSolver.maneuverNodes.
            // Signal caller to retry once nodes load instead of overwriting saved signatures with empty ones.
            foreach (var s in savedSteps)
                if (s?.step != null && s.step.ut > now && (s.status == "live" || s.status == "pending"))
                    futureSaved++;
            if (raw.Count == 0 && (futureSaved > 0 || memory.probeMarks?.Length>0))
            {
                RebindPending = true;
                scheduled = savedSteps.Where(x => x?.step != null).Select(x => x.step).OrderBy(x => x.ut).ToArray();
                frames = 5;
                blocked = false;
                chain = All = false;
                prefixFloor = Aligned.ut - .001;
                Debug.Log(FormattableString.Invariant($"[MGA_PC] rebind deferred live=0 futureSaved={futureSaved} nowUT={now:F1}"));
                return;
            }
            foreach (var item in savedSteps.OrderBy(x => x.step.ut))
            {
                var step = item.step;
                if (step == null || step.ut <= now)
                    continue;
                bool hasSig = item.signature?.Length == 3;
                if (hasSig && item.status == "live")
                {
                    var c = new Vector3d(item.signature[0], item.signature[1], item.signature[2]);
                    var matches = liveNodes.Where(n => n != null && n.UT > now &&
                        Math.Abs(n.UT - step.ut) <= .001 && (n.DeltaV - c).magnitude <= 1e-5 && !owned.Contains(n)).ToArray();
                    if (matches.Length == 1)
                    {
                        owned.Add(matches[0]);
                        components.Add(c);
                        list.Add(step);
                        continue;
                    }
                    // Detect slightly altered nodes (e.g., MechJeb2 or float round-trip across save/load)
                    // without silently discarding the tracked plan.
                    var near = liveNodes.Where(n => n != null && n.UT > now && Math.Abs(n.UT - step.ut) <= 1.0 && !owned.Contains(n)).ToArray();
                    if (near.Length == 1)
                    {
                        owned.Add(near[0]);
                        components.Add(near[0].DeltaV);
                        list.Add(step);
                        edited++;
                        Debug.LogWarning(FormattableString.Invariant($"[MGA_PC] rebind node_adopted kind={step.kind} body={step.body} savedUT={step.ut:R} liveUT={near[0].UT:R} dvDiff={(near[0].DeltaV - c).magnitude:G6}"));
                        continue;
                    }
                    missing++;
                    continue;
                }
                // Fallback when signature was absent/wiped (e.g., persistent.sfs saved before nodes populated):
                // match by UT within 1.0 s so live nodes are still recognized after load.
                var byUt = liveNodes.Where(n => n != null && n.UT > now && Math.Abs(n.UT - step.ut) <= 1.0 && !owned.Contains(n)).ToArray();
                if (byUt.Length == 1)
                {
                    owned.Add(byUt[0]);
                    components.Add(byUt[0].DeltaV);
                    list.Add(step);
                    if (Math.Abs(byUt[0].UT - step.ut) > .001)
                        edited++;
                    else
                        matchedByUt++;
                    Debug.Log(FormattableString.Invariant($"[MGA_PC] rebind node_matched_by_ut kind={step.kind} body={step.body} savedUT={step.ut:R} liveUT={byUt[0].UT:R} dv={byUt[0].DeltaV.magnitude:G6}"));
                    continue;
                }
                missing++;
            }
            // Also adopt any future live TCM node that wasn't recorded in savedSteps (e.g., inserted after save).
            foreach (var n in liveNodes)
            {
                if (n == null || n.UT <= now || owned.Contains(n)) continue;
                bool isNominal = memory.tracked.nodes != null && memory.tracked.nodes.Any(p => p != null && Math.Abs(p.ut - n.UT) <= 2.0);
                // A TCM can only follow the origin SOI exit and is small; an ejection burn is neither.
                bool plausibleTcm = n.UT > Aligned.exitUT && n.DeltaV.magnitude>0 && n.DeltaV.magnitude <= Math.Max(50.0, TcmBudget);
                if (!isNominal && !plausibleTcm)
                    Debug.LogWarning(FormattableString.Invariant($"[MGA_PC] rebind extra_node_not_tcm UT={n.UT:F2} exitUT={Aligned.exitUT:F2} dv={n.DeltaV.magnitude:G5}"));
                if (!isNominal && plausibleTcm)
                {
                    var adopted = new FlightNode { kind = "TCM", body = memory.tracked.departure.parent, ut = n.UT, burn = FlightPlan.V(new Vec3d(n.DeltaV.x, n.DeltaV.y, n.DeltaV.z)) };
                    owned.Add(n);
                    components.Add(n.DeltaV);
                    list.Add(adopted);
                    edited++;
                    Debug.Log(FormattableString.Invariant($"[MGA_PC] rebind extra_node_adopted_as_tcm UT={n.UT:F2} dv={n.DeltaV.magnitude:G5}"));
                }
            }
            next = count = list.Count;
            // Keep owned[i] and components[i] strictly aligned with scheduled[i] (matched live nodes at 0..count-1).
            list.AddRange(savedSteps.Where(x => x.step != null && !list.Contains(x.step)).Select(x => x.step).OrderBy(s => s.ut).ToArray());
            scheduled = list.ToArray();
            frames = 5;
            blocked = false;
            chain = All = false;
            prefixFloor = Aligned.ut - .001;
            Status = Incomplete ?? MgaLoc.Format("Plano restaurado • {0} nós reconhecidos. Confirme o reajuste.", count);
            Debug.Log(FormattableString.Invariant($"[MGA_PC] rebind ok matched={count} saved={savedSteps.Length} live={liveNodes.Count} matchedByUt={matchedByUt} edited={edited} missing={missing} nowUT={now:F1}"));
        }
        internal StageNodeSnapshot[] SnapshotLiveNodes(double now)
        {
            if (ship == null || ship.patchedConicSolver == null || ship.patchedConicSolver.maneuverNodes == null)
                return new StageNodeSnapshot[0];
            var live = ship.patchedConicSolver.maneuverNodes.Where(n=>!IsProbe(n)).ToList();
            var result = new List<StageNodeSnapshot>(live.Count);
            for (int i = 0; i < live.Count; i++)
            {
                var n = live[i];
                if (n == null) continue;
                int idx = owned.FindIndex(item => ReferenceEquals(item, n));
                bool matched = idx >= 0 && idx < components.Count && scheduled != null && idx < scheduled.Length &&
                    Math.Abs(n.UT - scheduled[idx].ut) <= .001 && (n.DeltaV - components[idx]).magnitude <= 1e-5;
                string kind = idx >= 0 && scheduled != null && idx < scheduled.Length ? scheduled[idx].kind : "";
                double nominal = idx >= 0 && scheduled != null && idx < scheduled.Length ? EjectionPlan.Read(scheduled[idx].burn).Norm : 0;
                result.Add(new StageNodeSnapshot(n.UT, matched, n.DeltaV.magnitude, nominal, kind));
            }
            return result.ToArray();
        }
        internal void ReconcileOwnedAfterRebuild(IEnumerable<(ManeuverNode node, FlightNode step)> entries, FlightNode[] remaining = null)
        {
            var ordered = entries.Where(e => e.node != null && e.step != null).OrderBy(e => e.node.UT).ToArray();
            owned.Clear();
            components.Clear();
            var list = new List<FlightNode>();
            foreach (var item in ordered)
            {
                owned.Add(item.node);
                components.Add(item.node.DeltaV);
                list.Add(item.step);
            }
            next = count = owned.Count;
            // owned[i] must stay aligned with scheduled[i]: live steps first, unowned steps after them.
            // Never sort the combined list, or past steps (Ejection) shift every index (same rule as Rebind).
            if (remaining != null)
                list.AddRange(remaining.Where(r => r != null && !list.Any(x => x.kind == r.kind && Math.Abs(x.ut - r.ut) < .001))
                    .OrderBy(r => r.ut).ToArray());
            scheduled = list.ToArray();
            verified = null;
            Drifted = false;
            frames = 5;
            chain = false;
            All = false;
            blocked = false;
        }
    }
}

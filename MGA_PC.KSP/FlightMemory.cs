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
        public string parkingKm = "0";
        public int tab = 0, selected = 0, to = 0, capture = 1;
        public bool keep = false, autoDump = false, earth = false, tcm = false, open = false, multi = true, dsm = false, grid = false, verified = false;
        // Optional UI payload. Existing saves default to compact mode.
        public bool positioned, minimized, expanded, wide, clean, customVia, previewMoon;
        public float windowX, windowY;
        public int order;
        public string[] via = new string[0];
        public FlightPlan[] results;
        public string[] summaries;
        public FlightPlan tracked;
        public EjectionPlan aligned;
        public SavedStep[] steps;

        // Identical encounter times need not imply the same arrival orbit.
        internal static bool SameRoute(FlightPlan a, FlightPlan b) =>
            a?.departure?.epochs != null && b?.departure?.epochs != null &&
            a.departure.sequence != null && b.departure.sequence != null &&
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
            if (source == null || scheduled == null)
                return;
            memory.tracked = source;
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
        public void Rebind(FlightMemory memory, Vessel vessel, string vesselId, double now)
        {
            Stop();
            if (memory?.id != vesselId || memory?.tracked?.departure == null || memory.aligned?.burn == null || memory.steps == null || vessel == null || vessel.patchedConicSolver == null)
                return;
            source = memory.tracked;
            ship = vessel;
            Aligned = memory.aligned;
            var list = new List<FlightNode>();
            foreach (var item in memory.steps.OrderBy(x => x.step.ut))
            {
                var step = item.step;
                if (step.ut <= now || item.signature?.Length != 3 || item.status != "live")
                    continue;
                var c = new Vector3d(item.signature[0], item.signature[1], item.signature[2]);
                var matches = vessel.patchedConicSolver.maneuverNodes.Where(n => n != null && n.UT > now &&
                    Math.Abs(n.UT - step.ut) <= .001 && (n.DeltaV - c).magnitude <= 1e-5 && !owned.Contains(n)).ToArray();
                if (matches.Length != 1)
                    continue;
                owned.Add(matches[0]);
                components.Add(c);
                list.Add(step);
            }
            next = count = list.Count;
            list.AddRange(memory.steps.Select(x => x.step).Where(s => !list.Contains(s)).ToArray());
            scheduled = list.ToArray();
            frames = 5;
            blocked = false;
            chain = All = false;
            prefixFloor = Aligned.ut - .001;
            Status = MgaLoc.Format("Plano restaurado • {0} nós reconhecidos. Confirme o reajuste.",count);
        }
    }
}

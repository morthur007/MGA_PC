// SPDX-License-Identifier: MPL-2.0
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using static MGA_PC.KSP.Json;
namespace MGA_PC.KSP
{
    internal sealed partial class NodeChain
    {
        long generationId;
        double rebuiltAxis, rebuiltE, rebuiltUT;
        Vec3d rebuiltPosition;
        partial void RecordRebuild()
        {
            ++generationId;
            rebuildOrbit = null;
            try
            {
                var o = ship.orbit;
                double t = Planetarium.GetUniversalTime();
                rebuiltAxis = o.semiMajorAxis;
                rebuiltE = o.eccentricity;
                rebuiltUT = Aligned != null && Aligned.ut > t ? Aligned.ut : t;
                rebuiltPosition = KspOrbitAdapter.At(o, rebuiltUT).R;
                rebuildOrbit = Obj("ut", Number(t), "frameId", Number(Time.frameCount),
                    "packed", ship.packed ? "true" : "false", "orbit", FlightExport.OrbitData(o, t, false));
            }
            catch (Exception e) { Debug.LogWarning("[MGA_PC] rebuild snapshot: " + e.Message); }
        }

        internal string GenerationInfo(Vessel v)
        {
            if (ship != v || rebuildOrbit == null) return "null";
            var o = v.orbit;
            var live = KspOrbitAdapter.At(o, rebuiltUT);
            var normal = live.R.Cross(live.V).Normalized();
            var angle = Math.Atan2(normal.Dot(rebuiltPosition.Cross(live.R)), rebuiltPosition.Dot(live.R));
            return Obj("generationId", Number(generationId), "lastRebuild", rebuildOrbit,
                "deltaSmaM", Number(o.semiMajorAxis - rebuiltAxis), "deltaE", Number(o.eccentricity - rebuiltE),
                "comparisonUT", Number(rebuiltUT), "phaseRad", Number(angle),
                "phaseM", Number(angle * live.R.Norm), "drM", Number((live.R - rebuiltPosition).Norm));
        }
    }

    internal static class FlightDump
    {
        static string V(Vector3d v) => Vector(new Vec3d(v.x, v.y, v.z));
        static string At(Orbit o, double t)
        {
            if (!MathCompat.IsFinite(t) || Math.Abs(t) > 1e20)
                return "null";
            try
            {
                return FlightExport.State(o, t);
            }
            catch (Exception) { return "null"; }
        }
        static string Patch(Orbit o)
        {
            double pe = o.epoch - o.meanAnomalyAtEpoch / o.meanMotion;
            if (o.eccentricity < 1 && o.period > 0)
                pe += Math.Ceiling((o.StartUT - pe) / o.period) * o.period;
            return Obj("body", Quote(o.referenceBody.bodyName), "StartUT", Number(o.StartUT), "EndUT", Number(o.EndUT),
                "startTransition", Quote(o.patchStartTransition.ToString()), "endTransition", Quote(o.patchEndTransition.ToString()),
                "start", At(o, o.StartUT), "end", At(o, o.EndUT), "PeR", Number(o.PeR), "UT_Pe", Number(pe),
                "orbit", FlightExport.OrbitData(o, o.StartUT, false));
        }
        static string ArrayJson(IEnumerable<string> values) => "[" + string.Join(",\n", values) + "]";
        public static string EnsureDirectory()
        {
            string rootDir = Path.GetFullPath(Path.Combine(KSPUtil.ApplicationRootPath, "GameData", "MGA_PC", "PluginData", "dumps"));
            Debug.Log("[MGA_PC] dumps diretório " + rootDir);
            Directory.CreateDirectory(rootDir);
            return rootDir;
        }
        public static string Save(FlightPlan plan, NodeChain chain, bool tcm, bool auto, bool dsm, bool multi, bool grid)
        {
            string rootDir = EnsureDirectory();
            if (plan == null)
                throw new InvalidOperationException("Selecione um plano.");
            var v = FlightGlobals.ActiveVessel;
            var solver = v.patchedConicSolver;
            double ut = Planetarium.GetUniversalTime();
            var patches = new List<Orbit>();
            var seen = new HashSet<Orbit>();
            foreach (var root in solver.flightPlan)
            {
                for (var o = root; o != null && o.referenceBody != null && seen.Add(o); o = o.nextPatch)
                {
                    patches.Add(o);
                    if (o.patchEndTransition == Orbit.PatchTransitionType.FINAL)
                        break;
                }
            }
            if (patches.Count == 0)
                patches.Add(v.orbit);
            string Node(ManeuverNode n)
            {
                var patch = n.patch ?? patches.FirstOrDefault(o => o.StartUT <= n.UT && o.EndUT >= n.UT);
                string raw = "null", rh = "null";
                if (patch != null)
                {
                    var burn = n.GetBurnVector(patch);
                    raw = V(burn);
                    rh = Vector(KspOrbitAdapter.FromWorld(burn));
                }
                return Obj("patchSource", Quote(n.patch == null ? "fallback" : "node.patch"), "patchStart", patch == null ? "null" : Number(patch.StartUT), "patchEnd", patch == null ? "null" : Number(patch.EndUT), "UT", Number(n.UT), "DeltaV", V(n.DeltaV), "GetBurnVector", raw, "readRH", rh);
            }
            if (chain.Active(plan))
                tcm = chain.CorrectionRequested;
            string flags = Obj("tcmThresholdMps", Number(chain.Threshold), "tcm", tcm ? "true" : "false", "autoDump", auto ? "true" : "false", "dsm", dsm ? "true" : "false",
                "multi", multi ? "true" : "false", "grid", grid ? "true" : "false", "chain", chain.Active(plan) && chain.All ? "true" : "false", "status", Quote(chain.Status));
            // Live orbit is in 01-state.vessel.orbit. Never refresh the solver here.
            var timing = Obj("packed", v.packed ? "true" : "false", "warpMode", Quote(TimeWarp.WarpMode.ToString()),
                "warpIndex", Number(TimeWarp.CurrentRateIndex), "warpMultiplier", Number(TimeWarp.CurrentRate),
                "frameId", Number(Time.frameCount), "physicsTime", Number(Time.fixedTime),
                "flightPlan", chain.Active(plan) ? chain.GenerationInfo(v) : "null");
            var contents = new[]{FlightExport.Capture(false,ut),Obj("timing",timing,"plan",JsonUtility.ToJson(plan),"flags",flags,"lastInsertion",chain.Active(plan)?chain.LastInsertion:"null",
                "aligned",chain.Active(plan)?JsonUtility.ToJson(chain.Aligned):"null","scheduled",chain.Active(plan)?ArrayJson(chain.Schedule.Select(n=>JsonUtility.ToJson(n))):"[]"),
                ArrayJson(solver.maneuverNodes.Where(n=>n!=null).Select(Node)),ArrayJson(patches.Select(Patch))};

            string dest = Path.Combine(rootDir, DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff", System.Globalization.CultureInfo.InvariantCulture) + "Z");
            string staging = dest + "." + Guid.NewGuid().ToString("N") + ".tmp";
            string[] names = { "01-state.json", "02-plan.json", "03-ksp-nodes.json", "04-ksp-patches.json" };
            Directory.CreateDirectory(staging);
            try
            {
                for (int i = 0; i < names.Length; i++)
                    File.WriteAllText(Path.Combine(staging, names[i]), contents[i], new System.Text.UTF8Encoding(false));
                Directory.Move(staging, dest);
            }
            catch { if (Directory.Exists(staging)) Directory.Delete(staging, true); throw; }
            Debug.Log("[MGA_PC] dump " + dest);
            return dest;
        }
    }
}

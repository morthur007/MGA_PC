// SPDX-License-Identifier: MPL-2.0
using System;
using System.Linq;
using UnityEngine;

namespace MGA_PC.KSP
{
    public sealed partial class FlightHarness
    {
        sealed class ApplyFlight : IApplyFlight
        {
            readonly FlightHarness owner;
            readonly Vessel vessel;
            readonly bool adjust;
            readonly int initialCount;
            double epoch;
            StateVector frozen;

            internal ApplyFlight(FlightHarness owner, Vessel vessel, bool adjust, int initialCount)
            {
                this.owner = owner;
                this.vessel = vessel;
                this.adjust = adjust;
                this.initialCount = initialCount;
            }

            public bool IsCurrent(FlightPlan plan) =>
                owner.plan == plan && owner.Ship == vessel && vessel.patchedConicSolver != null;

            public ManeuverNode[] LiveNodes() => vessel.patchedConicSolver.maneuverNodes.Where(n=>!owner.nodes.IsProbe(n)).ToArray();

            public StageReport Freeze(FlightPlan plan, out double now)
            {
                ManeuverNodeAdapter.RequireRails(vessel);
                now = epoch = Planetarium.GetUniversalTime();
                owner.nodes.AlignFrame(plan);
                frozen = KspOrbitAdapter.At(vessel.orbit, now);
                var stage = owner.RefreshStage(now, true);
                Debug.Log(FormattableString.Invariant($"[MGA_PC] frozen UT={now:R} packed={vessel.packed} stage={stage?.Stage.ToString() ?? "none"} leg={stage?.LegIndex ?? -1}"));
                if (adjust)
                    Debug.Log(FormattableString.Invariant($"[MGA_PC] TCM/Resync beforeWarp={initialCount} packedCount={vessel.patchedConicSolver.maneuverNodes.Count} {stage?.Summary ?? "stage=none"}"));
                return stage;
            }

            public FlightPlan Refit(FlightPlan plan)
            {
                var seq = plan.departure.sequence.Select(name =>
                    KspBodySnapshot.Capture(FlightGlobals.Bodies.Single(b => b.bodyName == name), epoch)).ToArray();
                var children = plan.Brake == null ? null : FlightGlobals.Bodies.Where(b =>
                    b != null && b.orbit != null && b.referenceBody != null && b.referenceBody.bodyName == seq.Last().Name && b != b.referenceBody)
                    .Select(b => KspBodySnapshot.Capture(b, epoch)).ToArray();
                long start = Search.SearchPerf.Now;
                var revised = Search.SelectedRoute.Refit(plan, seq, frozen, children, line => Debug.Log("[MGA_PC] " + line));
                owner.refit = Json.Number(revised.gateCResidual);
                Debug.Log(FormattableString.Invariant($"[MGA_PC] selectedRefit residual={revised.gateCResidual:R} refitMs={Search.SearchPerf.Ms(Search.SearchPerf.Now - start):F2}"));
                return revised;
            }

            public void Adopt(FlightPlan revised)
            {
                var previous = owner.plan;
                owner.plan = revised;
                if (owner.confirmAdjustment == previous) owner.confirmAdjustment = revised;
                var results = owner.cachedResults;
                if (results != null)
                    for (int i = 0; i < results.Length; i++)
                        if (results[i] == previous) results[i] = revised;
                if (owner.job != null)
                    foreach (var row in owner.job.Results)
                        if (row.Plan == previous) row.Plan = revised;
                owner.InvalidateCards();
            }

            public bool TryUpdate(FlightPlan original, FlightPlan revised, double threshold)
            {
                var chain = owner.nodes;
                if (vessel.patchedConicSolver.maneuverNodes.Count == 0 || !chain.Active(original) ||
                    chain.Schedule == null || chain.Schedule.Length == 0 || chain.Schedule[0].kind != "Ejection")
                    return false;
                try
                {
                    chain.UpdateDeparture(original, revised, threshold);
                    return true;
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[MGA_PC] pre-ejection update fallback to rebuild: " + e.Message);
                    return false;
                }
            }

            public void Reconcile(FlightPlan plan, StageReport stage, double threshold, double limit, int patches) =>
                owner.lastReconcile = owner.nodes.Reconcile(plan, stage, threshold, limit, true, patches);
            public void Refresh() => owner.RefreshStage(Planetarium.GetUniversalTime(), true);
            public void Adjust(FlightPlan plan, double threshold) => owner.nodes.Adjust(plan, threshold, true);
            public void CheckDeparture(FlightPlan plan, double now) =>
                plan.departure.Check(vessel.vesselName, vessel.mainBody.bodyName, vessel.mainBody.referenceBody.bodyName,
                    now, vessel.mainBody.gravParameter, vessel.mainBody.sphereOfInfluence);
            public void Clear(ManeuverNode[] nodes)
            {
                owner.nodes.Stop();
                foreach (var node in nodes)
                    if (node != null) node.RemoveSelf();
            }
            public void Insert(FlightPlan plan, bool all, bool correction, double threshold) =>
                owner.nodes.Apply(plan, all, correction, threshold);
        }
    }
}

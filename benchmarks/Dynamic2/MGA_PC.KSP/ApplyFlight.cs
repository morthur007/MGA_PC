// SPDX-License-Identifier: MPL-2.0
using System;
using System.Linq;
using UnityEngine;

namespace MGA_PC.KSP
{
    public sealed partial class FlightHarness
    {
        FlightPlan synchronizationOffer, synchronizationRequest;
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
                bool retry=owner.synchronizationRequest==plan;
                owner.synchronizationRequest=owner.synchronizationOffer=null;
                var tree=new Search.Hierarchy();
                foreach(var b in FlightGlobals.Bodies){
                    if(b==null||b.orbit==null||b.referenceBody==null||b.referenceBody==b)continue;
                    var parent=b.referenceBody.bodyName;
                    if(parent==plan.departure.parent||plan.departure.sequence.Contains(parent))
                        tree.Add(parent,KspBodySnapshot.Capture(b,epoch));
                }
                var d=plan.departure;
                double dr=double.NaN,dv=double.NaN;
                if(KeplerPropagator.Propagate(frozen,seq[0].Mu,d.ut-epoch,out var projected)==SolverStatus.Success){
                    dr=(projected.R-EjectionPlan.Read(d.position)).Norm;
                    dv=(projected.V-EjectionPlan.Read(d.velocity)).Norm;
                }
                Debug.Log(FormattableString.Invariant($"[MGA_PC] refit version={plan.searchVersion} phase={plan.searchPhase} seed={plan.returnSeed} launchDr={dr:R} launchDv={dv:R} sync={retry} r=({frozen.R.X:R},{frozen.R.Y:R},{frozen.R.Z:R}) v=({frozen.V.X:R},{frozen.V.Y:R},{frozen.V.Z:R})"));
                FlightPlan revised;
                try{
                    revised=Search.SelectedRoute.Refit(plan,seq,frozen,children,line=>Debug.Log("[MGA_PC] "+line),retry,tree);
                }catch(Search.RefitFailure e) when(!retry && e.Field=="Moon.Brake" && plan.resonantPair>0 && (dr>1||dv>1e-5)){
                    owner.synchronizationOffer=plan;
                    throw;
                }
                if(retry && revised.departure.total>plan.departure.total+1)
                    throw new InvalidOperationException(MgaLoc.T("A ressincronização aumentou o custo. Replaneje antes de aplicar."));
                Debug.Log(FormattableString.Invariant($"[MGA_PC] verified version={revised.searchVersion} seed={revised.returnSeed} total={revised.departure.total:R} launch={revised.departure.ut:R} lunarUT={revised.Brake?.EntryUT:R}"));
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

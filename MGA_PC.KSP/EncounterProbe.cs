// SPDX-License-Identifier: MPL-2.0
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace MGA_PC.KSP
{
    [Serializable]
    internal sealed class ProbeMark
    {
        public string body, target;
        public bool keep;
        public int leg;
        public double ut, entry;
        [NonSerialized] public ManeuverNode node;
        public bool Matches(ManeuverNode n) => n != null && n.UT == ut && n.DeltaV.magnitude == 0 &&
            n.patch?.referenceBody?.bodyName == body;
    }

    internal sealed partial class NodeChain
    {
        static readonly double[] Positions = { .5, .75, .9, .25, .95 };
        static double Clock => System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency;
        readonly List<ProbeMark> probes = new List<ProbeMark>();
        ProbeMark pending, testingRemoval;
        ProbeMark[] beforeRemoval=Array.Empty<ProbeMark>();
        int tries, settle;
        double deadline, monitorAt, probeStart;
        bool monitor, duringFlight, singleStep;
        internal void SwitchingRoute(FlightPlan selected)
        {
            if (source!=null && !ReferenceEquals(source,selected) && !Busy) ClearProbes();
        }
        internal bool Probing => pending != null || testingRemoval != null;
        internal string Incomplete { get; private set; }
        internal bool HasProbes => probes.Count > 0;
        internal bool IsProbe(ManeuverNode n)
        {
            foreach (var p in probes)
                if (ReferenceEquals(n,p.node) && p.Matches(n)) return true;
            return false;
        }
        internal bool ImminentNode(ManeuverNode n,double now,float rate) =>
            n != null && !IsProbe(n) && WarpSession.Imminent(now,n.UT,rate);

        void TraceProbe(string action, ProbeMark p)
        {
            var solver=ship.patchedConicSolver;
            var type=solver.GetType();
            object Field(string key) => type.GetField(key,System.Reflection.BindingFlags.Public |
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.GetValue(solver) ?? "?";
            Debug.Log(FormattableString.Invariant($"[MGA_PC] probe {action} target={p.target} leg={p.leg} ut={p.ut:R} attempt={tries} patchLimit={Field("patchLimit")} maxTotalPatches={Field("maxTotalPatches")} count={solver.flightPlan.Count()}") +
                string.Concat(solver.flightPlan.Where(o=>o!=null).Select(o=>FormattableString.Invariant($"\n  {o.referenceBody?.bodyName} {o.StartUT:R}..{o.EndUT:R} {o.patchStartTransition}->{o.patchEndTransition} pe={o.PeR:R}"))));
        }
        bool RemoveProbe(ProbeMark p)
        {
            if (p==null || !probes.Contains(p)) return false;
            var solver=ship?.patchedConicSolver;
            if (solver==null || !solver.maneuverNodes.Contains(p.node) || !p.Matches(p.node))
            {
                probes.Remove(p);
                return false;
            }
            TraceProbe("before-remove",p);
            p.node.RemoveSelf();
            probes.Remove(p);
            TraceProbe("after-remove",p);
            return true;
        }
        void ClearProbes()
        {
            foreach (var p in probes.ToArray()) RemoveProbe(p);
            pending=testingRemoval=null;
            monitor=duringFlight=singleStep=false;
            deadline=monitorAt=0;
            Incomplete=null;
        }
        void Place(ProbeMark p)
        {
            var solver=ship.patchedConicSolver;
            if (solver.maneuverNodes.Any(other=>other!=null && Math.Abs(other.UT-p.ut)<1)) return;
            TraceProbe("before-add",p);
            ManeuverNodeAdapter.RequireRails(ship);
            var n=solver.AddManeuverNode(p.ut);
            p.node=n;
            probes.Add(p);
            n.DeltaV=default;
            solver.UpdateFlightPlan();
            TraceProbe("after-add",p);
            if (!p.Matches(n))
            {
                // Only roll back the exact object just returned by AddManeuverNode.
                if (n.UT==p.ut && n.DeltaV.magnitude==0 && solver.maneuverNodes.Contains(n)) n.RemoveSelf();
                probes.Remove(p);
                p.node=null;
            }
        }
        internal void CancelProbe()
        {
            if (Probing) ProbeFailure(MgaLoc.T("Sondagem cancelada."));
        }
        void ProbeFailure(string reason)
        {
            var p=pending ?? testingRemoval;
            if (pending!=null) RemoveProbe(pending);
            if (ship.packed && testingRemoval!=null && !probes.Contains(testingRemoval) &&
                testingRemoval.ut>Planetarium.GetUniversalTime()+10 && beforeRemoval.Any(mark=>Visible(mark)==null))
                Place(testingRemoval);
            pending=testingRemoval=null;
            monitor=chain=singleStep=false;
            blocked=true;
            frames=5;
            Incomplete=MgaLoc.Format("INCOMPLETO — confirme a passagem por {0} antes de continuar.",p?.target ?? "?") + " " + reason;
            Status+=" | "+Incomplete;
            Debug.LogWarning("[MGA_PC] "+Incomplete);
        }
        Orbit Visible(ProbeMark p)
        {
            double window=p.leg==0 ? source.Brake.MoonPeUT-p.entry : source.departure.epochs[p.leg]-p.entry;
            return Current(ship.patchedConicSolver.flightPlan).FirstOrDefault(o=>o.referenceBody?.bodyName==p.target &&
                o.patchStartTransition!=Orbit.PatchTransitionType.MANEUVER && Math.Abs(o.StartUT-p.entry)<=Math.Max(1,window));
        }
        // Only look ahead as far as the next real impulse. Later SOIs depend on that burn.
        IEnumerable<ProbeMark> Upcoming(double now,double until)
        {
            if (source.encounters==null || source.departure?.epochs==null) yield break;
            for (int i=0;i<source.encounters.Length;i++)
            {
                var e=source.encounters[i];
                if (e.ut<=now || e.ut>=until || i+1>=source.departure.epochs.Length) continue;
                var p=new ProbeMark{body=source.departure.parent,target=e.body,entry=e.ut,leg=i+1};
                yield return p;
            }
            var b=source.Brake;
            if (b!=null && b.EntryUT>now && b.EntryUT<until)
            {
                var p=new ProbeMark{body=b.Planet,target=b.Moon,entry=b.EntryUT};
                yield return p;
            }
        }
        void ValidateProbe(ProbeMark p,Orbit seen)
        {
            RequireSafe(seen);
            if (p.leg==0)
                LunarFlight.Corridor(Current(ship.patchedConicSolver.flightPlan),source.Brake,
                    source.Brake.AimUT,source.Brake.PeUT,true);
        }
        bool BeginProbe(double now,bool flight)
        {
            double until=flight || next>=scheduled.Length ? double.PositiveInfinity : scheduled[next].ut;
            var p=Upcoming(now,until).FirstOrDefault(mark=>Visible(mark)==null);
            if (p==null) return false;
            // A probe only splits the last known coast. Never jump over an unexpected SOI.
            var coast=Current(ship.patchedConicSolver.flightPlan).LastOrDefault(o=>o.StartUT<p.entry-1);
            if (coast?.referenceBody?.bodyName!=p.body)
            {
                if (!flight) return false; // Let the normal insertion report its specific error.
                pending=p;
                ProbeFailure(MgaLoc.T("Confira os trechos no mapa."));
                return true;
            }
            if (!flight) { VerifyOwned(); CheckGeneration(); }
            pending=p;
            duringFlight=flight;
            tries=settle=0;
            probeStart=Math.Max(now,coast.StartUT);
            if (deadline==0) deadline=Clock+6;
            return true;
        }
        void RefreshPrefix()
        {
            if (!duringFlight && owned.Count>0) { VerifyOwned(); RememberGeneration(); }
        }
        // A coast extrapolated through a not-yet-inserted flyby is not the
        // outgoing arc. Never defer the actual next encounter, an incidental
        // encounter, a single step or a monitor check during flight.
        internal static bool PendingCorrection(FlightPlan plan,FlightNode burn,string body,double start){
            if(burn?.kind!="Flyby" || plan?.encounters==null || plan.departure?.epochs==null ||
                start<=burn.ut)return false;
            int index=Array.FindIndex(plan.departure.epochs,t=>Math.Abs(t-burn.ut)<.001);
            if(index<1 || index>=plan.encounters.Length || plan.encounters[index-1].body!=burn.body)return false;
            for(int i=index;i<plan.encounters.Length&&i+1<plan.departure.epochs.Length;i++){
                var e=plan.encounters[i];
                if(e.body==body && Math.Abs(e.ut-start)<=plan.departure.epochs[i+1]-e.ut)return true;
            }
            return false;
        }
        void CheckProbeEncounters(ProbeMark probe)
        {
            // A single solver rebuild can expose several SOIs, even if the
            // intended target is still missing. Check actual entries in order.
            foreach (var patch in Current(ship.patchedConicSolver.flightPlan))
                if (patch.StartUT > probe.ut && patch.patchStartTransition == Orbit.PatchTransitionType.ENCOUNTER)
                {
                    var danger=UnsafePatch(patch);
                    if(danger==null)continue;
                    if(!duringFlight && !singleStep && All && chain && next<scheduled.Length &&
                        PendingCorrection(source,scheduled[next],patch.referenceBody.bodyName,patch.StartUT)){
                        Debug.LogWarning("[MGA_PC] provisional coast before "+scheduled[next].body+" correction: "+danger);
                        continue;
                    }
                    throw new InvalidOperationException(danger);
                }
        }
        void ProbeStep(double now)
        {
            if (testingRemoval!=null)
            {
                if (++settle<5 && Clock<deadline) return;
                var old=testingRemoval;
                CheckProbeEncounters(old);
                if (!probes.Contains(old) && old.ut>now+10 && beforeRemoval.Any(mark=>Visible(mark)==null))
                {
                    Place(old);
                    settle=0;
                    if (probes.Contains(old)) return;
                }
                foreach (var mark in beforeRemoval)
                {
                    var patch=Visible(mark);
                    if (patch==null) { ProbeFailure(MgaLoc.T("Confira os trechos no mapa.")); return; }
                    ValidateProbe(mark,patch);
                }
                TraceProbe("verified",old);
                if (duringFlight) deadline=0;
                RefreshPrefix();
                testingRemoval=null;
                return;
            }
            if (Clock>=deadline) { ProbeFailure(MgaLoc.T("Tempo de sondagem esgotado.")); return; }
            if (pending.node!=null)
            {
                if (++settle<5) return;
                TraceProbe("settled",pending);
                CheckProbeEncounters(pending);
                var seen=Visible(pending);
                if (seen!=null)
                {
                    ValidateProbe(pending,seen);
                    RefreshPrefix();
                    pending=null;
                    if (!duringFlight) frames=4;
                    else { monitorAt=0; deadline=0; }
                    return;
                }
                RemoveProbe(pending);
                pending.node=null;
            }
            while (tries<Positions.Length)
            {
                double begin=Math.Max(now+15,probeStart+1);
                double end=pending.entry-10;
                if (end<=begin) break;
                pending.ut=begin+(end-begin)*Positions[tries++];
                Place(pending);
                settle=0;
                if (pending.node!=null) return;
            }
            ProbeFailure(MgaLoc.T("Confira os trechos no mapa."));
        }
        bool TryRelease(double now)
        {
            foreach (var p in probes)
            {
                if (p.keep || !owned.Any(n=>n!=null && n.UT>p.entry && ship.patchedConicSolver.maneuverNodes.Contains(n))) continue;
                beforeRemoval=Upcoming(now,!duringFlight && chain && next<scheduled.Length?scheduled[next].ut:double.PositiveInfinity).Where(mark=>Visible(mark)!=null).ToArray();
                if (!beforeRemoval.Any(mark=>mark.leg==p.leg)) continue;
                testingRemoval=p;
                p.keep=true;
                settle=0;
                if (deadline==0) deadline=Clock+6;
                if (!RemoveProbe(p)) { testingRemoval=null; return false; }
                return true;
            }
            return false;
        }
        bool ServiceProbes(double now)
        {
            try
            {
                for (int i=probes.Count-1;i>=0;i--)
                {
                    var p=probes[i];
                    if (p.ut>now+10 && IsProbe(p.node) && ship.patchedConicSolver.maneuverNodes.Contains(p.node)) continue;
                    RemoveProbe(p);
                    if (p==pending) pending.node=null;
                    monitorAt=0;
                    if (!duringFlight && chain && !blocked) RefreshPrefix();
                }
                if (!ship.packed && Probing)
                {
                    ProbeFailure(MgaLoc.T("Aguarde o warp orbital antes de inserir nós."));
                    return true;
                }
                if (Probing) { ProbeStep(now); return true; }
                if (blocked || ManualEjection.Waiting) return false;
                if ((chain || singleStep) && frames==4)
                {
                    duringFlight=false;
                    if (TryRelease(now) || BeginProbe(now,false)) return true;
                    if (singleStep)
                    {
                        singleStep=false;
                        AddNext();
                        return true;
                    }
                }
                if (monitor && ship.packed && !RebindPending && frames>=5 && Clock>=monitorAt)
                {
                    monitorAt=Clock+1;
                    duringFlight=true;
                    if (TryRelease(now) || BeginProbe(now,true)) return true;
                }
                return false;
            }
            catch(Exception ex)
            {
                ProbeFailure(ex.Message);
                return true;
            }
        }
    }
}

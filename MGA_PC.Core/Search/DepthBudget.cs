// SPDX-License-Identifier: MPL-2.0
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using static System.Math;
namespace MGA_PC.Search
{
    internal static class DepthBudget
    {
        // Each prefix belongs to the already-filtered family. Keep the beam bounded
        // even if a catalog has dozens of possible assistants.
        sealed class Prefix
        {
            public BodySnapshot[] Path;
            public double Cost, Lower;
            public BodySnapshot Last => Path[Path.Length-1];
        }
        static double Energy(BodySnapshot a, BodySnapshot b)
        {
            double ratio=b.Axis/a.Axis;
            return Abs(Sqrt(2*ratio/(1+ratio))-1)*Sqrt(a.CentralMu/a.Axis);
        }
        static double Cost(BodySnapshot a, BodySnapshot b, BodySnapshot target)
        {
            // Circular reference impulses and the available turn at the arrival speed.
            double incoming=Energy(b,a), desired=Energy(b,target);
            double turn=1/(1+b.Safe*incoming*incoming/b.Mu);
            return Energy(a,b) + Abs(incoming-desired) - turn*Min(incoming,desired)
                - .15*Sqrt(2*b.Mu/b.Safe);
        }
        // Alternate the original energy order with a short-transfer order.
        // The log time ratio is dimensionless. Scale it by the local orbital
        // speed so changing system units or size does not bias the ordering.
        // Shared prefixes occupy one slot, and neither order is a hard cutoff.
        static IEnumerable<Prefix> Diverse(List<Prefix> paths, Func<Prefix,double> score,
            Func<Prefix,double> time, double reference, double speed)
        {
            var energy=paths.OrderBy(score).ToArray();
            var quick=paths.OrderBy(x=>score(x)+speed*Log(time(x)/reference)).ToArray();
            var seen=new HashSet<Prefix>();
            for(int i=0;i<energy.Length;i++)
            {
                if(seen.Add(energy[i])) yield return energy[i];
                if(seen.Add(quick[i])) yield return quick[i];
            }
        }
        public static List<BodySnapshot[]> Select(BodySnapshot from, BodySnapshot to,
            BodySnapshot[] via, int legs, int cap, double budget, SearchReport report,
            SearchPerf perf, CancellationToken token)
        {
            double speed=Sqrt(from.CentralMu/from.Axis);
            double MinLeg(BodySnapshot a, BodySnapshot b) =>
                MgaProblem.MinTime(a,b,MgaProblem.TransferScale(a,b));
            double reference=MinLeg(from,to);
            var groups=new List<Prefix>[legs];
            var beam=new List<Prefix>{new Prefix{Path=new[]{from}}};
            int width=Max(64,Min(512,cap)*2);
            var available=via.OrderBy(b=>b.Axis).ThenBy(b=>b.Name,StringComparer.Ordinal).ToArray();
            for(int depth=0;depth<legs;depth++)
            {
                token.ThrowIfCancellationRequested();
                groups[depth]=Diverse(beam,x=>x.Cost+Energy(x.Last,to)+Energy(to,x.Last),
                    x=>x.Lower+MinLeg(x.Last,to),reference,speed).ToList();
                if(depth+1==legs) break;
                var expanded=new List<Prefix>();
                foreach(var x in beam)
                {
                    token.ThrowIfCancellationRequested();
                    foreach(var b in available)
                    {
                        if(b.Name==x.Last.Name) continue;
                        double lower=x.Lower+MinLeg(x.Last,b);
                        var path=new BodySnapshot[x.Path.Length+1];
                        Array.Copy(x.Path,path,x.Path.Length);
                        path[path.Length-1]=b;
                        expanded.Add(new Prefix{Path=path,Lower=lower,Cost=x.Cost+Cost(x.Last,b,to)});
                    }
                }
                if(expanded.Count>width) report.Truncated=true;
                beam=expanded.Count>width
                    ? Diverse(expanded,x=>x.Cost,x=>x.Lower,reference,speed)
                        .OrderBy(x=>x.Lower>budget).Take(width).ToList()
                    : expanded.OrderBy(x=>x.Lower>budget).ThenBy(x=>x.Cost).ToList();
            }
            var pending=new List<BodySnapshot[]>();
            var cursor=new int[legs];
            // Round-robin scheduling, including the first wave of workers.
            // An infeasible prefix does not spend a depth's first viable slot.
            bool advance=true;
            while(advance && pending.Count<cap)
            {
                advance=false;
                for(int depth=0;depth<legs && pending.Count<cap;depth++)
                {
                    var g=groups[depth];
                    while(cursor[depth]<g.Count)
                    {
                        token.ThrowIfCancellationRequested();
                        advance=true;
                        var x=g[cursor[depth]++];
                        var path=x.Path.Concat(new[]{to}).ToArray();
                        report.Tried++;
                        if(x.Lower+MinLeg(x.Last,to)>budget)
                        {
                            perf.Pruned++;
                            perf.Finished++;
                            report.Reject(path,"budget");
                            if(report.Tried>=cap && pending.Count==0) {report.Truncated=true;return pending;}
                            continue;
                        }
                        pending.Add(path);
                        break;
                    }
                }
            }
            for(int i=0;i<legs;i++) if(cursor[i]<groups[i].Count) report.Truncated=true;
            return pending;
        }
    }
}

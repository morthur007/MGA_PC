// SPDX-License-Identifier: MPL-2.0
using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
namespace MGA_PC.Search {
    public static class Streams {
        public static bool Fits(BodySnapshot[] sequence,double seconds){
            double elapsed=0;
            for(int i=1;i<sequence.Length;i++){
                var a=sequence[i-1];var b=sequence[i];
                elapsed+=a.Name==b.Name ? Arrival.Period(b) : MgaProblem.MinTime(a,b,MgaProblem.TransferScale(a,b));
            }
            return elapsed<=seconds;
        }
        public static List<BodySnapshot[]> Initial(BodySnapshot from,BodySnapshot to,BodySnapshot[] via,int legs,double budget,CancellationToken ct) =>
            DepthBudget.Select(from,to,via.Where(Hierarchy.Useful).ToArray(),legs,32+Math.Max(0,legs-3)*6,budget,new SearchReport(),new SearchPerf{ByDepth=new int[legs]},ct);
        public static IEnumerable<BodySnapshot[]> Conventional(BodySnapshot from,BodySnapshot to,BodySnapshot[] via,int legs,CancellationToken ct){
            var options=via.Where(x=>x.Name!=to.Name&&Hierarchy.Useful(x)).OrderBy(x=>x.Axis).ThenBy(x=>x.Name,StringComparer.Ordinal).ToArray();
            var stack=new List<BodySnapshot>{from};
            IEnumerable<BodySnapshot[]> Expand(int left){
                ct.ThrowIfCancellationRequested();
                if(left==0){yield return stack.Concat(new[]{to}).ToArray();yield break;}
                foreach(var b in options){
                    if(b.Name==stack.Last().Name)continue;
                    stack.Add(b);
                    foreach(var seq in Expand(left-1))yield return seq;
                    stack.RemoveAt(stack.Count-1);
                }
            }
            for(int d=0;d<legs;d++)foreach(var seq in Expand(d))yield return seq;
        }
        public static IEnumerable<BodySnapshot[]> Returns(BodySnapshot from,BodySnapshot to,BodySnapshot[] via,int legs,CancellationToken token)=>
            ReturnQueue.Sequences(from,to,via,legs).OrderBy(x=>{token.ThrowIfCancellationRequested();return ReturnQueue.Priority(x);});
        public static OrderedSearch Order(BodySnapshot[] seq,int i,int workers) =>
            // Preserve the product's eight logical seed lanes even on a single physical worker.
            new OrderedSearch(seq,false){QueuedSeed=OrderedSearch.Seed(i%8,i/8)};
    }
}

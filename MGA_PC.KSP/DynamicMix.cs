// SPDX-License-Identifier: MPL-2.0
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using MGA_PC.Search;
namespace MGA_PC.KSP {
 internal sealed partial class PlanningJob {
  internal sealed partial class Stream {
    int deepCount,retryCount,dsmCount,initialCount;
    double coverageStart;
    // Work credits per logical cycle. No physical worker owns a lane.
    internal static readonly int[] Weights={4,2,1,1};
    sealed class Unit {
        internal Path path;
        internal Action run,commit;
        internal int lane;
        internal double seconds;
    }
    void Mix(Path[] initial,Path[] coverage,CancellationToken ct){
        var all=initial.Concat(coverage).ToArray();
        var byKey=all.ToDictionary(x=>x.key);
        foreach(var p in all)p.board=new Path(p.seq,p.pair){best=p.best};
        var queues=Weights.Select(w=>new LinkedList<Unit>()).ToArray();
        // One record admits a complete set of legs for a particular parent.
        // Optional descendants publish solely to board, so they cannot seed themselves.
        var saved=new HashSet<string>();
        // A ready failure with a finite point-model solution precedes unscored failures.
        double Promise(Path p){
            if(p.best!=null)return p.best.Cost;
            if(p.misses==null)return double.PositiveInfinity;
            return Math.Min(p.misses[0]?.cost??double.PositiveInfinity,p.misses[1]?.cost??double.PositiveInfinity);
        }
        var waiting=new List<Path>();
        int pending=all.Length,turn=0;
        var cycle=Weights.SelectMany((w,i)=>Enumerable.Range(0,w).Select(j=>new{lane=i,at=(double)j/w})).OrderBy(x=>x.at).Select(x=>x.lane).ToArray();
        void Add(int lane,Path p,Action run,Action commit=null){
            queues[lane].AddLast(new Unit{lane=lane,path=p,run=run,commit=commit});
        }
        void Optimize(Path p,bool leader){
            var entry=p.best;
            if(entry==null && p.misses==null)return;
            var plan=entry?.Row.Plan;
            if(!job.Vessel.HasValue)return;
            Path Fork()=>new Path(p.seq,p.pair){best=entry,board=p.board,misses=p.misses?.ToArray()};
            string key=p.key+"|"+entry?.Version;
            if(leader && Policy==2 && plan?.seed?.Length==p.seq.Length && saved.Add("X"+key)){
                var local=Fork();
                Add(1,p,()=>{
#if MGA_TEST
                    if(Trace!=null)Track($"EXTRA {p.key} {entry.Version}");
#endif
                    RefineLeader(local,entry,ct);
                });
            }
            if(!job.Dsm)return;
            if(!p.pair){
                if(leader && saved.Add("V"+p.key)){
                    var local=Fork();
                    Add(3,p,()=>Evaluate(local,6,48,ct,false,"Econv"));
                }
                return;
            }
            int pair=new OrderedSearch(p.seq,false).PairIndex;
            for(int year=1;year<=2;year++){
                bool parent=plan?.returnYears==year;
                var miss=p.misses?[year-1];
                if(!parent && miss==null)continue;
                var source=parent ? entry.Version+"."+plan.returnBranch :
                    "miss."+miss.seed+"."+string.Join(",",miss.x.Select(v=>v.ToString("R",System.Globalization.CultureInfo.InvariantCulture)));
                string id=p.key+"|"+year+"|"+source;
                if(!saved.Add(id))continue;
                int y=year;
                string version=parent?entry.Version:"m"+saved.Count;
                for(int l=0;l<p.seq.Length-1;l++){
                    if(l==pair&&!parent)continue;
                    var local=Fork();int leg=l;
                    Add(3,p,()=>{
#if MGA_TEST
                        if(Trace!=null)Track($"SEED {p.key} {version} {y} {leg} {(leg==pair?"inside":leg<pair?"before":"after")} {(leader?"advanced":"regular")}");
#endif
                        Deepen(local,ct,y,leg,"."+version);
                    });
                }
            }
        }
        void Retry(Path p,int attempt=-1){
            if(!p.pair){
                Add(2,p,()=>Evaluate(p,5,96,ct,false,"D"),()=>Optimize(p,false));
                return;
            }
            if(attempt<0)attempt=(!p.Early && p.best==null)?2:32;
            Add(2,p,()=>Evaluate(p,attempt,attempt<32?64:96,ct,false,"D"),()=>{
                if(attempt==33)Optimize(p,false);
                else Retry(p,attempt==3 && p.best==null?32:attempt+1);
            });
        }
        void CompleteC(Path p){
            p.afterC=p.best;
            if(p.Early||p.best==null||p.best.Cost>=p.prior)Retry(p);
            else waiting.Add(p);
            if(--pending==0){
                double fifth=all.Where(v=>v.afterC!=null).Select(v=>v.afterC.Cost).OrderBy(c=>c)
                    .Skip(4).DefaultIfEmpty(double.PositiveInfinity).First();
                foreach(var w in waiting)if(w.best.Cost>=fifth)Retry(w);else Optimize(w,false);
            }
        }
        void Deep(Path p){
            if(!p.pair)Add(1,p,()=>Evaluate(p,4,48,ct,false,"C"),()=>CompleteC(p));
            else{
                int j=p.nextAttempt++;
                Add(1,p,()=>Evaluate(p,j,64,ct,false,"C"),()=>{
                    if(p.nextAttempt<32)Deep(p);else CompleteC(p);
                });
            }
        }
        void Ready(Path p){
            if(p.best!=null && !p.Early){p.prior=p.best.Cost;Deep(p);}
            else CompleteC(p);
        }
        coverageStart=SearchSeconds;
        initialCount=initial.Length;
        Begin("M",coverage);
        foreach(var p in initial)Ready(p);
        foreach(var p in coverage){
            Add(0,p,()=>{
                Evaluate(p,0,p.pair?64:16,ct,false,"B");
                if(p.pair)Evaluate(p,1,64,ct,false,"B");
            },()=>Ready(p));
        }
        // Only the coordinator admits tasks, at fixed barriers. Publication stays live.
        while(true){
            ct.ThrowIfCancellationRequested();
            var top=current.Rows.Take(5).Select(e=>byKey[e.Key]).ToArray();
            foreach(var p in top)Optimize(p,true);
            var batch=new List<Unit>();
            while(batch.Count<16){
                int tries=0;
                while(tries<cycle.Length && queues[cycle[turn]].Count==0){turn=(turn+1)%cycle.Length;tries++;}
                if(tries==cycle.Length)break;
                int lane=cycle[turn];turn=(turn+1)%cycle.Length;
                var list=queues[lane];var take=list.First;
                if(lane!=0)foreach(var p in top){
                    var it=list.First;
                    while(it!=null && it.Value.path!=p)it=it.Next;
                    if(it!=null){take=it;break;}
                }
                if(Policy==1 && lane!=0 && queues[0].Count>0 &&
                    (lane==2 || !top.Contains(take.Value.path))){
                    list=queues[0];take=list.First;
                }else if(lane==2 && !top.Contains(take.Value.path)){
                    double score=Promise(take.Value.path);
                    for(var it=take.Next;it!=null;it=it.Next){
                        double better=Promise(it.Value.path);
                        if(better<score){score=better;take=it;}
                    }
                }
                batch.Add(take.Value);list.Remove(take);
            }
            if(batch.Count==0)break;
            Dispatch(batch.Count,i=>{
                var w=batch[i];double start=SearchSeconds;
#if MGA_TEST
                if(Trace!=null)Track($"I {"BCDE"[w.lane]} {w.path.key}");
#endif
                w.run();w.seconds=SearchSeconds-start;
#if MGA_TEST
                if(Trace!=null)Track($"Q {"BCDE"[w.lane]} {w.seconds:F6} {w.path.key}");
#endif
                if(w.lane==0)Finish(w.path,w.seconds);
                if(w.lane==1)Interlocked.Increment(ref deepCount);
                if(w.lane==2)Interlocked.Increment(ref retryCount);
            },ct);
            foreach(var w in batch)w.commit?.Invoke();
            lock(gate)UpdateProgress();
        }
    }
    void RefineLeader(Path p,Entry entry,CancellationToken ct){
        var plan=entry.Row.Plan;
        var seq=p.seq;
        var problem=new MgaProblem(seq,p.pair&&job.AutomaticBudget?new OrderedSearch(seq,false).Budget:job.Budget,
            altitudeMeters:seq.Select(job.Height).ToArray(),capture:job.Capture,vessel:job.Vessel,
            apoapsis:job.Apo,t0:job.Start,launchWindow:job.Width);
        if(p.pair)problem.SetReturn(plan.resonantPair,plan.returnYears);
        var center=plan.seed;var solution=plan.returnSolution;
        for(int i=0;i<36;i++){
            ct.ThrowIfCancellationRequested();
            var x=(double[])center.Clone();int j=i/2%2;
            x[j]+=(i%2==0?-1:1)*Math.Pow(2,5-i/4);
            if(x[j]<problem.Lower[j]||x[j]>problem.Upper[j])continue;
            var tr=p.pair?ResonantReturn.Close(problem,x,job.Catalog,ct,solution):
                TrajectoryRefiner.Refine(problem,x,catalog:job.Catalog,token:ct,windowSeconds:3000);
            if(tr.Status!=SolverStatus.Success || p.pair&&tr.Branch!=plan.returnBranch)continue;
            var hit=new RouteHit(seq,tr,tr.DeltaV,plan.returnSeed,x);
            if(job.Tree!=null){
                hit.SecondaryMoonEncounters=LunarPolicy.Scan(seq,tr,job.Tree,ct);
                if(hit.SecondaryMoonEncounters.Count!=0)continue;
            }
            var copy=job.Fork();copy.Add(seq,tr,hit);
            if(copy.Results.Count==0)continue;
            copy.Polish(ct);
            var candidate=new Entry(copy.Results[0],p.key,"X."+entry.Version+"."+i);
            candidate.Row.Plan.searchVersion=candidate.Version;candidate.Row.Plan.searchPhase="C";
            if(candidate.Cost>=p.best.Cost)continue;
            Publish(p,candidate,ct);
            if(p.best==candidate){center=x;solution=tr.Solution;}
        }
    }
  }
 }
}

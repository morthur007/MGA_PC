using MGA_PC.Search;
using System.Diagnostics;
using static System.Math;
namespace MGA_PC;
static partial class Study {
    // A region fixes a suffix. Prefix choices are disjoint even when
    // the final leg, launch time or sequence is shared by many paths.
    sealed class Region:IComparable<Region>{
        public Link edge;
        public Region tail;
        public double suffix;
        public long serial;
        public double Bound=>suffix+edge.w;
        public int CompareTo(Region o){
            int c=Bound.CompareTo(o.Bound);
            return c!=0?c:serial.CompareTo(o.serial);
        }
    }
    sealed class Work {
        public PathSeed seed; public string name,basin;public Check check;
    }
    static Work Recover(Region r){
        var bs=new List<BodySnapshot>{job.From};
        var x=new List<double>{r.edge.from.t};
        var dates=new List<long>{(long)Round((r.edge.from.t-job.Start)/step[start]/4)};
        double arrival=0;
        for(var p=r;p!=null;p=p.tail){
            var e=p.edge;
            if(e.to.t-x[0]>job.Budget)return null;
            var b=bodies[e.to.b];
            double dt=e.to.t-e.from.t;
            double scale=MgaProblem.TransferScale(bodies[e.from.b],b);
            double hi=1.85*scale;
            if(bs.Contains(b))hi=Max(hi,1.95*Arrival.Period(b));
            if(dt<MgaProblem.MinTime(bodies[e.from.b],b,scale)||dt>hi)return null;
            x.Add(dt);bs.Add(b);arrival=e.land;
            dates.Add((long)Round((e.to.t-job.Start)/step[e.to.b]/4));
        }
        var seq=bs.ToArray();string name=Name(seq);
        return new Work{name=name,basin=name+"/"+string.Join("-",dates),seed=new PathSeed{
            L=r.Bound,x=x.ToArray(),seq=seq,departure=r.edge.w,arrival=arrival}};
    }
    static void Enumerate(string[] args,double cap){
        bool tiny=args[0]=="tiny";Cascade.Exhaustive=false;
        var sw=Stopwatch.StartNew();
        var heap=new SortedSet<Region>();long serial=0;
        foreach(var l in finals)heap.Add(new Region{edge=l,suffix=l.land,serial=serial++});
        var winners=new Dictionary<string,Check>();
        var seen=new HashSet<string>();var failed=new HashSet<string>();
        var later=new Queue<Work>();
        double fifth=Inf,refine=0,brake=0;
        long visits=0,invalid=0,delayed=0,rejected=0,solves=0,brakes=0;
        var smallLog=new Dictionary<string,double>();
        string Key(Work w)=>w.name+"/"+string.Join(",",w.seed.x.Select(x=>x.ToString("R")));
        double Limit()=>tiny?cap:Min(cap,fifth+150);
        Work Next(){
            while(heap.Count>0&&heap.Min.Bound<=Limit()){
                var r=heap.Min;heap.Remove(r);visits++;
                var e=r.edge;
                if(e.prior==null){
                    var candidate=Recover(r);
                    if(candidate==null){invalid++;continue;}
                    if(!seen.Add(candidate.basin)){later.Enqueue(candidate);delayed++;continue;}
                    return candidate;
                }
                foreach(var pred in e.prior){
                    if(pred.w+r.suffix>Limit())break;
                    double g=Gap(pred.p,e.q);
                    if(g<Inf&&pred.w+g+r.suffix<=Limit())
                        heap.Add(new Region{edge=pred,tail=r,suffix=g+r.suffix,serial=serial++});
                }
            }
            while(later.Count>0){
                var candidate=later.Dequeue();
                if(!tiny&&candidate.seed.L>(failed.Contains(candidate.basin)?fifth:Limit())){rejected++;continue;}
                return candidate;
            }
            return null;
        }
        var batch=new List<Work>();
        for(;;){
            Meter.Batch++;batch.Clear();
            for(int i=0;i<32;i++){var w=Next();if(w==null)break;batch.Add(w);}
            if(batch.Count==0)break;
            var clock=Stopwatch.StartNew();
            Parallel.ForEach(batch,parallel,w=>w.check=Replay(w.seed,args));
            refine+=clock.Elapsed.TotalSeconds;clock.Restart();
            if(!tiny)foreach(var w in batch)w.check.upper=winners.TryGetValue(w.name,out var validated)?Min(fifth,validated.final):fifth;
            Parallel.ForEach(batch,parallel,w=>{w.check.Finish();w.check.Finish=null;});
            brake+=clock.Elapsed.TotalSeconds;Audit.lunar+=clock.Elapsed.TotalSeconds;
            foreach(var w in batch){
                w.check.cascade?.Publish(w.check.chosen);
                if(w.check.trace!=null)Console.WriteLine("TRACE "+w.check.trace);
                solves++;
                if(w.check.incidental)failed.Add(w.basin);
                if(tiny)smallLog.Add(Key(w),w.check.final);
                if(w.check.final<Inf){
                    brakes++;
                    if(!winners.TryGetValue(w.name,out var old)||old.final>w.check.final)winners[w.name]=w.check;
                }
                Console.WriteLine("TRY "+w.check.line);
            }
            if(winners.Count>=5)fifth=winners.Values.Select(c=>c.final).OrderBy(x=>x).ElementAt(4);
            Console.WriteLine($"PROGRESS {solves} J5={fifth:R} waiting={later.Count} heap={heap.Count} next={heap.Min?.Bound}");
            Console.Out.Flush();
        }
        Console.WriteLine($"QUEUE visited={visits} invalid={invalid} basins={seen.Count} deferred={delayed} above={rejected} tries={solves} brakes={brakes} count={winners.Count} fifth={fifth:R} cap={cap}");
        Console.WriteLine($"TIME queue={sw.Elapsed.TotalSeconds:F4} refine={refine:F4} brake={brake:F4}");
        foreach(var result in winners.OrderBy(x=>x.Value.final).ThenBy(x=>x.Key,StringComparer.Ordinal))Console.WriteLine("BEST "+result.Value.line);
        if(args[0]=="full"&&winners.Count>0){
            var local=(string[])args.Clone();local[0]="local";
            Local(local,"BEST "+winners.OrderBy(x=>x.Value.final).ThenBy(x=>x.Key,StringComparer.Ordinal).First().Value.line);
        }
        if(tiny){Cascade.Exhaustive=true;Brute(args,cap,smallLog);}
        Console.WriteLine($"GridSearchExhausted={tiny&&double.IsInfinity(cap)&&unknown==0} BoundedGridExhausted={tiny&&unknown==0} ContinuousBoundsCertified=false coveredMargin={fifth+150<=cap}");
    }
    static void Brute(string[] args,double cap,Dictionary<string,double> seen){
        long count=0,checks=0;
        var path=new List<Node>();
        void Visit(Node n,End incoming,double score,double launch){
            if(path.Count>5)return;
            for(int b=0;b<N;b++){
                if(n.b==b||path.Count==5&&b!=goal)continue;
                double scale=MgaProblem.TransferScale(bodies[n.b],bodies[b]);
                double upper=1.85*scale;
                if(path.Any(o=>o.b==b))upper=Max(upper,1.95*Arrival.Period(bodies[b]));
                foreach(var dest in calendar[b]){
                    double dt=dest.t-n.t;
                    if(dt>upper||dest.t-launch>job.Budget)break;
                    if(!dest.enabled)continue;
                    if(dt<MgaProblem.MinTime(bodies[n.b],bodies[b],scale))continue;
                    checks++;
                    if(LambertIzzo.Single(n.state.R,dest.state.R,bodies[n.b].CentralMu,dt,out var arc)!=SolverStatus.Success)continue;
                    var v=arc.V0-n.state.V;var u=arc.V1-dest.state.V;
                    double w=score+(path.Count==1?parking.Estimate(v).DeltaV:Gap(incoming,new End(v,n.b)));
                    if(w==Inf||w>cap)continue;
                    path.Add(dest);
                    if(b!=goal)Visit(dest,new End(u,b),w,launch);
                    else if(w+Energy(u.Norm)<=cap){
                        count++;
                        var seq=path.Select(z=>bodies[z.b]).ToArray();
                        var x=path.Select((z,i)=>i==0?z.t:z.t-path[i-1].t).ToArray();
                        var trial=Replay(new PathSeed{seq=seq,x=x},args);trial.Finish();
                        string key=Name(seq)+"/"+string.Join(",",x.Select(t=>t.ToString("R")));
                        if(!seen.TryGetValue(key,out double expected)||trial.final!=expected)throw new Exception("Mismatch "+key);
                        seen.Remove(key);
                    }
                    path.RemoveAt(path.Count-1);
                }
            }
        }
        foreach(var root in calendar[start])if(root.enabled&&root.t<=job.Start+job.Width){
            path.Add(root);Visit(root,default,0,root.t);path.Clear();
        }
        if(seen.Count!=0)throw new Exception("Missing brute paths");
        Console.WriteLine($"BRUTE {checks} checks {count} paths 0 mismatches");
    }
}

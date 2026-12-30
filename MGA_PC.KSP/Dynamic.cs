// SPDX-License-Identifier: MPL-2.0
using System;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using MGA_PC.Search;
namespace MGA_PC.KSP {
 internal sealed partial class PlanningJob {
    internal PlanningJob Fork(){
        var copy=(PlanningJob)MemberwiseClone();
        copy.Results=new List<Result>();copy.Perf=new SearchPerf();copy.Workers=1;
        return copy;
    }
    internal sealed class Entry {
        public readonly Result Row;
        public readonly string Key,Version;
        public readonly double Cost;
        public Entry(Result row,string key,string version){
            Row=row;Key=key;Version=version;
            var p=row.Plan;
            Cost=p==null?row.Path.DeltaV+row.ParkingExtra:p.nodes.Sum(n=>EjectionPlan.Read(n.burn).Norm);
            if(p!=null&&!p.nodes.Any(n=>n.kind=="Circularize")){
                Cost+=p.ParkingCost(p.Brake);
                if(p.Brake!=null&&p.captureApo<=0&&p.CircleRadius==0)Cost+=p.Brake.PostCaptureCircularizationDv;
            }
        }
    }
    internal sealed partial class Stream {
#if MGA_TEST
        internal int Policy {get;set;} = 2;
#else
        static int Policy => 2;
#endif
#if MGA_TEST
        internal Action<string> Trace {get;set;}
#endif
#if MGA_TEST
        void Track(string line) => Trace?.Invoke($"{clock.Elapsed.TotalSeconds:F6} {line}");
#endif

        internal sealed class Path {
            public BodySnapshot[] seq;
            public string key;
            public bool pair;
            public long attempts;
            public int closed;
            public double started;
            public bool Early;
            public Entry best;
            internal Path board;
            internal Entry afterC;
            public sealed class Miss {
                public int seed;
                public double[] x;
                public double cost;
            }
            public Miss[] misses;
            public void Record(double[] x,int seed,int years,double cost){
                lock(this){
                    if(misses==null)misses=new Miss[2];
                    var old=misses[years-1];
                    if(old==null || cost<old.cost || cost==old.cost && seed<old.seed)
                        misses[years-1]=new Miss{seed=seed,cost=cost,x=(double[])x.Clone()};
                }
            }
            public double prior;
            public int nextAttempt=2;

            public int Family=>seq.Length*2+(pair?1:0);
            public Path(BodySnapshot[] s,bool resonant){
                seq=s;key=string.Concat(s.Select(b=>b.Name.Length+"#"+b.Name));pair=resonant;
            }
        }
        readonly object gate=new object();
        readonly PlanningJob job;
        readonly Stopwatch clock=new Stopwatch();
        // One winner per path. Publish sorted immutable arrays with a single pass,
        // without sorting or taking a lock on the consumer.
        static int Compare(Entry x,Entry y){
            int cmp=x.Cost.CompareTo(y.Cost);
            return cmp!=0?cmp:string.CompareOrdinal(x.Key,y.Key);
        }
        void Insert(Entry value,Entry previous){
            var old=current.Rows;
            var rows=new Entry[old.Length+(previous==null?1:0)];
            int at=0;
            bool inserted=false;
            foreach(var e in old){
                if(e==previous)continue;
                if(!inserted&&Compare(value,e)<0){rows[at++]=value;inserted=true;}
                rows[at++]=e;
            }
            if(!inserted)rows[at]=value;
            current=new View(rows,++revision);
        }
        readonly CancellationTokenSource stop=new CancellationTokenSource();
        readonly Dictionary<int,int> remaining=new Dictionary<int,int>(), samples=new Dictionary<int,int>();
        readonly Dictionary<int,double> elapsed=new Dictionary<int,double>();
        bool frozen,closed;
        int revision,done,total;
        string phase="A";
        double last=-1,gain,best=double.PositiveInfinity;
        readonly int workers;
        public Stream(PlanningJob input){
            job=input;
            workers=Math.Max(1,Math.Min(WorkerPolicy.Available,input.Workers));
            ActiveWorkers=workers;
        }
        // Only the concurrency budget changes. Work identities and seed lanes never change.
        int active;
        public int ActiveWorkers {
            get => Volatile.Read(ref active);
            set => Volatile.Write(ref active,Math.Max(1,Math.Min(workers,value)));
        }
#if MGA_TEST
        public Action<string> Detail { get;set; }
#endif

        public sealed class View {
            public readonly Entry[] Rows;
            public readonly int Revision;
            public View(Entry[] values,int id){
                Rows=values;Revision=id;
            }
        }
        // A reader requests a sorted view. Sorting runs only on a worker.
        volatile View current=new View(new Entry[0],0);
        public View Current => current;
        public void Halt(bool keep){
            lock(gate){
                frozen=true;UpdateProgress();
                if(!keep){revision++;current=new View(new Entry[0],revision);}
                if(!closed)stop.Cancel();
            }
        }
        static readonly string[] English={"Initial routes","Coverage","Deepening","Second chance","Resonant DSM"};
        static readonly string[] Portuguese={"Rotas iniciais","Cobertura","Aprofundamento","Segunda chance","DSM ressonante"};
        sealed class Progress {
            internal string phase;
            internal int done,total;
            internal double last,gain,eta,stamp;
            internal bool ended,stopped;
        }
        public string PhaseName=>progress.phase;
        public double SearchSeconds=>clock.Elapsed.TotalSeconds;
        volatile Progress progress=new Progress{phase="A",eta=-1,last=-1};
        sealed class Caption {
            internal readonly string Pt,En;
            internal Caption(string pt,string en){Pt=pt;En=en;}
        }
        volatile Caption caption=new Caption("Estimando...","Estimating...");
        double nextCaption;
        void UpdateProgress(){
            double eta=0;
            foreach(var x in remaining)if(x.Value>0){
                if(!samples.TryGetValue(x.Key,out var n)||n<2){eta=-1;break;}
                eta+=elapsed[x.Key]*x.Value/n;
            }
            // Measured effective coverage parallelism includes time spent on other queues.
            double capacity=Math.Max(1,Math.Min(total-done,ActiveWorkers));
            if(phase=="M" && done>0 && done<total){
                double spent=clock.Elapsed.TotalSeconds-coverageStart;
                if(spent>0)capacity=Math.Max(.001,Math.Min(capacity,elapsed.Values.Sum()/spent));
            }
            progress=new Progress{phase=phase,done=done,total=total,last=last,gain=gain,
                eta=eta<0?-1:eta/capacity,stamp=clock.Elapsed.TotalSeconds,
                ended=closed,stopped=frozen};
            var v=progress;
            if(!closed&&!frozen&&(phase=="M"||done!=0&&done!=total)&&v.stamp<nextCaption)return;
            nextCaption=v.stamp+.2;
            caption=new Caption(Format(v,false),Format(v,true));
        }
        public string Status(bool en){
            var c=caption;
            return en?c.En:c.Pt;
        }
        string Format(Progress v,bool en){
            if(v.phase!="M"&&(v.ended||v.stopped))return v.stopped?(en?"Stopped":"Busca interrompida"):(en?"Search complete":"Busca concluída");
            var now=clock.Elapsed.TotalSeconds;
            var titles=en?English:Portuguese;
            var text=v.phase=="M"?
                (en?"Coverage ":"Cobertura ")+(initialCount+v.done)+"/"+(initialCount+v.total)+(v.done==v.total?"":" · "+(v.eta<0?(en?"Estimating...":"Estimando..."):"~"+Math.Ceiling(v.eta)+" s"))+
                (en?"\nDeepening ":"\nAprofundamentos ")+deepCount+(en?" · Retries ":" · Recuperações ")+retryCount+" · DSM "+dsmCount :
                v.phase+" · "+titles[v.phase[0]-'A']+" · "+v.done+(en?" of ":" de ")+v.total+(en?" sequences · ":" sequências · ")+
                (v.eta<0?(en?"Estimating...":"Estimando..."):"~"+Math.Max(1,Math.Ceiling(v.eta-now+v.stamp))+" s");
            if(v.last>=0)text+=(v.phase=="M"?"\n":"")+string.Format(en?" · last improvement {0:F0} s ago: −{1:F1} m/s":" · última melhoria há {0:F0} s: −{1:F1} m/s",now-v.last,v.gain);
            if(v.phase=="B")text+=en?" · Worth waiting: some sequences remain untested":" · Vale esperar: há rotas ainda não testadas";
            if(v.phase=="C"||v.phase=="D")text+=en?" · Further improvements are possible":" · Ainda podem surgir melhorias";
            if(v.phase=="M" && (v.ended||v.stopped))
                text=(v.stopped?(en?"Stopped":"Busca interrompida"):(en?"Search complete":"Busca concluída"))+" · "+text;
            return text;
        }
        public Action<string> Rejected {get;set;}
        internal static bool Reproducible(PlanningJob input,Entry entry,CancellationToken token,out string reason){
            reason=null;
            var row=entry.Row;
            if(!input.Vessel.HasValue)return true;
            if(row.Plan==null){reason="missing plan";return false;}
            try{
                var plan=row.Plan;
                if(plan.resonantPair>0 && plan.nodes.Any(n=>n.kind=="DSM")){
                    try{
                        var chain=BallisticReplay.WithNodes(row.Bodies,row.Path,plan);
                        for(int i=0;i<chain.Length;i++)
                            if(chain[i]==null || !chain[i].OnTarget(row.Path.Legs[i].End)){
                                reason="DSM node replay "+(i+1);return false;
                            }
                    }catch(ArithmeticException error){reason=error.Message;return false;}
                }
                var destination=row.Bodies.Last();
                var replay=SelectedRoute.Refit(plan,row.Bodies,input.Vessel.Value,input.Tree?.Children(destination.Name),
                    live:input.Tree,token:token);
                if(plan.returnArc?.Length>0 && (replay.returnArc==null || !plan.returnArc.SequenceEqual(replay.returnArc) ||
                    replay.nodes.Count(n=>n.kind=="DSM")!=1)){
                    reason="split trajectory identity";return false;
                }
                if(replay.selectedMoon!=plan.selectedMoon || replay.returnBranch!=plan.returnBranch ||
                    replay.returnYears!=plan.returnYears || replay.returnSeed!=plan.returnSeed){
                    reason="trajectory identity";return false;
                }
                return true;
            }catch(RefitFailure failure){reason=failure.Message;return false;}
        }
        internal void Publish(Path p,Entry e,CancellationToken token){
            if(double.IsNaN(e.Cost)||double.IsInfinity(e.Cost)){Rejected?.Invoke("Non-finite cost "+e.Version);return;}
            lock(gate)if(frozen || p.best!=null&&e.Cost>p.best.Cost)return;
            if(!Reproducible(job,e,token,out var reason)){
                string line=$"REJECT {phase} {p.key} {e.Version} {reason}";
                Rejected?.Invoke(line);
                return;
            }
            token.ThrowIfCancellationRequested();
            lock(gate){
                if(frozen)return;

                if(p.best!=null && (e.Cost>p.best.Cost || e.Cost==p.best.Cost&&string.CompareOrdinal(e.Version,p.best.Version)>=0))return;
                // Baseline decisions are independent of early DSM or additional refinement.
                if(p.board!=null){
                    p.best=e;
                    p=p.board;
                    if(p.best!=null && (e.Cost>p.best.Cost || e.Cost==p.best.Cost &&
                        string.CompareOrdinal(e.Version,p.best.Version)>=0))return;
                }
#if MGA_TEST
                Trace?.Invoke($"{clock.Elapsed.TotalSeconds:F6} R {p.key} {e.Version} {e.Cost:R} {(e.Row.Plan?.nodes.Any(n=>n.kind=="DSM")==true?1:0)} {p.best?.Cost:R}");
#endif
                Insert(e,p.best);p.best=e;
                var now=clock.Elapsed.TotalSeconds;
                if(e.Cost<best){
                    if(!double.IsInfinity(best)){gain=best-e.Cost;last=now;}
                    best=e.Cost;
                }
                UpdateProgress();

            }
        }
        void Evaluate(Path p,int attempt,int generations,CancellationToken ct,bool advance=false,string lane=null){
            string stage=lane??(advance?"C":phase);
            if(p.pair){
                lock(p){
                    long flag=1L<<attempt;
                    if((p.attempts&flag)!=0)throw new InvalidOperationException("Duplicate attempt");
                    p.attempts|=flag;
                }
            }
            int ordinal=0;

            var seeds=phase=="A"&&job.Multi?new[]{42,43,44,45}:new[]{42+attempt};
            void Solve(OrderedSearch order,Action<RouteHit> emit) => RouteSearcher.Run(job.From,job.To,job.Via,job.Catalog,job.Height,maxLegs:job.Legs,
                budget:p.pair&&job.AutomaticBudget?order.Budget:job.Budget,generations:generations,
                vessel:job.Vessel,capture:job.Capture,token:ct,apoapsis:job.Apo,seeds:seeds,
                dsmMask:!p.pair&&job.Dsm?-1:0,t0:job.Start,launchWindow:job.Width,hierarchy:job.Tree,
                ordered:order,single:p.seq,returnGenerations:generations,validated:emit,failedReturn:job.Dsm && p.pair ? (Action<double[],int,int,double>)p.Record : null);
            void Accept(RouteHit hit){
                    ct.ThrowIfCancellationRequested();
                    Interlocked.Increment(ref p.closed);
                    var copy=job.Fork();copy.Add(hit.Sequence,hit.Path,hit);
                    if(copy.Results.Count==0)return;
                    copy.Polish(ct);
                    if(copy.Results[0].Plan?.nodes.Any(node=>node.kind=="DSM")==true)Interlocked.Increment(ref dsmCount);
                    ct.ThrowIfCancellationRequested();
                    var version=stage+"."+attempt+"."+hit.Seed+"."+(ordinal++);
                    var e=new Entry(copy.Results[0],p.key,version);
#if MGA_TEST
                    if(Detail!=null&&p.Early)Detail($"CAND {p.key} {version} {e.Cost:R} {string.Join(",",hit.Times.Select(t=>t.ToString("R")))}");
#endif
                    if(e.Row.Plan!=null){
                        e.Row.Plan.searchVersion=version;
                        e.Row.Plan.searchPhase=stage;
                    }
                    Publish(p,e,ct);
            }
#if MGA_TEST
            double started=clock.Elapsed.TotalSeconds;
#endif
            if(p.pair)ReturnQueue.Run(p.seq,attempt,job.Workers,Solve,Accept);
            else Solve(null,Accept);
#if MGA_TEST
            if(Trace!=null)Track($"W {stage} {clock.Elapsed.TotalSeconds-started:F6} {p.key} {attempt} {generations}");
#endif
        }
        internal void Deepen(Path p,CancellationToken ct,int onlyYear=0,int onlyLeg=-1,string suffix=""){
            var reference=p.best?.Row.Path;
            var original=p.best?.Row.Plan;
            var order=new OrderedSearch(p.seq,false);
            int pair=order.PairIndex;
            var heights=p.seq.Select(job.Height).ToArray();
            int ordinal=0;
            for(int years=1;years<=2;years++){
                if(onlyYear!=0 && years!=onlyYear)continue;
                var parent=original?.returnYears==years?original:null;
                var miss=p.misses?[years-1];
                if(parent==null && miss==null)continue;
                for(int leg=0;leg<p.seq.Length-1;leg++){
                    if(onlyLeg>=0 && leg!=onlyLeg)continue;
                    if(leg==pair && (parent==null || reference==null))continue;
                    var problem=new MgaProblem(p.seq,job.AutomaticBudget?order.Budget:job.Budget,
                        altitudeMeters:heights,capture:job.Capture,vessel:job.Vessel,apoapsis:job.Apo,
                        dsmMask:leg==pair?0:1<<leg,t0:job.Start,launchWindow:job.Width);
                    double Validate(RouteHit hit){

                            ct.ThrowIfCancellationRequested();
                            var copy=job.Fork();
                            copy.Add(p.seq,hit.Path,hit);
                            if(copy.Results.Count==0)return double.PositiveInfinity;
                            copy.Polish(ct);
                            Interlocked.Increment(ref dsmCount);
#if MGA_TEST
                            if(Trace!=null)Track($"T E {p.key}");
#endif
                            string version=$"E.{years}.{leg}.{hit.Seed}.{ordinal++}"+suffix;
                            var entry=new Entry(copy.Results[0],p.key,version);
                            var plan=entry.Row.Plan;
                            if(plan==null)return double.PositiveInfinity;
                            plan.searchVersion=version;
                            plan.searchPhase="E";
                            if(p.best==null || entry.Cost<p.best.Cost){
                                Publish(p,entry,ct);
                                if(p.best!=entry)return double.PositiveInfinity;
                            }
#if MGA_TEST
                            Detail?.Invoke($"DSM {p.key} {version} {entry.Cost:R}");
#endif
                            return entry.Cost;
                    }
                    if(leg==pair)
                        ReturnDsm.Within(problem,reference,parent.seed,parent.returnSeed,job.Catalog,job.Tree,Validate,ct,
                            null);
                    else
                    ReturnDsm.Explore(problem,pair,years,leg,parent?.seed??miss.x,
                        parent?.returnSeed??miss.seed,parent?.returnSolution,parent?.returnBranch??-1,
                        job.Catalog,job.Tree,Validate,ct);
                }
            }
        }
        void Begin(string label,Path[] paths){
            lock(gate){
#if MGA_TEST
                if(Trace!=null)Track($"P {label} {paths.Length}");
#endif
                nextCaption=0;phase=label;done=0;total=paths.Length;remaining.Clear();samples.Clear();elapsed.Clear();
                foreach(var g in paths.GroupBy(x=>x.Family))remaining[g.Key]=g.Count();
                UpdateProgress();
            }
        }
        void Finish(Path p,double seconds){
            lock(gate){
#if MGA_TEST
                if(Trace!=null)Track($"F {(phase=="M"?"B":phase)} {p.key}");
#endif
                int k=p.Family;done++;remaining[k]--;
                samples.TryGetValue(k,out int n);samples[k]=n+1;
                elapsed.TryGetValue(k,out double t);elapsed[k]=t+seconds;
                UpdateProgress();
#if MGA_TEST
                if(p.pair)Detail?.Invoke($"WORK {phase} {p.key} {p.attempts:X}");
#endif
            }
        }
        // One worker pool per search. The calling task participates. No nested populations.
        void Dispatch(int count,Action<int> run,CancellationToken ct){
            if(count==0)return;
            int cursor=-1;
            Parallel.For(0,Math.Min(count,workers),new ParallelOptions{CancellationToken=ct,MaxDegreeOfParallelism=workers},slot=>{
                var worker=Thread.CurrentThread;
                ThreadPriority old=worker.Priority;
                try{
                    if(job.BackgroundPriority)worker.Priority=ThreadPriority.BelowNormal;
                    while(true){
                        ct.ThrowIfCancellationRequested();
                        if(slot>=ActiveWorkers){
                            if(Volatile.Read(ref cursor)>=count-1)return;
                            Thread.Sleep(2);continue;
                        }
                        int at=Interlocked.Increment(ref cursor);
                        if(at>=count)return;
                        run(at);
                    }
                }finally{if(job.BackgroundPriority)worker.Priority=old;}
            });
        }
        void First(Path[] conventional,Path[] early,CancellationToken ct){
            Begin("A",conventional.Concat(early).ToArray());
            Dispatch(conventional.Length,i=>{
                var p=conventional[i];double start=clock.Elapsed.TotalSeconds;
                Evaluate(p,0,32,ct);Finish(p,clock.Elapsed.TotalSeconds-start);
            },ct);
            foreach(var p in early){
                p.Early=true;p.started=clock.Elapsed.TotalSeconds;

            }
            // The first two passes are unconditional. Viability is assessed before
            // applying the optional arrival-plane constraint, like ReturnQueue.
            for(int pass=0;pass<2;pass++){
                int offset=2*pass;
                Dispatch(early.Length*2,i=>Evaluate(early[i/2],offset+i%2,64,ct),ct);
            }
            var viable=early.Where(p=>p.closed>0).ToArray();
            foreach(var p in early.Where(p=>p.closed==0))Finish(p,clock.Elapsed.TotalSeconds-p.started);
            Dispatch(28*viable.Length,i=>Evaluate(viable[i%viable.Length],4+i/viable.Length,64,ct),ct);
            foreach(var p in viable)Finish(p,clock.Elapsed.TotalSeconds-p.started);
        }
        // Borrow only work guaranteed to run in C. One per four coverage jobs,
        // with a separate concurrency ceiling. Never let timing decide eligibility in D.
        readonly Dictionary<string,Path> leaders=new Dictionary<string,Path>();
        int covered,borrowed;
        void Advance(Path completed,CancellationToken ct){
            Path target=null;
            int attempt=0;
            lock(gate){
                if(completed.best!=null){
                    completed.prior=completed.best.Cost;
                    if(completed.pair)leaders.Add(completed.key,completed);
                }
                if(++covered%4!=0||borrowed>=Math.Max(1,ActiveWorkers/4))return;
                for(int i=0;i<Math.Min(5,current.Rows.Length);i++){
                    if(!leaders.TryGetValue(current.Rows[i].Key,out var p)||p.nextAttempt>=32)continue;
                    target=p;attempt=p.nextAttempt++;borrowed++;break;
                }
            }
            if(target==null)return;
            try{
#if MGA_TEST
                Detail?.Invoke($"ADVANCE {target.key} {attempt}");
#endif
                Evaluate(target,attempt,64,ct,true);
            }finally{lock(gate)borrowed--;}
        }
        void Phase(string label,Path[] paths,CancellationToken ct){
            Begin(label,paths);
            Dispatch(paths.Length,i=>{
                var p=paths[i];var start=clock.Elapsed.TotalSeconds;
                if(!p.pair)Evaluate(p,label=="C"?4:label=="D"?5:0,label=="B"?16:label=="C"?48:96,ct);
                else {
                    if(label=="B"){Evaluate(p,0,64,ct);Evaluate(p,1,64,ct);}
                    if(!p.Early&&(label=="C"||label=="D"&&p.best==null)){
                        for(int s=p.nextAttempt;s<4;s++)Evaluate(p,s,64,ct);
                        if(p.best!=null)for(int s=Math.Max(4,p.nextAttempt);s<32;s++)Evaluate(p,s,64,ct);
                    }
                    if(label=="D"){Evaluate(p,32,96,ct);Evaluate(p,33,96,ct);}
                }
                Finish(p,clock.Elapsed.TotalSeconds-start);
                if(label=="B")Advance(p,ct);
            },ct);
        }
        public void Run(CancellationToken token){
            clock.Start();
            using(var linked=CancellationTokenSource.CreateLinkedTokenSource(token,stop.Token)){
                var ct=linked.Token;
                try{
                    var a=Streams.Initial(job.From,job.To,job.Via,job.Legs,job.Budget,ct).Select(x=>new Path(x,false)).ToArray();

                    var seen=new HashSet<string>(a.Select(x=>x.key));
                    bool Allowed(Path path) => job.AutomaticBudget || Streams.Fits(path.seq,job.Budget);
                    var normal=Streams.Conventional(job.From,job.To,job.Via,job.Legs,ct).Select(x=>new Path(x,false)).Where(x=>!seen.Contains(x.key)&&Allowed(x)).ToArray();
                    var pairs=Streams.Returns(job.From,job.To,job.Via,job.Legs,ct).Select(x=>new Path(x,true)).Where(Allowed).ToArray();
                    var early=pairs.Take(16).ToArray();
#if MGA_TEST
                    foreach(var path in early)Detail?.Invoke("FIRST "+string.Join("-",path.seq.Select(b=>b.Name)));
#endif
                    First(a,early,ct);
                    pairs=pairs.Skip(early.Length).ToArray();
                    var both=new List<Path>();
                    for(int i=0;i<Math.Max(normal.Length,pairs.Length);i++){
                        if(i<normal.Length)both.Add(normal[i]);
                        if(i<pairs.Length)both.Add(pairs[i]);
                    }
                    if(Policy!=0){
                        Mix(a.Concat(early).ToArray(),both.ToArray(),ct);
                        return;
                    }
                    Phase("B",both.ToArray(),ct);
                    var all=a.Concat(early).Concat(both).ToArray();
                    var viable=all.Where(x=>!x.Early&&x.best!=null).OrderBy(x=>x.best.Cost).ThenBy(x=>x.key,StringComparer.Ordinal).ToArray();
                    var before=viable.ToDictionary(x=>x,x=>x.prior>0?x.prior:x.best.Cost);
                    Phase("C",viable,ct);
                    var fifth=all.Where(x=>x.best!=null).Select(x=>x.best.Cost).OrderBy(x=>x).Skip(4).DefaultIfEmpty(double.PositiveInfinity).First();
                    Phase("D",all.Where(x=>x.Early||x.best==null||x.best.Cost>=fifth||x.best.Cost>=before[x]).ToArray(),ct);
                    if(job.Dsm && job.Vessel.HasValue){
                        var returns=all.Where(p=>p.pair && (p.best!=null || p.misses!=null))
                            .OrderBy(p=>p.best?.Cost??double.PositiveInfinity).ThenBy(p=>p.key,StringComparer.Ordinal).ToArray();
                        Begin("E",returns);
                        Dispatch(returns.Length,i=>{
                            var p=returns[i];
                            double start=clock.Elapsed.TotalSeconds;
                            Deepen(p,ct);
                            Finish(p,clock.Elapsed.TotalSeconds-start);
                        },ct);
                    }
                } catch(OperationCanceledException) when(ct.IsCancellationRequested){lock(gate)frozen=true;}
                finally{lock(gate){closed=true;clock.Stop();UpdateProgress();stop.Dispose();}}
            }
        }
    }
 }
}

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
    internal sealed class Stream {
        sealed class Path {
            public BodySnapshot[] seq;
            public string key;
            public bool pair;
            public long attempts;
            public int closed;
            public double started;
            public bool Early;
            public Entry best;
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
        public Action<string> Log {get;set;}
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
        public Action<string> Detail { get;set; }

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
        public void Measure(){
            var sample=Current.Rows;
            var many=Enumerable.Range(0,4096).Select(i=>sample[i%sample.Length]).ToArray();
            current=new View(many,100);
            var ticks=new long[100000];
            var cal=new GameCalendar(21600,9201600,null);
            for(int mode=0;mode<5;mode++){
                int count=mode==4?32:ticks.Length;
                object observed=null;
                for(int i=-4;i<count;i++){
                    long begin=Stopwatch.GetTimestamp();
                    switch(mode){
                        case 0: observed=Current;break;
                        case 1: observed=Status(false);break;
                        case 2: observed=Current;observed=Status(false);break;
                        case 3: observed=Format(new Progress{phase="C",done=1,total=100,last=1,gain=100},false);break;
                        case 4: observed=new FlightHarness.Board(this,Current,null,null,0,false,cal,true);break;
                    }
                    if(i>=0)ticks[i]=Stopwatch.GetTimestamp()-begin;
                }
                GC.KeepAlive(observed);
                Array.Sort(ticks,0,count);
                Console.WriteLine("POLL "+mode+" "+string.Join(" ",new[]{.5,.95,.99,1}.Select(x=>(ticks[(int)Math.Ceiling(x*count)-1]*1000.0/Stopwatch.Frequency).ToString("F6"))));
            }
        }
        public void Halt(bool keep){
            using(new Audit.Hold(gate)){
                frozen=true;UpdateProgress();
                if(!keep){revision++;current=new View(new Entry[0],revision);}
                if(!closed)stop.Cancel();
            }
        }
        static readonly string[] English={"Initial routes","Coverage","Deepening","Second chance"};
        static readonly string[] Portuguese={"Rotas iniciais","Cobertura","Aprofundamento","Segunda chance"};
        sealed class Progress {
            internal string phase;
            internal int done,total;
            internal double last,gain,eta,stamp;
            internal bool ended,stopped;
        }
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
            progress=new Progress{phase=phase,done=done,total=total,last=last,gain=gain,
                eta=eta<0?-1:eta/Math.Max(1,Math.Min(total-done,ActiveWorkers)),stamp=clock.Elapsed.TotalSeconds,
                ended=closed,stopped=frozen};
            var v=progress;
            if(!closed&&!frozen&&done!=0&&done!=total&&v.stamp<nextCaption)return;
            nextCaption=v.stamp+.2;
            caption=new Caption(Format(v,false),Format(v,true));
        }
        public string Status(bool en){
            var c=caption;
            return en?c.En:c.Pt;
        }
        string Format(Progress v,bool en){
            if(v.ended||v.stopped)return v.stopped?(en?"Stopped":"Busca interrompida"):(en?"Search complete":"Busca concluída");
            var now=clock.Elapsed.TotalSeconds;
            var titles=en?English:Portuguese;
            var text=v.phase+" · "+titles[v.phase[0]-'A']+" · "+v.done+(en?" of ":" de ")+v.total+(en?" sequences · ":" sequências · ")+
                (v.eta<0?(en?"Estimating...":"Estimando..."):"~"+Math.Max(1,Math.Ceiling(v.eta-now+v.stamp))+" s");
            if(v.last>=0)text+=string.Format(en?" · last improvement {0:F0} s ago: −{1:F1} m/s":" · última melhoria há {0:F0} s: −{1:F1} m/s",now-v.last,v.gain);
            if(v.phase=="B")text+=en?" · Worth waiting: some sequences remain untested":" · Vale esperar: há rotas ainda não testadas";
            if(v.phase=="C"||v.phase=="D")text+=en?" · Further improvements are possible":" · Ainda podem surgir melhorias";
            return text;
        }
        void Publish(Path p,Entry e){
            using(new Audit.Hold(gate)){
                if(frozen)return;

                if(p.best!=null && (e.Cost>p.best.Cost || e.Cost==p.best.Cost&&string.CompareOrdinal(e.Version,p.best.Version)>=0))return;
                Insert(e,p.best);p.best=e;
                var now=clock.Elapsed.TotalSeconds;
                if(e.Cost<best){
                    if(!double.IsInfinity(best)){gain=best-e.Cost;last=now;}
                    best=e.Cost;
                }
                UpdateProgress();
                Log?.Invoke($"H {now:F6} {phase} {string.Join("-",p.seq.Select(b=>b.Name))} {e.Cost:R} {e.Version} {e.Row.Plan?.selectedMoon??"-"}");

            }
        }
        void Evaluate(Path p,int attempt,int generations,CancellationToken ct,bool advance=false){Audit.Inc(4);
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
                ordered:order,single:p.seq,returnGenerations:generations,validated:emit);
            void Accept(RouteHit hit){
                    ct.ThrowIfCancellationRequested();
                    Interlocked.Increment(ref p.closed);
                    var copy=job.Fork();copy.Add(hit.Sequence,hit.Path,hit);
                    if(copy.Results.Count==0)return;
                    copy.Polish(ct);
                    ct.ThrowIfCancellationRequested();
                    var version=(advance?"C":phase)+"."+attempt+"."+hit.Seed+"."+(ordinal++);
                    var e=new Entry(copy.Results[0],p.key,version);
                    if(Detail!=null&&p.Early)Detail($"CAND {p.key} {version} {e.Cost:R} {string.Join(",",hit.Times.Select(t=>t.ToString("R")))}");
                    Publish(p,e);
            }
            if(p.pair)ReturnQueue.Run(p.seq,attempt,job.Workers,Solve,Accept);
            else Solve(null,Accept);
        }
        void Begin(string label,Path[] paths){
            using(new Audit.Hold(gate)){
                phase=label;done=0;total=paths.Length;remaining.Clear();samples.Clear();elapsed.Clear();
                foreach(var g in paths.GroupBy(x=>x.Family))remaining[g.Key]=g.Count();
                UpdateProgress();
                Log?.Invoke($"P {clock.Elapsed.TotalSeconds:F5} {label} {total} {paths.Count(x=>x.pair)}");
            }
        }
        void Finish(Path p,double seconds){Audit.Inc(5);
            using(new Audit.Hold(gate)){
                int k=p.Family;done++;remaining[k]--;
                samples.TryGetValue(k,out int n);samples[k]=n+1;
                elapsed.TryGetValue(k,out double t);elapsed[k]=t+seconds;
                UpdateProgress();
                if(p.pair)Detail?.Invoke($"WORK {phase} {p.key} {p.attempts:X}");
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
                            Audit.Inc(8);Thread.Sleep(2);continue;
                        }
                        int at=Interlocked.Increment(ref cursor);
                        if(at>=count)return;
                        long begin=Stopwatch.GetTimestamp();run(at);Audit.Time(10,begin);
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
            using(new Audit.Hold(gate)){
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
                Detail?.Invoke($"ADVANCE {target.key} {attempt}");
                Evaluate(target,attempt,64,ct,true);
            }finally{using(new Audit.Hold(gate))borrowed--;}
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
                    foreach(var path in early)Detail?.Invoke("FIRST "+string.Join("-",path.seq.Select(b=>b.Name)));
                    First(a,early,ct);
                    pairs=pairs.Skip(early.Length).ToArray();
                    var both=new List<Path>();
                    for(int i=0;i<Math.Max(normal.Length,pairs.Length);i++){
                        if(i<normal.Length)both.Add(normal[i]);
                        if(i<pairs.Length)both.Add(pairs[i]);
                    }
                    Phase("B",both.ToArray(),ct);
                    var all=a.Concat(early).Concat(both).ToArray();
                    var viable=all.Where(x=>!x.Early&&x.best!=null).OrderBy(x=>x.best.Cost).ThenBy(x=>x.key,StringComparer.Ordinal).ToArray();
                    var before=viable.ToDictionary(x=>x,x=>x.prior>0?x.prior:x.best.Cost);
                    Phase("C",viable,ct);
                    var fifth=all.Where(x=>x.best!=null).Select(x=>x.best.Cost).OrderBy(x=>x).Skip(4).DefaultIfEmpty(double.PositiveInfinity).First();
                    Phase("D",all.Where(x=>x.Early||x.best==null||x.best.Cost>=fifth||x.best.Cost>=before[x]).ToArray(),ct);
                } catch(OperationCanceledException) when(ct.IsCancellationRequested){using(new Audit.Hold(gate))frozen=true;}
                finally{using(new Audit.Hold(gate)){closed=true;clock.Stop();UpdateProgress();stop.Dispose();}}
            }
        }
    }
 }
}

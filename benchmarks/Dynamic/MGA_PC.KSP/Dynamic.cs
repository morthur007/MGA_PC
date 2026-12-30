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
            public Entry best;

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
        public Stream(PlanningJob input){job=input;}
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
                frozen=true;
                if(!keep){revision++;current=new View(new Entry[0],revision);}
                if(!closed)stop.Cancel();
            }
        }
        static readonly string[] English={"Initial routes","Coverage","Deepening","Second chance"};
        static readonly string[] Portuguese={"Rotas iniciais","Cobertura","Aprofundamento","Segunda chance"};
        public string Status(bool en){
            lock(gate){
                if(closed||frozen)return frozen?(en?"Stopped":"Busca interrompida"):(en?"Search complete":"Busca concluída");
                double eta=0;
                foreach(var x in remaining)if(x.Value>0){
                    if(!samples.TryGetValue(x.Key,out var n)||n<2){eta=-1;break;}
                    eta+=elapsed[x.Key]*x.Value/n;
                }
                var titles=en?English:Portuguese;
                var text=phase+" · "+titles[phase[0]-'A']+" · "+done+(en?" of ":" de ")+total+(en?" sequences · ":" sequências · ")+
                    (eta<0?(en?"Estimating...":"Estimando..."):"~"+Math.Ceiling(eta/Math.Max(1,Math.Min(total-done,job.Workers)))+" s");
                if(last>=0)text+=string.Format(en?" · last improvement {0:F0} s ago: −{1:F1} m/s":" · última melhoria há {0:F0} s: −{1:F1} m/s",clock.Elapsed.TotalSeconds-last,gain);
                if(phase=="B")text+=en?" · Worth waiting: some sequences remain untested":" · Vale esperar: há rotas ainda não testadas";
                if(phase=="C"||phase=="D")text+=en?" · Further improvements are possible":" · Ainda podem surgir melhorias";
                return text;
            }
        }
        void Publish(Path p,Entry e){
            lock(gate){
                if(frozen)return;

                if(p.best!=null && (e.Cost>p.best.Cost || e.Cost==p.best.Cost&&string.CompareOrdinal(e.Version,p.best.Version)>=0))return;
                Insert(e,p.best);p.best=e;
                var now=clock.Elapsed.TotalSeconds;
                if(e.Cost<best){
                    if(!double.IsInfinity(best)){gain=best-e.Cost;last=now;}
                    best=e.Cost;
                }
                Log?.Invoke($"H {now:F6} {phase} {string.Join("-",p.seq.Select(b=>b.Name))} {e.Cost:R} {e.Version} {e.Row.Plan?.selectedMoon??"-"}");

            }
        }
        void Evaluate(Path p,int attempt,int generations,CancellationToken ct){
            int ordinal=0;

            var seeds=phase=="A"&&job.Multi?new[]{42,43,44,45}:new[]{42+attempt};
            void Solve(OrderedSearch order,Action<RouteHit> emit) => RouteSearcher.Run(job.From,job.To,job.Via,job.Catalog,job.Height,maxLegs:job.Legs,
                budget:p.pair&&job.AutomaticBudget?order.Budget:job.Budget,generations:generations,
                vessel:job.Vessel,capture:job.Capture,token:ct,apoapsis:job.Apo,seeds:seeds,
                dsmMask:!p.pair&&job.Dsm?-1:0,t0:job.Start,launchWindow:job.Width,hierarchy:job.Tree,
                ordered:order,single:p.seq,returnGenerations:generations,validated:emit);
            void Accept(RouteHit hit){
                    ct.ThrowIfCancellationRequested();
                    var copy=job.Fork();copy.Add(hit.Sequence,hit.Path,hit);
                    if(copy.Results.Count==0)return;
                    copy.Polish(ct);
                    ct.ThrowIfCancellationRequested();
                    var version=phase+"."+attempt+"."+hit.Seed+"."+(ordinal++);
                    Publish(p,new Entry(copy.Results[0],p.key,version));
            }
            if(p.pair)ReturnQueue.Run(p.seq,attempt,job.Workers,Solve,Accept);
            else Solve(null,Accept);
        }
        void Phase(string label,Path[] paths,CancellationToken ct){
            lock(gate){
                phase=label;done=0;total=paths.Length;remaining.Clear();samples.Clear();elapsed.Clear();
                foreach(var g in paths.GroupBy(x=>x.Family))remaining[g.Key]=g.Count();
                Log?.Invoke($"P {clock.Elapsed.TotalSeconds:F5} {label} {total} {paths.Count(x=>x.pair)}");
            }
            int cursor=-1;
            Parallel.For(0,Math.Min(job.Workers,total),new ParallelOptions{CancellationToken=ct,MaxDegreeOfParallelism=job.Workers},_=>{
                int i;
                while((i=Interlocked.Increment(ref cursor))<paths.Length){
                    ct.ThrowIfCancellationRequested();
                    var p=paths[i];var begin=clock.Elapsed.TotalSeconds;
                    if(!p.pair)Evaluate(p,label=="C"?4:label=="D"?5:0,label=="B"?16:label=="C"?48:label=="D"?96:32,ct);
                    else {
                        if(label=="B"){Evaluate(p,0,64,ct);Evaluate(p,1,64,ct);}
                        if(label=="C"||label=="D"&&p.best==null){
                            for(int s=2;s<4;s++)Evaluate(p,s,64,ct);
                            if(p.best!=null)for(int s=4;s<32;s++)Evaluate(p,s,64,ct);
                        }
                        if(label=="D"){Evaluate(p,32,96,ct);Evaluate(p,33,96,ct);}
                    }
                    lock(gate){
                        int k=p.Family;done++;remaining[k]--;
                        samples.TryGetValue(k,out int n);samples[k]=n+1;
                        elapsed.TryGetValue(k,out double t);elapsed[k]=t+clock.Elapsed.TotalSeconds-begin;

                    }
                }
            });

        }
        public void Run(CancellationToken token){
            clock.Start();
            using(var linked=CancellationTokenSource.CreateLinkedTokenSource(token,stop.Token)){
                var ct=linked.Token;
                try{
                    var a=Streams.Initial(job.From,job.To,job.Via,job.Legs,job.Budget,ct).Select(x=>new Path(x,false)).ToArray();
                    Phase("A",a,ct);
                    var seen=new HashSet<string>(a.Select(x=>x.key));
                    bool Allowed(Path path) => job.AutomaticBudget || Streams.Fits(path.seq,job.Budget);
                    var normal=Streams.Conventional(job.From,job.To,job.Via,job.Legs,ct).Select(x=>new Path(x,false)).Where(x=>!seen.Contains(x.key)&&Allowed(x)).ToArray();
                    var pairs=Streams.Returns(job.From,job.To,job.Via,job.Legs,ct).Select(x=>new Path(x,true)).Where(Allowed).ToArray();
                    var both=new List<Path>();
                    for(int i=0;i<Math.Max(normal.Length,pairs.Length);i++){
                        if(i<normal.Length)both.Add(normal[i]);
                        if(i<pairs.Length)both.Add(pairs[i]);
                    }
                    Phase("B",both.ToArray(),ct);
                    var all=a.Concat(both).ToArray();
                    var viable=all.Where(x=>x.best!=null).OrderBy(x=>x.best.Cost).ThenBy(x=>x.key,StringComparer.Ordinal).ToArray();
                    var before=viable.ToDictionary(x=>x,x=>x.best.Cost);
                    Phase("C",viable,ct);
                    var fifth=all.Where(x=>x.best!=null).Select(x=>x.best.Cost).OrderBy(x=>x).Skip(4).DefaultIfEmpty(double.PositiveInfinity).First();
                    Phase("D",all.Where(x=>x.best==null||x.best.Cost>=fifth||x.best.Cost>=before[x]).ToArray(),ct);
                } catch(OperationCanceledException) when(ct.IsCancellationRequested){lock(gate)frozen=true;}
                finally{lock(gate){closed=true;clock.Stop();stop.Dispose();}}
            }
        }
    }
 }
}

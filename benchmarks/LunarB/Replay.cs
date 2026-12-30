using MGA_PC.KSP;
using MGA_PC.Search;
using static System.Math;
namespace MGA_PC;
static partial class Study {
    sealed class PathSeed {
        public double L,departure,arrival;
        public BodySnapshot[] seq;
        public double[] x;
    }
    static Dictionary<string,List<PathSeed>> Reconstruct(double limit){
        var best=new Dictionary<string,List<PathSeed>>();
        var path=new int[5];
        var next=new Dictionary<int,List<int>>();
        for(int i=0;i<edges.Length;i++){
            for(int f=0;f<5;f++){
                if(W[f][i]+H[4-f][i]>limit)continue;
                if(!next.TryGetValue(f,out var a))next[f]=a=new List<int>();
                a.Add(i);
            }
        }
        Console.WriteLine($"CORRIDOR {limit:R} states={next.Values.Sum(a=>a.Count)}");
        var index=next.ToDictionary(p=>p.Key,p=>p.Value.ToLookup(i=>edges[i].from));
        void Visit(int i,int f,double w){
            ref var e=ref edges[i];
            if(w+H[4-f][i]>limit||e.to.t-edges[path[0]].from.t>job.Budget)return;
            prefixes++;path[f]=i;
            if(e.to.b==goal){
                complete++;var ids=path.Take(f+1).ToArray();
                var seq=new[]{job.From}.Concat(ids.Select(k=>bodies[edges[k].to.b])).ToArray();
                string name=Name(seq);
                double cost=w+e.arrival;
                if(!best.TryGetValue(name,out var list))best[name]=list=new List<PathSeed>();
                double launch=edges[path[0]].from.t;
                int ix=list.FindIndex(z=>z.x[0]==launch);
                if(ix>=0){
                    if(list[ix].L<=cost)return;
                    list.RemoveAt(ix);
                }else if(list.Count==3&&list[2].L<=cost)return;
                var x=new[]{edges[path[0]].from.t}.Concat(ids.Select(k=>edges[k].to.t-edges[k].from.t)).ToArray();
                list.Add(new PathSeed{L=cost,x=x,seq=seq,departure=edges[path[0]].initial,arrival=e.arrival});
                list.Sort((a,b)=>a.L!=b.L?a.L.CompareTo(b.L):a.x[0].CompareTo(b.x[0]));
                if(list.Count>3)list.RemoveAt(3);
                return;
            }
            if(f==4||!index.TryGetValue(f+1,out var layer))return;
            foreach(int j in layer[e.to]){
                ref var b=ref edges[j];
                double dt=b.to.t-b.from.t;
                if(dt>1.85*MgaProblem.TransferScale(bodies[b.from.b],bodies[b.to.b])){
                    bool revisited=false;
                    for(int k=0;k<=f;k++)if(edges[path[k]].from.b==b.to.b)revisited=true;
                    if(!revisited)continue;
                }
                double cost=w+Gap(e.p,b.q);
                if(cost<Inf)Visit(j,f+1,cost);
            }
        }
        if(next.TryGetValue(0,out var first))
            foreach(int i in first){path[0]=i;Visit(i,0,edges[i].initial);}
        return best;
    }
    sealed class Check {
        public double rawCost=Inf,final=Inf,inter=Inf;
#if PROFILE
        public double elapsed,lambertMs,pointMs,moonMs;
        public long calls,pointCalls,moonCalls;
#endif
        public bool incidental;public Action Finish;
        public string line,trace;public Cascade cascade;public double upper=Inf;public string chosen="-";
    }
    static Check Replay(PathSeed a,string[] args,MgaProblem workspace=null){
        #if PROFILE
        var tick=System.Diagnostics.Stopwatch.StartNew();
        LambertIzzo.count=LambertIzzo.ticks=0;
#endif
        var p=new MgaProblem(a.seq,job.Budget,altitudeMeters:a.seq.Select(Height).ToArray(),
            vessel:job.Vessel,t0:job.Start,launchWindow:job.Width);
        for(int k=0;k<a.x.Length;k++)
            if(a.x[k]<p.Lower[k]||a.x[k]>p.Upper[k])throw new InvalidOperationException(Name(a.seq));
        var incoming=new Vec3d[a.x.Length];
        var point=(workspace??p).Evaluate(a.x,incoming,null,default);
        double direct=p.Burn(a.x.Length-1,incoming.Last().Norm);
        double same=point.DeltaV-direct+a.arrival;
        var c=args[0]=="local"||args[0]=="repeat"?new Candidate(a.x,point):NelderMead.Polish(p,new Candidate(a.x,point),default);
        #if PROFILE
        long pointCalls=LambertIzzo.count;
        double pointMs=tick.Elapsed.TotalMilliseconds;
#endif
        var tr=TrajectoryRefiner.Refine(p,c.X,catalog:job.Catalog,windowSeconds:3000);
        var r=new Check();
#if PROFILE
        r.pointCalls=pointCalls;r.pointMs=pointMs;
#endif
        string status=tr.Status.ToString(),moon="-";
        double raw=Inf;
        Action brake=null;
        if(tr.Status==SolverStatus.Success){
            r.rawCost=raw=tr.DeltaV;
            var hits=LunarPolicy.Scan(a.seq,tr,job.Tree,default);
            r.incidental=hits.Count!=0;
            if(hits.Count!=0)status="Incidental-"+string.Join(",",hits.Select(z=>z.Body+"@"+z.Index+"@"+z.UT.ToString("R")));
            else{
                var local=Make(args[1],int.Parse(args[2]),args[3]=="opm");
                local.Workers=1;
                var hit=new RouteHit(a.seq,tr,c.Score.DeltaV,0,c.X);
                typeof(PlanningJob).GetMethod("Add",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)
                    .Invoke(local,new object[]{a.seq,tr,hit});
                brake=()=>{
                var original=local.Results.Single().Plan;
                var edge=original.boundaries.Last();
                double speed=Sqrt(Max(0,EjectionPlan.Read(edge.localV).NormSq-2*job.To.Mu/EjectionPlan.Read(edge.localR).Norm));
                double prefix=r.inter=Meter.Prefix(original);
                if(Cascade.Enabled&&!Cascade.Exhaustive){
                    r.cascade=new Cascade(original,local.To,local.Tree.Children(local.To.Name),r.upper,prefix);
                    if(r.cascade.Skip()){status="Bound";return;}
                }
                Cascade.Current=r.cascade;
                try{using(Meter.Measure("ALL"))local.Polish(default);}
                finally{Cascade.Current=null;}
                var plan=local.Results.Single();
                r.final=Cost(plan);moon=r.chosen=plan.Plan.selectedMoon??"-";
                if(rmin!=null)r.trace=$"{Meter.Phase} {Meter.Batch} {Name(a.seq)} {prefix:R} {prefix+Energy(speed):R} {r.final:R} {moon} {Meter.Key(original)}";
                };
            }
        }
        string Vector(double[] x)=>string.Join(",",x.Select(t=>t.ToString("R")));
        #if PROFILE
        r.calls=LambertIzzo.count;r.elapsed=tick.Elapsed.TotalMilliseconds;
        r.lambertMs=1000.0*LambertIzzo.ticks/System.Diagnostics.Stopwatch.Frequency;
#endif
        r.Finish=()=>{
#if PROFILE
        LambertIzzo.count=LambertIzzo.ticks=0;
        tick.Restart();
#endif
        brake?.Invoke();
#if PROFILE
        r.moonCalls=LambertIzzo.count;r.moonMs=tick.Elapsed.TotalMilliseconds;
        r.lambertMs+=1000.0*LambertIzzo.ticks/System.Diagnostics.Stopwatch.Frequency;
#endif
        r.line=$"{Name(a.seq)} {a.L:R} {a.departure:R} {a.arrival:R} {direct:R} {same:R} {point.DeltaV:R} {point.Violation:R} {c.Score.DeltaV:R} {raw:R} {r.final:R} {moon} {status} {Vector(a.x)} {Vector(c.X)}";
        };
        return r;
    }
    static partial void Search(string[] args){
        var watch=System.Diagnostics.Stopwatch.StartNew();
        double v=Inf;
        for(int i=0;i<edges.Length;i++)v=Min(v,W[0][i]+H[4][i]);
        Console.WriteLine($"VSTAR {v:R}");
        if(v==Inf)return;
        var done=new Dictionary<string,List<Check>>();
        Console.WriteLine("FIELDS route L departure arrival direct same point violation NM raw J moon status seed polished");
        for(double eps=150;;eps*=2){
            var paths=Reconstruct(v+eps);
            var seeds=paths.OrderBy(x=>x.Key,StringComparer.Ordinal)
                .SelectMany(x=>x.Value.Skip(done.TryGetValue(x.Key,out var list)?list.Count:0)).ToArray();
            var checks=new Check[seeds.Length];
            Console.WriteLine($"TIME reconstruct {watch.Elapsed.TotalSeconds:F6}");
            watch.Restart();
            Parallel.For(0,seeds.Length,parallel,i=>checks[i]=Replay(seeds[i],args));
            Console.WriteLine($"TIME refine {watch.Elapsed.TotalSeconds:F6}");
            watch.Restart();
            Parallel.ForEach(checks,parallel,c=>{c.Finish();c.Finish=null;});
            Console.WriteLine($"TIME brake {watch.Elapsed.TotalSeconds:F6}");
            for(int i=0;i<seeds.Length;i++){
                string name=Name(seeds[i].seq);
                if(!done.TryGetValue(name,out var list))done[name]=list=new List<Check>();
                list.Add(checks[i]);
                Console.WriteLine("ROUTE "+checks[i].line);
            }
            var valid=done.Values.Select(list=>list.OrderBy(c=>c.final).First())
                .Where(x=>x.final<Inf).OrderBy(x=>x.final).ToArray();
            double j5=valid.Length>=5?valid[4].final:Inf;
            Console.WriteLine($"ROUND {eps} paths={done.Count} valid={valid.Length} J5={j5:R}");
            if(v+eps>=j5+150){
                foreach(var result in valid)Console.WriteLine("BEST "+result.line);
                Console.WriteLine("COVERED");return;
            }
            if(eps>=9600){Console.WriteLine("FAIL unresolved");return;}
            watch.Restart();
        }
    }
}

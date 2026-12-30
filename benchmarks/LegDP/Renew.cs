using MGA_PC.KSP;
using MGA_PC.Search;
using static System.Math;
namespace MGA_PC;
static partial class Study
{
    sealed class Batch {
        public string name;
        public BodySnapshot[] seq;
        public OrderedSearch order;
        public Dictionary<int,double[]> dates=new();
        public double best=Inf,anchor=Inf;
        public int stale;
        public int Pair=>order.PairIndex;
        public double[] Seed(int m,int seed,MgaProblem p){
            var t=dates.TryGetValue(m,out var exact)?exact:dates.Values.First();
            var x=(double[])t.Clone();
            for(int k=x.Length-1;k>0;k--)x[k]-=x[k-1];
            if(m>0){
                int k=Pair;
                // Retain the adjacent flight durations when the other ratio has no label.
                var a=seq[k].At(t[k]);
                var prior=seq[k-1].At(t[k-1]);
                var after=seq[k+2].At(t[k]+m*Arrival.Period(seq[k])+x[k+2]);
                double phi=0,bestGap=Inf;
                if(LambertIzzo.Single(prior.R,a.R,p.Mu,x[k],out var prev)==SolverStatus.Success &&
                   LambertIzzo.Single(a.R,after.R,p.Mu,x[k+2],out var next)==SolverStatus.Success){
                    var vin=prev.V1-a.V;var q=next.V0-a.V;
                    var b=seq[k];
                    double limit=2*Flyby.Half(vin.Norm,b.Mu,p.MinRadius(k));
                    for(int i=0;i<360;i++){
                        double angle=.001+i*PI/180;
                        if(!ResonantReturn.Cone(p,a,vin,angle,out var arc))continue;
                        var r=(arc.V0-a.V).Normalized();
                        double gap=Max(Acos(Clamp(r.Dot(vin.Normalized()))),Acos(Clamp(r.Dot(q.Normalized()))))-limit;
                        if(gap<bestGap){bestGap=gap;phi=angle;}
                    }
                }
                x[k+1]=bestGap==Inf?.001+2*PI*((seed*0.61803398875)%1):phi;
            }
            for(int i=0;i<x.Length;i++)x[i]=Max(p.Lower[i],Min(x[i],p.Upper[i]));
            return x;
        }
    }
    static readonly System.Reflection.MethodInfo addHit=typeof(PlanningJob).GetMethod("Add",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);
    static string Attempt(Batch b,int seed,int m,bool grid,int generations,int poolSize,int date,bool diagnose=false){
        var p=new MgaProblem(b.seq,m>0?b.order.Budget:job.Budget,altitudeMeters:b.seq.Select(Height).ToArray(),vessel:job.Vessel,t0:job.Start,launchWindow:job.Width);
        if(m>0)p.SetReturn(b.Pair,m);
        p.PrepareSearch();
        double[] init=grid?b.Seed(m,seed,p):null;
        var candidates=DifferentialEvolution.Top(p,seed,generations,poolSize,default,out _,init);
        PlanningJob local=null;
        double best=Inf;
        string details="-";
        int closed=0,safe=0,chosen=-1,index=0;
        double rawMinimum=Inf,rawTotal=Inf;
        foreach(var c in candidates){
            index++;
            var tr=m>0?ResonantReturn.Close(p,c.X,job.Catalog,default):
                TrajectoryRefiner.Refine(p,c.X,catalog:job.Catalog,windowSeconds:3000);
            if(tr.Status!=SolverStatus.Success)continue;
            closed++;
            if(LunarPolicy.Scan(b.seq,tr,job.Tree,default).Count!=0)continue;
            local??=Make("Jool",date,false);
            local.Workers=1;
            local.Results.Clear();
            var hit=new RouteHit(b.seq,tr,c.Score.DeltaV,seed,c.X);
            addHit.Invoke(local,new object[]{b.seq,tr,hit});
            local.Polish(default);
            var result=local.Results.Single();
            double price=Cost(result);
            safe++;
            if(tr.DeltaV<rawMinimum){rawMinimum=tr.DeltaV;rawTotal=price;}
            if(price>=best)continue;
            chosen=index;
            best=price;
            details=$"{result.Plan.selectedMoon??"-"} {tr.DeltaV:R} {tr.Residual:R} {tr.Tau[0]:R} {tr.Tau.Last()-tr.Tau[0]:R} "+string.Join(",",c.X.Select(z=>z.ToString("R")));
        }
        if(diagnose)details=$"{rawMinimum:R} {rawTotal:R} {chosen} {safe} {details}";
        return $"{b.name} {seed} {m} {(grid?1:0)} {generations} {poolSize} {candidates.Length} {closed} {local?.Results.Count??0} {best:R} {details}";
    }
    static void Renew(string[] args){
        int date=int.Parse(args[2]);
        string file="renew/"+date;
        var all=File.ReadAllLines(file+".lst").ToDictionary(n=>n,n=>{
            var seq=n.Split('-').Select(s=>job.Catalog.Single(b=>b.Name==s)).ToArray();
            return new Batch{name=n,seq=seq,order=new OrderedSearch(seq,false)};
        });
        foreach(var row in File.ReadLines(file+".seeds")){
            var f=row.Split(' ');all[f[1]].dates[int.Parse(f[2])]=f.Skip(4).Select(double.Parse).ToArray();
        }
        foreach(var row in File.ReadLines("reference/Jool "+date+".txt").Concat(date==0?File.ReadLines("replay.txt"):Array.Empty<string>())){
            var f=row.Split(' ');
            if(f.Length>2&&all.TryGetValue(f[1],out var b))b.best=Min(b.best,double.Parse(f[2]));
        }
        foreach(var b in all.Values)b.anchor=b.best;
        var active=all.Values.ToList();
        if(args[0]=="renew" && active.Any(b=>File.Exists(file+"-"+b.name+".log")))
            throw new IOException("Use a fresh output directory for a new run.");
        if(args[0]=="extra")active.RemoveAll(b=>File.Exists(file+"-"+b.name+".log"));
        if(args[0]=="probe"){
            var list=DepthBudget.Select(job.From,job.To,job.Via,5,44,job.Budget,new SearchReport(),new SearchPerf(),default);
            foreach(var seq in list)Console.WriteLine("DEPTH "+Name(seq));
            var trials=File.ReadLines(file+".probe").Select(l=>l.Split(' ')).ToArray();
            Parallel.ForEach(trials,parallel,f=>Console.WriteLine("PROBE "+Attempt(all[f[0]],int.Parse(f[1]),int.Parse(f[2]),f[3]=="1",int.Parse(f[4]),int.Parse(f[5]),date,true)));
            return;
        }
        for(int round=0;active.Count>0;round++){
            int batch=8;
            var trials=active.SelectMany(b=>Enumerable.Range(0,batch).SelectMany(i=>new[]{false,true}.Select(grid=>(b,i,grid)))).ToArray();
            Parallel.ForEach(trials,parallel,t=>{
                int k=round*batch+t.i;
                var b=t.b;
                int m=b.Pair>0?1+k%2:0;
                string path=file+"-"+b.name+".log";
                string log=Attempt(b,10001+k,m,t.grid,96,12,date);
                lock(b){
                    File.AppendAllText(path,log+Environment.NewLine);
                    b.best=Min(b.best,double.Parse(log.Split(' ')[9]));
                }
            });
            foreach(var b in active){
                if(b.best+.1<=b.anchor && !double.IsInfinity(b.best)){b.stale=0;b.anchor=b.best;}
                else b.stale++;
            }
            if(round>=2)active.RemoveAll(b=>b.stale>=2);
            Console.WriteLine($"ROUND {date} {round+1} {active.Count} {DateTime.UtcNow:O}");Console.Out.Flush();
        }
    }
}

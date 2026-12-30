using MGA_PC.Search;
using System.Diagnostics;
using static System.Math;
namespace MGA_PC;
static partial class Study {
    // Bounds include all valid time grids, even if a range contains holes.
    sealed class Window {
        public double lo=Inf,hi=-Inf,min=Inf,max;
        public void Include(double a,double b,double c,double d){
            lo=Min(lo,a);hi=Max(hi,b);min=Min(min,c);max=Max(max,d);
        }
    }
    static Window[,,] windows;
    static double horizon,lossCap;
    static List<int[]> sequences;
    static Node[][] calendar;
    static void Domains(int factor){
        bodies=job.Catalog.Where(b=>Hierarchy.Useful(b)||b==job.To||b==job.From).OrderBy(b=>b.Axis).ToArray();
        N=bodies.Length; start=Array.IndexOf(bodies,job.From);goal=Array.IndexOf(bodies,job.To);
        moons=job.Tree.Children(job.To.Name).Where(LunarPolicy.Massive).ToArray();
        rmin=bodies.Select(b=>b.Radius+Height(b)).ToArray();
        safe=PeriapsisSafety.ComputeSafePeriapsisRadius(job.To);
        parking=new ParkingEstimate(job.Vessel.Value,job.From,rmin[start]);
        step=bodies.Select(b=>Arrival.Period(b)/Ceiling(2*PI*Sqrt(Sqrt(b.CentralMu/b.Axis)/160))*factor).ToArray();
        foreach(var m in moons){
            var h=m.Epoch.R.Cross(m.Epoch.V);
            double ecc=(m.Epoch.V.Cross(h)/m.CentralMu-m.Epoch.R.Normalized()).Norm;
            double rp=m.Axis*(1-ecc);
            double vm=rp>0?Sqrt(m.CentralMu*(1+ecc)/rp):Inf;
            lossCap=Max(lossCap,vm*Sqrt(m.Mu/MoonBrake.SafeRadius(m,Arrival.Margin(m))));
        }
        windows=new Window[5,N,N];sequences=new List<int[]>();
        var path=new List<int>{start};
        void Visit(){
            if(path.Last()==goal){
                int[] ids=path.ToArray();
                var seq=ids.Select(i=>bodies[i]).ToArray();
                if(!Allowed(seq))return;
                var p=new MgaProblem(seq,job.Budget,altitudeMeters:seq.Select(Height).ToArray(),
                    vessel:job.Vessel,t0:job.Start,launchWindow:job.Width);
                double min=p.Lower.Skip(1).Sum(),max=Min(job.Budget,p.Upper.Skip(1).Sum());
                if(min>max)return;
                sequences.Add(ids);
                horizon=Max(horizon,max);
                double preMin=0,preMax=0;
                for(int k=1;k<ids.Length;k++){
                    // Backward latest time still allowing all suffix minima.
                    double latest=Min(preMax,max-(min-preMin));
                    (windows[k-1,ids[k-1],ids[k]]??=new Window()).Include(job.Start+preMin,
                        job.Start+job.Width+latest,p.Lower[k],Min(p.Upper[k],max-min+p.Lower[k]));
                    preMin+=p.Lower[k]; preMax+=p.Upper[k];
                }
                Console.WriteLine($"DOMAIN {Name(seq)} {min:R} {max:R}");
                return;
            }
            if(path.Count>=6)return;
            for(int b=0;b<N;b++)if(b!=path.Last()){
                path.Add(b);Visit();path.RemoveAt(path.Count-1);
            }
        }
        Visit();
        if(filter=="short")horizon=Min(horizon,500000000);
        calendar=bodies.Select((b,i)=>Enumerable.Range(0,1+(int)((job.Width+horizon)/step[i]))
            .Select(j=>new Node{b=i,t=job.Start+j*step[i],state=b.At(job.Start+j*step[i])}).ToArray()).ToArray();
        nodes=calendar.SelectMany(x=>x).ToArray();
        Console.WriteLine($"DOMAINS {sequences.Count} horizon={horizon:R} budget={job.Budget:R} nodes={nodes.Length} energy={lossCap:R}");
    }
    static double Energy(double speed){
        double mu=job.To.Mu,pe=rmin[goal],e=speed*speed/2-lossCap;
        if(e<=-mu/(2*pe))return 0;
        return Min(Sqrt(speed*speed+2*mu/pe)-Sqrt(mu/pe),(e+mu/(2*pe))/Sqrt(2*(e+mu/safe)));
    }
    static bool Range(Node n,int b,int depth,out int lo,out int hi){
        var w=windows[depth,n.b,b];
        lo=hi=-1;
        if(w==null||n.t<w.lo-1e-5||n.t>w.hi+1e-5)return false;
        lo=Max(0,(int)Ceiling((n.t-job.Start+w.min-1e-5)/step[b]));
        hi=Min(calendar[b].Length-1,(int)Floor((n.t-job.Start+w.max+1e-5)/step[b]));
        return lo<=hi;
    }
    static void Reach(){
        // Exact connectivity on the relaxed layered graph with no Lambert calls.
        foreach(var n in nodes){n.pre=n.b==start&&n.t<=job.Start+job.Width?1:0;n.post=n.b==goal?63:0;}
        for(int k=0;k<5;k++){
            for(int b=0;b<N;b++){
                int[] diff=new int[calendar[b].Length+1];
                foreach(var n in nodes)if((n.pre&(1<<k))!=0&&Range(n,b,k,out int lo,out int hi)){
                    diff[lo]++;diff[hi+1]--;
                }
                int active=0;
                for(int i=0;i<calendar[b].Length;i++)if((active+=diff[i])>0)calendar[b][i].pre|=2<<k;
            }
        }
        for(int k=4;k>=0;k--){
            for(int b=0;b<N;b++){
                int[] count=new int[calendar[b].Length+1];
                for(int i=0;i<calendar[b].Length;i++)count[i+1]=count[i]+((calendar[b][i].post&(2<<k))!=0?1:0);
                foreach(var n in nodes)if((n.pre&(1<<k))!=0&&Range(n,b,k,out int lo,out int hi)&&count[hi+1]>count[lo])
                    n.post|=1<<k;
            }
        }
    }
    // The vector frontier is kept only for reachable prefixes. Alternatives
    // sharing a final edge are reconstructed from all compatible predecessors.
    sealed class Link {
        public Node from,to;
        public End p,q;
        public double w,land;
        public List<Link> prior;
        public int id;
    }
    static List<Link> finals=new();
    static long lamberts,unknown;
    static void Forward(double cap){
        var current=new Dictionary<Node,List<Link>>();
        foreach(var n in calendar[start])if(n.enabled&&(n.pre&n.post&1)!=0)current.Add(n,null);
        int id=0;
        bool profile=Environment.GetEnvironmentVariable("FRONT")=="1";
        if(profile)Console.WriteLine($"MARK start {Stopwatch.GetTimestamp()} {Stopwatch.Frequency}");
        int gen0=GC.CollectionCount(0),gen1=GC.CollectionCount(1);
        long started=GC.GetTotalMemory(false),peak=started;
        long totalL=0,totalJ=0,totalA=0,totalT=0,totalS=0,allocated=0;
        double elapsed=0;
        var getter=typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread",Type.EmptyTypes);
        var getBytes=getter==null?null:(Func<long>)Delegate.CreateDelegate(typeof(Func<long>),getter);
        long beforeAllocation=getBytes?.Invoke()??0;
        for(int k=0;k<5;k++){
            var sources=current.Keys.OrderBy(n=>n.b).ThenBy(n=>n.t).ToArray();
            var outbox=new List<Link>[sources.Length];
            var timer=Stopwatch.StartNew();
            Parallel.For(0,sources.Length,parallel,i=>{
                long before=getBytes?.Invoke()??0;
                long tick=Stopwatch.GetTimestamp(),lTicks=0,jTicks=0,aTicks=0,ns=0;
                if(Meter.Alloc)Meter.scope(3);
                var n=sources[i];var prior=current[n];
                var row=outbox[i]=new List<Link>();
                long solves=0,bad=0;
                for(int b=0;b<N;b++){
                    if(!Range(n,b,k,out int lo,out int hi))continue;
                    for(int j=lo;j<=hi;j++){
                        Node dest=calendar[b][j];
                        if(!dest.enabled||(dest.post&(2<<k))==0)continue;
                        solves++;
                        bool sample=profile;
                        long begin=sample?Stopwatch.GetTimestamp():0;
                        if(LambertIzzo.Single(n.state.R,dest.state.R,bodies[n.b].CentralMu,dest.t-n.t,out var arc)!=SolverStatus.Success){bad++;continue;}
                        long endLam=sample?Stopwatch.GetTimestamp():0;
                        var v=arc.V0-n.state.V;var u=arc.V1-dest.state.V;
                        if(!(v.NormSq>0&&u.NormSq>0)){bad++;continue;}
                        var q=new End(v,n.b);
                        double best=prior==null?parking.Estimate(v).DeltaV:Inf;
                        double land=b==goal?Energy(u.Norm):0;
                        if(prior!=null)foreach(var l in prior){
                            if(l.w>=best)break;
                            if(l.w+Abs(l.p.speed-q.speed)<best)best=Min(best,l.w+Gap(l.p,q));
                        }
                        long endJoin=0;
                        if(sample){
                            endJoin=Stopwatch.GetTimestamp();ns++;
                            lTicks+=endLam-begin;jTicks+=endJoin-endLam;
                        }
                        if(best==Inf||best+land>cap)continue;
                        row.Add(new Link{from=n,to=dest,p=new End(u,b),q=q,w=best,land=land,prior=prior});
                        if(sample)aTicks+=Stopwatch.GetTimestamp()-endJoin;
                    }
                }
                Interlocked.Add(ref totalT,Stopwatch.GetTimestamp()-tick);
                Interlocked.Add(ref totalL,lTicks);Interlocked.Add(ref totalJ,jTicks);
                Interlocked.Add(ref totalA,aTicks);Interlocked.Add(ref totalS,ns);
                if(getBytes!=null)Interlocked.Add(ref allocated,getBytes()-before);
                if(Meter.Alloc)Meter.scope(0);
                Interlocked.Add(ref lamberts,solves);Interlocked.Add(ref unknown,bad);
            });
            if(Meter.Alloc)Meter.scope(4);
            elapsed+=timer.Elapsed.TotalSeconds;
            current=new Dictionary<Node,List<Link>>();
            foreach(var row in outbox)foreach(var l in row){
                l.id=id++;
                if(l.to.b==goal)finals.Add(l);
                else{
                    if(!current.TryGetValue(l.to,out var list))current[l.to]=list=new List<Link>();
                    list.Add(l);
                }
            }
            foreach(var list in current.Values)list.Sort((a,b)=>a.w!=b.w?a.w.CompareTo(b.w):a.id.CompareTo(b.id));
            long managed=GC.GetTotalMemory(false);peak=Max(peak,managed);
            if(profile)Console.WriteLine($"HEAP {k} {managed} {id} {current.Count} {outbox.Sum(x=>(long)x.Capacity)} {current.Values.Sum(x=>(long)x.Capacity)}");
            Console.WriteLine($"FRONT {k} sources={sources.Length} solves={lamberts} links={id} finals={finals.Count} unknown={unknown}");
            Console.Out.Flush();
            if(Meter.Alloc)Meter.scope(0);
        }
        if(profile){
            Console.WriteLine($"MARK end {Stopwatch.GetTimestamp()} {Stopwatch.Frequency}");
            double f=elapsed/totalT;
            Console.WriteLine($"BREAKDOWN parallel={elapsed:F4} sample={totalS} Lambert={totalL*f:F4} join={totalJ*f:F4} insert={totalA*f:F4} remaining={elapsed-(totalL+totalJ+totalA)*f:F4}");
            Console.WriteLine($"MEMORY GC0={GC.CollectionCount(0)-gen0} GC1={GC.CollectionCount(1)-gen1} start={started} peak={peak} allocated={allocated} main={(getBytes?.Invoke()??0)-beforeAllocation}");
        }
    }
    static void Regions(string[] args){
        var wall=Stopwatch.StartNew();var watch=Stopwatch.StartNew();
        if(Meter.Alloc)Meter.scope(1);
        Domains(args[0]=="tiny"?int.Parse(args[5]):1);
        if(args.Length>6){
            // Verification fixture: induced grid only, no reference costs or choices.
            foreach(var n in nodes)n.enabled=false;
            foreach(var l in File.ReadLines(args[6]).Where(s=>s.StartsWith("BEST ")).Take(5)){
                var f=l.Split(' ');var seq=f[1].Split('-');var x=f[14].Split(',').Select(double.Parse).ToArray();
                double t=-job.Start;
                for(int i=0;i<x.Length;i++){
                    t+=x[i];int b=Array.FindIndex(bodies,v=>v.Name==seq[i]);
                    calendar[b][(int)Round(t/step[b])].enabled=true;
                }
            }
            Console.WriteLine($"FIXTURE {nodes.Count(n=>n.enabled)}");
        }
        if(Meter.Alloc)Meter.scope(2);
        Reach();
        if(Meter.Alloc)Meter.scope(0);
        Console.WriteLine($"TIME temporal {watch.Elapsed.TotalSeconds:F4}");
        watch.Restart();Forward(double.Parse(args[4]));
        Console.WriteLine($"TIME forward {watch.Elapsed.TotalSeconds:F4}");
        if(args[0]!="audit")Enumerate(args,double.Parse(args[4]));
        Meter.Summary();
        Console.WriteLine($"TIME total {wall.Elapsed.TotalSeconds:F4}");
    }
}

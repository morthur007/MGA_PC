using MGA_PC.KSP;
using MGA_PC.Search;
using static System.Math;
namespace MGA_PC;
static partial class Study
{
    static partial void Run(string[] args)
    {
        if(args[0]=="dates"){
            seedsFor=new HashSet<string>(File.ReadAllLines("renew/"+args[2]+".lst"));
            if(args.Length>5)targetRoute=args[5].Split('-');
            Grid(args);return;
        }
        if(args[0]=="baseline"){
            var r=RouteSearcher.Run(job.From,job.To,job.Via,job.Catalog,Height,maxLegs:5,maxSequences:44,
                budget:job.Budget,milliseconds:int.MaxValue,vessel:job.Vessel,capture:true,t0:job.Start,
                launchWindow:job.Width,hierarchy:job.Tree,workers:8,seeds:new[]{42,43,44,45});
            foreach(var h in r.Ranked)
                addHit.Invoke(job,new object[]{h.Sequence,h.Path,h});
            job.Polish(default);
            foreach(var a in job.Results.OrderBy(Cost)){
                var h=r.Ranked.Single(z=>z.Path==a.Path);
                Console.WriteLine($"BASE {Name(a.Bodies)} {Cost(a):R} {h.Seed} {a.Plan.selectedMoon??"-"} {a.Path.DeltaV:R} {h.SecondaryMoonEncounters.Count}");
            }
            return;
        }
        if(args[0]=="extra"||args[0]=="renew"||args[0]=="probe"){Renew(args);return;}
        if(args[0]=="original"){
            var seq=args[4].Split('-').Select(n=>job.Catalog.Single(b=>b.Name==n)).ToArray();
            for(int i=42;i<46;i++){
                var order=new OrderedSearch(seq,false){QueuedSeed=i};
                var h=RouteSearcher.Run(job.From,job.To,job.Via,job.Catalog,Height,maxLegs:5,budget:job.Budget,
                    milliseconds:int.MaxValue,vessel:job.Vessel,capture:true,t0:job.Start,launchWindow:job.Width,
                    hierarchy:job.Tree,ordered:order).Ranked.FirstOrDefault();
                if(h==null)continue;
                job.Results.Clear();
                typeof(PlanningJob).GetMethod("Add",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)
                    .Invoke(job,new object[]{seq,h.Path,h});
                job.Polish(default);
                Console.WriteLine($"ORIGINAL {args[4]} {Cost(job.Results.Single()):R} {i} {h.Path.Tau.Last()-h.Path.Tau[0]:R}");
            }
            return;
        }
        if(args[0]=="retry"){Retry(args.Skip(4));return;}
        if(args[0]=="inspect"){
            targetRoute=args[5].Split('-');
            slack=double.Parse(args[6])*PI/180;
            Grid(args);
            return;
        }
        if(args[0]=="grid"){Grid(args);return;}
        var file="reference/"+(args[3]=="opm"?"Opm":args[1]+" "+args[2])+".txt";
        foreach(var line in File.ReadLines(file).Where(l=>l.StartsWith("G ")))
        {
            var f=line.Split(' ');
            var seq=f[1].Split('-').Select(name=>job.Catalog.Single(b=>b.Name==name)).ToArray();
            var order=new OrderedSearch(seq,false){QueuedSeed=int.Parse(f[4])};
            var result=RouteSearcher.Run(job.From,job.To,job.Via,job.Catalog,Height,maxLegs:5,budget:order.Budget,
                milliseconds:int.MaxValue,vessel:job.Vessel,capture:true,t0:120,launchWindow:job.Width,hierarchy:job.Tree,ordered:order);
            var hit=result.Ranked.FirstOrDefault();
            if(hit==null){Console.WriteLine("FAIL "+line);continue;}
            job.Results.Clear();
            typeof(PlanningJob).GetMethod("Add",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)
                .Invoke(job,new object[]{seq,hit.Path,hit});
            job.Polish(default);
            var tr=hit.Path; int k=tr.Pair;
            var z=tr.Solution;
            Vec3d V(int i)=>new Vec3d(z[i],z[i+1],z[i+2]);
            var b=seq[k];
            var a=b.At(tr.Tau[k]);
            var p=V(6*k-3); var q=V(6*k+6);
            var r=V(6*k);
            double floor=b.Radius+Height(b);
            var data=Roots(b,a,p,q,r,tr.Years,floor);
            var control=Roots(b,a,p,q,r,tr.Years,floor,true).Split(' ')[2];
            double drift=Acos(Clamp(V(6*k+3).Normalized().Dot(r.Normalized())))*180/PI;
            Console.WriteLine($"G {f[1]} {tr.Years} {Cost(job.Results.Single())-double.Parse(f[2]):R} {data} {tr.Tau.Last()-tr.Tau[0]:F1} {tr.Tau[0]:F1} {job.Width:F1} {control} {drift:F5}");
        }
    }
    static void Retry(IEnumerable<string> names){
        foreach(var name in names){
            var seq=name.Split('-').Select(n=>job.Catalog.Single(b=>b.Name==n)).ToArray();
            var results=new RouteHit[8];
            Parallel.For(0,8,parallel,i=>{
                var order=new OrderedSearch(seq,false){QueuedSeed=501+i};
                results[i]=RouteSearcher.Run(job.From,job.To,job.Via,job.Catalog,Height,maxLegs:5,budget:job.Budget,
                    milliseconds:int.MaxValue,vessel:job.Vessel,capture:true,t0:job.Start,launchWindow:job.Width,
                    generations:96,topK:12,hierarchy:job.Tree,ordered:order).Ranked.FirstOrDefault();
            });
            job.Results.Clear();
            foreach(var h in results.Where(h=>h!=null&&h.SecondaryMoonEncounters.Count==0)){
                typeof(PlanningJob).GetMethod("Add",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)
                    .Invoke(job,new object[]{seq,h.Path,h});
            }
            job.Polish(default);
            foreach(var r in job.Results.OrderBy(Cost).Take(1)){
                var h=results.Single(t=>t?.Path==r.Path);
                Console.WriteLine($"REPLAY {name} {Cost(r):R} {h.Seed} {r.Path.Residual:R} {r.Path.Tau[0]:R} {r.Path.Tau.Last()-r.Path.Tau[0]:R} {r.Plan.selectedMoon}");
            }
            if(job.Results.Count==0)Console.WriteLine("EMPTY "+name);
        }
    }
    static partial void Grid(string[] args);
    static double Clamp(double x)=>Max(-1,Min(1,x));
    static string Roots(BodySnapshot b,StateVector a,Vec3d p,Vec3d q,Vec3d r,int m,double floor,bool actual=false)
    {
        double u=p.Norm, v=a.V.Norm;
        var h=a.V/v; p=p/u;q=q.Normalized();r=r.Normalized();
        var y=h.Cross(p).Normalized();var x=y.Cross(h);
        double exact=Atan2(r.Dot(y),r.Dot(x));
        double c=(b.CentralMu*(2/a.R.Norm-1/(b.Axis*Pow(m,2d/3)))-v*v-u*u)/(2*v*u);
        if(actual)c=h.Dot(r);
        double s=Sqrt(Max(0,1-c*c));
        Vec3d Dir(double t)=>c*h+s*(Cos(t)*x+Sin(t)*y);
        double G(double t){
            var w=Dir(t);
            return h.Dot((1-q.Dot(w))*p.Cross(w)+(1-p.Dot(w))*q.Cross(w));
        }
        double lo=2*Flyby.Half(u,b.Mu,b.Soi),hi=2*Flyby.Half(u,b.Mu,floor);
        double err=double.PositiveInfinity,raw=err,violation=err;
        int roots=0,valid=0;
        double prev=G(-PI);
        for(int i=1;i<=7200 && Abs(c)<1;i++){
            double a0=-PI+(i-1)*PI/3600,b0=-PI+i*PI/3600,val=G(b0);
            if ((prev<0)!=(val<0)){
                for(int k=0;k<46;k++){
                    double mid=(a0+b0)/2;
                    if((prev<0)==(G(mid)<0))a0=mid;else b0=mid;
                }
                var w=Dir(b0);double t1=Acos(Clamp(w.Dot(p))),t2=Acos(Clamp(w.Dot(q)));
                double e=Abs(Atan2(Sin(b0-exact),Cos(b0-exact)));
                roots++;
                var miss=Max(lo-Min(t1,t2),Max(t1,t2)-hi);
                if(e<raw){raw=e;violation=miss;}
                if(miss<=1e-10){valid++;err=Min(err,e);}
            }
            prev=val;
        }
        double d=180/PI;
        return $"{b.Name} {exact*d:F6} {err*d:F6} {raw*d:F6} {violation*d:F6} {roots} {valid} {G(exact):G7} {(Acos(Clamp(c))-Acos(Clamp(h.Dot(r))))*d:F6} {c:R} {h.Dot(r):R} {u:F4}";
    }
}

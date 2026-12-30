// SPDX-License-Identifier: MPL-2.0
using MGA_PC.KSP;
using MGA_PC.Search;
using System.Diagnostics;
using static System.Math;
namespace MGA_PC;
static partial class Study
{
    static string Name(BodySnapshot[] seq) => string.Join("-", seq.Select(b => b.Name));
    static double Cost(PlanningJob.Result r) => r.Plan.nodes.Sum(n => EjectionPlan.Read(n.burn).Norm);
    static PlanningJob Make(string dest, double dt,bool opm)
    {
        var raw = new Hierarchy();
        if(opm) Opm(raw); else Load(raw);
        var tree = new Hierarchy();
        foreach (var parent in new[] { "Sun" }.Concat(raw.Children("Sun").Select(b => b.Name)))
            foreach (var b in raw.Children(parent))
                tree.Add(parent, dt == 0 ? b : new BodySnapshot(b.Name, b.Mu, b.Radius, b.Atmosphere, b.Soi, b.At(dt), b.CentralMu, b.CentralRadius, b.ReferenceUT + dt, b.TerrainRadius));
        var cat = tree.Children("Sun");
        var to = cat.Single(b => b.Name == dest);
        var from = cat.Single(b => b.Name == "Kerbin");
        KeplerPropagator.Propagate(Ship, from.Mu, dt, out var v);
        var job = new PlanningJob { From = from, To = to, Catalog = cat, Via = cat.Where(b => b != to).ToArray(), Tree = tree, Name = "Stock", Parent = "Sun", Vessel = dt == 0 ? (opm ? OpmShip : Ship) : v, Apo = null, Grid = false, Dsm = false, AutomaticBudget = true, Start = 120, AutoMargin = true, Margin = Arrival.Margin(to), Capture = true, Workers = 8, Multi = true, Legs = 5, EncounterLimit = 6, Milliseconds = int.MaxValue };
        job.FixedCircle = PeriapsisSafety.CircularRadius(to, job.Margin, dest == "Jool" ? 15000 : 0, false, out _);
        job.Budget = Arrival.Budget(from, to, 5);
        job.Width = Arrival.Window(from, to);
        return job;
    }

    internal static void B1(){
        foreach(var row in new[]{
            ("j0",0,"Kerbin-Eve-Kerbin-Kerbin-Jool",49),
            ("j100",100,"Kerbin-Eve-Kerbin-Kerbin-Jool",45),
            ("j200",200,"Kerbin-Eve-Kerbin-Kerbin-Jool",43),
            ("moho",0,"Kerbin-Eve-Eve-Moho",1073),
            ("opm",0,"Kerbin-Eve-Eve-Kerbin-Jool-Neidon",2097)}){
            var names=row.Item3.Split('-');
            var job=Make(names.Last(),21600d*row.Item2,row.Item1=="opm");
            var seq=names.Select(s=>job.Catalog.Single(b=>b.Name==s)).ToArray();
            var order=new OrderedSearch(seq,false){QueuedSeed=row.Item4};
            var candidates=new List<PlanningJob.Entry>();
            var rejected=new List<(double[] x,int seed,int years,double cost)>();
            RouteSearcher.Run(job.From,job.To,job.Via,job.Catalog,job.Height,maxLegs:5,budget:order.Budget,
                vessel:job.Vessel,t0:job.Start,launchWindow:job.Width,hierarchy:job.Tree,
                single:seq,ordered:order,validated:hit=>{
                    var copy=job.Fork();copy.Add(seq,hit.Path,hit);copy.Polish(default);
                    var entry=new PlanningJob.Entry(copy.Results.Single(),"test","test");
                    if(PlanningJob.Stream.Reproducible(job,entry,default,out _))candidates.Add(entry);
                },failedReturn:(x,id,m,c)=>rejected.Add((x,id,m,c)));
            Console.WriteLine($"ARCHIVE {row.Item1} valid={candidates.Count} rejects={rejected.Count}");
            using(var file=new StreamWriter($"b1/reject-{row.Item1}.csv")){
                file.WriteLine("seed,ratio,pointCost,status,reason,iterations,disposition");
                foreach(var miss in rejected){
                    var problem=new MgaProblem(seq,order.Budget,altitudeMeters:seq.Select(job.Height).ToArray(),vessel:job.Vessel,t0:job.Start,launchWindow:job.Width);
                    problem.SetReturn(order.PairIndex,miss.years);
                    var t=ResonantReturn.Close(problem,miss.x,job.Catalog,default);
                    file.WriteLine($"{miss.seed},{miss.years},{miss.cost:R},{t.Status},{t.Hazard},{t.Iterations},no anchor");
                }
            }
            if(candidates.Count==0)continue;
            var win=candidates.OrderBy(t=>t.Cost).First().Row;
            var q=win.Plan;
            var p=new MgaProblem(seq,order.Budget,altitudeMeters:q.altitudes,vessel:job.Vessel,t0:job.Start,launchWindow:job.Width);
            p.SetReturn(q.resonantPair,q.returnYears);
            Measure(row.Item1,q,seq,job.Vessel.Value,job.Tree,p,q.seed,win.Path);
        }
    }
    internal static void Measure(string name,FlightPlan q,BodySnapshot[] seq,StateVector ship,Hierarchy tree,MgaProblem p,double[] x,Trajectory b){
        int k=q.resonantPair,n=seq.Length,d=6*(n-1);
        var catalog=tree.Children(q.departure.parent);
        var auto=name!="Probe";
        var moons=tree.Children(seq.Last().Name);
        var job=new PlanningJob{Tree=tree,From=seq[0],To=seq.Last(),Name="test",Parent=q.departure.parent,
            Catalog=catalog,Vessel=ship,Workers=1,Width=p.Upper[0],Budget=p.Budget,Margin=q.Brake?.Margin??Arrival.Margin(seq.Last()),
            AutoMargin=auto,Parking=q.parkingRadius,Apo=q.captureApo>0?q.captureApo:null,Capture=true,Dsm=true,
            FixedCircle=q.parkingRadius>0?0:seq.Last().Radius+q.altitudes.Last()};
        using var log=new StreamWriter($"b1/{name}.csv");
        log.WriteLine("method,leg,iter,total,moon,dvx,dvy,dvz,dv,f,delta,phi,u,v,dE,period1,period2,cond,rank,branch,cw,revs,ms,allocated,openLegs,openMaxEntryM,openMaxPeM,delay,positionReplayM,splitMaxM,feedbackLegs,feedbackMaxEntryM,feedbackMaxPeM,feedbackStatus,feedbackMaxDt,feedbackMaxDv");
        var watch=new Stopwatch();
        long allocated=0;
        int count=0,total=0,rank=0,leg=-1,limit=0;
        double cond=0,best=double.PositiveInfinity;
        string mode="";
        var reasons=new Dictionary<string,int>();
        void Reject(Trajectory t,string why){
            count++;var r=(t?.Status.ToString()??"no solve")+":"+why;
            reasons[r]=reasons.GetValueOrDefault(r)+1;
        }
        double Period(StateVector a){
            double r=2/a.R.Norm-a.V.NormSq/p.Mu;
            return r>0?2*PI/Sqrt(p.Mu*r*r*r):double.NaN;
        }
        double Validate(RouteHit hit){
            var t=hit.Path;
            var copy=job.Fork();copy.Add(seq,t,hit);
            var row=copy.Results.Single();
            row.Plan.altitudes=q.altitudes;
            copy.Polish(default);
            var plan=row.Plan;
            if(t.Split!=null){
                var node=plan.nodes.Single(a=>a.kind=="DSM");
                var applied=NodeChain.TargetDsm(plan,node,t.Legs[k].Dsm.Before,p.Mu);
                if(applied.closedLoopCorrectionDv>1e-5){Reject(t,"node");return double.PositiveInfinity;}
                var check=ResonantReturn.Split(p,x,catalog,default,t.Solution,t.Split);
                if(check.Status!=SolverStatus.Success || (check.Legs[k].Dsm.Burn-t.Legs[k].Dsm.Burn).Norm>1e-5){
                    Reject(t,"split replay");return double.PositiveInfinity;
                }
            } if(!PlanningJob.Stream.Reproducible(job,new PlanningJob.Entry(row,"x","x"),default,out var why)){
                Reject(t,why.StartsWith("DSM")?why:"refit");return double.PositiveInfinity;
            }
            var cost=new PlanningJob.Entry(row,"x","x").Cost;
            if(cost<best && mode=="B"){
                File.WriteAllText($"b1/plan-{name}.json",System.Text.Json.JsonSerializer.Serialize(plan,
                    new System.Text.Json.JsonSerializerOptions{IncludeFields=true,IgnoreReadOnlyProperties=true}));
            }
            count++;total++;best=Min(best,cost);
            var l=t.Legs[k];
            var burn=leg>=0?t.Legs[leg].Dsm:default;
            var a=t.Split;
            double U(int j)=>Sqrt(t.Solution.Skip(j).Take(3).Sum(y=>y*y));
            double change=(l.Dsm.After.V.NormSq-l.Dsm.Before.V.NormSq)/2;
            var v=burn.Burn;
            BallisticReplay[] full;
            try{full=BallisticReplay.Run(seq,t).Where(r=>r!=null).ToArray();}
            catch(ArithmeticException){full=Array.Empty<BallisticReplay>();}
            var feedback=Array.Empty<BallisticReplay>();
            string status="ok";
            try{
                feedback=BallisticReplay.WithNodes(seq,t,plan)
                    .Where(r=>r!=null).ToArray();
                if(feedback.Length!=n-1)status="missing";
                else if(feedback.Where((a,i)=>!a.OnTarget(t.Legs[i].End)).Any())status="accuracy";
            }catch(Exception err) when(err is ArithmeticException || err is InvalidOperationException){
                status=err.Message.Replace(","," ");
            }
            log.WriteLine($"{mode},{leg},{t.Iterations},{cost:R},{plan.selectedMoon},{v.X:R},{v.Y:R},{v.Z:R},{v.Norm:R},{(leg<0?0:burn.Offset/(t.Legs[leg].End-t.Legs[leg].Start)):R},{a?.Delta:R},{a?.Phi:R},{U(6*k):R},{U(6*k+3):R},{change:R},{Period(l.Departure):R},{Period(a==null?l.Arrival:l.Dsm.After):R},{cond:R},{rank},{a?.Index},{a?.Clockwise},{a?.Revs},{watch.Elapsed.TotalMilliseconds},{GC.GetTotalAllocatedBytes(false)-allocated},{full.Length},{full.Select(r=>r.EntryError).DefaultIfEmpty().Max()},{full.Select(r=>Abs(r.PeError)).DefaultIfEmpty().Max()},{t.Tau[k+1]-t.Tau[k]-b.Years*Arrival.Period(seq[k])},{t.Legs.Max(o=>o.PositionResidual)},{l.PositionResidual},{feedback.Length},{feedback.Select(o=>o.EntryError).DefaultIfEmpty().Max()},{feedback.Select(o=>Abs(o.PeError)).DefaultIfEmpty().Max()},{status},{feedback.Select((o,i)=>Abs(o.EntryTime-t.Legs[i].End)).DefaultIfEmpty().Max()},{feedback.Select(o=>o.EntryVelocityError).DefaultIfEmpty().Max()}");
            return cost;
        }
        void Run(string label,Action fn){
            mode=label;best=double.PositiveInfinity;count=total=rank=0;cond=0;
            reasons.Clear();allocated=GC.GetTotalAllocatedBytes(true);
            long rss=Environment.WorkingSet;
            watch.Restart();fn();watch.Stop();
            Console.WriteLine($"RESULT {name} {mode} {count} {total} {best:R} {watch.Elapsed.TotalMilliseconds:F1} {GC.GetTotalAllocatedBytes(true)-allocated} {Environment.WorkingSet-rss} {string.Join("|",reasons.Select(e=>e.Key+"="+e.Value))}");
            log.Flush();
        }
        void Observe(double[,] j)=>(rank,cond)=Cases.Spectrum(j);
        Run("base",()=>{
            var t=ResonantReturn.Close(p,x,catalog,default,b.Solution,Observe);
            if(t.Status!=SolverStatus.Success)throw new Exception(t.Hazard);
            Validate(new RouteHit(seq,t,t.DeltaV,q.returnSeed,x));
        });
        leg=k;
        Run("B",()=>ReturnDsm.Within(p,b,x,q.returnSeed,catalog,tree,Validate,default,Reject,j=>(rank,cond)=Cases.Spectrum(j)));
        limit=count;leg=-1;
        Run("extra",()=>{
            var center=x;var initial=b.Solution;double winner=q.departure.total;
            for(int i=0;i<limit;i++){
                var y=center.ToArray();int j=(i/2)%2;
                y[j]+=(i%2==0?-1:1)*Pow(2,5-i/4);
                if(y[j]<p.Lower[j]||y[j]>p.Upper[j]){Reject(null,"bounds");continue;}
                var t=ResonantReturn.Close(p,y,catalog,default,initial,Observe);
                if(t.Status!=SolverStatus.Success||t.Branch!=b.Branch){Reject(t,t.Hazard??"branch");continue;}
                if(LunarPolicy.Scan(seq,t,tree,default).Count!=0){Reject(t,"moon");continue;}
                double cost=Validate(new RouteHit(seq,t,t.DeltaV,q.returnSeed,y));
                if(cost<winner){winner=cost;center=y;initial=t.Solution;}
            }
        });
        foreach(string m in new[]{"A","C"})Run(m,()=>{
            for(leg=m=="A"?0:k+1;leg<(m=="A"?k:n-1);leg++){
                var trial=new MgaProblem(seq,p.Budget,altitudeMeters:q.altitudes,vessel:ship,apoapsis:job.Apo,
                    dsmMask:1<<leg,t0:p.Lower[0],launchWindow:p.Upper[0]-p.Lower[0]);
                ReturnDsm.Explore(trial,k,b.Years,leg,x,q.returnSeed,b.Solution,b.Branch,catalog,tree,Validate,default,Reject,Observe);
            }
        });
    }
}

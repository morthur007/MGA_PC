// SPDX-License-Identifier: MPL-2.0
using System;
using System.Linq;
using System.Threading;
using System.Globalization;
using System.Collections.Generic;
using MGA_PC.KSP;
using MGA_PC.Search;
using static System.Math;

namespace MGA_PC;
static partial class Study
{
    internal static bool Append;
    internal static int Wide;
    static readonly Hierarchy tree=new Hierarchy();
    static string Name(BodySnapshot[] seq)=>string.Join("/",seq.Select(b=>b.Name));
    static double Total(PlanningJob.Result r)=>r.Plan.nodes.Sum(n=>EjectionPlan.Read(n.burn).Norm);
    static void Report(PlanningJob.Result r)
    {
        var t=r.Path;
        Console.WriteLine($"{Name(r.Bodies)} start={t.Tau[0]:F2} duration={t.Tau.Last()-t.Tau[0]:F2} burns={string.Join("/",t.Burns.Select(b=>b.Norm.ToString("F5")))} moon={r.Plan.selectedMoon} total={Total(r):F3} hazards={r.Risks?.Length}");
    }

    static void Main(string[] args)
    {
        CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
        ThreadPool.SetMinThreads(10,10);
        Load(tree);
        var cat=tree.Children("Sun");
        var a=cat.Single(b=>b.Name=="Kerbin");
        var eve=cat.Single(b=>b.Name=="Eve");
        void Run(string key,string mode,int count)
        {
            if((key!="Moho" && key!="Jool") || !new[]{"base","wide","case","control","duna","auto","append"}.Contains(mode) ||
               (mode=="duna" && key!="Jool") || (count<1 && new[]{"wide","case","control","duna"}.Contains(mode)))
                throw new ArgumentException("Expected Jool or Moho, study mode and seed count.");
            Append=mode=="append";
            Wide=mode=="wide"?count:0;
            Enabled=mode!="base" && mode!="wide";
            pairs=0;
            var z=cat.Single(b=>b.Name==key);
            int legs=key=="Jool"?4:3;
            double margin=Arrival.Margin(z);
            double radius=PeriapsisSafety.CircularRadius(z,margin,key=="Jool"?15000:0,false,out _);
            var job=new PlanningJob{Catalog=cat,From=a,To=z,Tree=tree,Via=cat.Where(b=>b!=z).ToArray(),
                Name="study",Parent="Sun",Legs=legs,Width=Arrival.Window(a,z),Budget=Arrival.Budget(a,z,legs),
                Vessel=Ship,Start=120,Margin=margin,AutoMargin=true,Milliseconds=Wide>0?300000:10000,Multi=true,
                Capture=true,FixedCircle=radius,Apo=null,Workers=8,Dsm=false,Grid=false,EncounterLimit=6};
            if(mode!="case" && mode!="control" && mode!="duna")
            {
                job.Run(default);
                Console.WriteLine(mode+" "+job.Metrics+" repeated="+pairs+" paths="+string.Join(",",job.Results.Select(r=>Name(r.Bodies))));
                foreach(var r in job.Results.Where(r=>r.Risks.Length==0).OrderBy(Total).Take(1)) Report(r);
                foreach(var r in job.Results.Where(r=>Pair(r.Bodies)>0)) Report(r);
                return;
            }
            var seq=key=="Jool"?new[]{a,eve,a,a,z}:new[]{a,eve,eve,z};
            if(mode=="control") seq=seq.Where((b,i)=>i!=Pair(seq)+1).ToArray();
            if(mode=="duna") seq=new[]{a,cat.Single(b=>b.Name=="Duna"),a,z};
            int k=Pair(seq);
            Console.WriteLine($"{Name(seq)} window={job.Width} max={job.Budget}");
            var found=new List<(int seed,Trajectory t,double[] x)>();
            var failures=new Dictionary<string,int>();
            object gate=new object();
            System.Threading.Tasks.Parallel.For(42,42+count,new System.Threading.Tasks.ParallelOptions{MaxDegreeOfParallelism=8},seed=>
            {
                var p=new MgaProblem(seq,job.Budget,altitudeMeters:seq.Select(b=>b==z?radius-z.Radius:PeriapsisSafety.PlannedAltitude(b,Arrival.Margin(b))).ToArray(),
                    vessel:Ship,t0:120,launchWindow:job.Width);
                Configure(p,seed);
                p.PrepareSearch();
                var pool=DifferentialEvolution.Top(p,seed,64,12,default);
                foreach(var c in pool)
                {
                    var t=k>0?Close(p,c.X,cat,default):TrajectoryRefiner.Refine(p,c.X,catalog:cat,windowSeconds:3000);
                    string reason=t.Status!=SolverStatus.Success?t.Hazard:LunarPolicy.Scan(seq,t,tree,default).Count>0?"moon":"ok";
                    lock(gate)
                    {
                        string why=k==0?reason:$"{p.Years}:{p.Turns}/{reason}";
                        failures.TryGetValue(why,out int num);
                        failures[why]=num+1;
                        if(reason=="ok") found.Add((seed,t,c.X));
                    }
                }
            });
            Console.WriteLine(string.Join(" ",failures.OrderBy(e=>e.Key)));
            foreach(var f in found.OrderBy(f=>f.t.DeltaV))
            {
                var plan=FlightPlan.Build(seq,f.t,"study","Sun");
                plan.arrivalMu=z.Mu;
                job.Results.Add(new PlanningJob.Result{Plan=plan,Bodies=seq,Path=f.t,Risks=Array.Empty<SecondaryMoonEncounter>()});
            }
            job.Polish(default);
            bool first=true;
            foreach(var r in job.Results.OrderBy(Total).GroupBy(row=>(found.Single(f=>f.t==row.Path).seed-42)%4).Select(g=>g.First()))
            {
                var f=found.Single(e=>e.t==r.Path);
                Report(r);
                if(k==0) break;
                Console.WriteLine($"seed={f.seed} ratio={Ratios[(f.seed-42)%4]} peAlt={r.Path.Periapsis[k]-seq[k].Radius}/{r.Path.Periapsis[k+1]-seq[k].Radius} replay={r.Path.Legs[k].PositionResidual}");
                var ratio=Ratios[(f.seed-42)%4];
                Compare(seq[k],r.Path,k,ratio.n,ratio.m,first);
                first=false;
            }
        }
        if(args.Length==0)
        {
            Console.WriteLine("READY");Console.Out.Flush();
            string line;
            while((line=Console.ReadLine())!=null)
            {
                var words=line.Split(' ');
                Run(words[0],words[1],int.Parse(words[2]));
                Console.WriteLine("END");Console.Out.Flush();
            }
        }
        else Run(args[0],args[1],int.Parse(args[2]));
    }
}

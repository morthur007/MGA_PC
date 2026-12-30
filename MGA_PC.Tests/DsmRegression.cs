// SPDX-License-Identifier: MPL-2.0
using NUnit.Framework;
using MGA_PC.KSP;
using MGA_PC.Search;
namespace MGA_PC;
public partial class Cases {

    static void CheckDsm(FlightPlan plan,BodySnapshot[] seq,StateVector ship,Hierarchy tree,BodySnapshot[] moons,double epoch){
        int n=seq.Length,k=plan.resonantPair;
        var seed=(double[])plan.seed.Clone();
        seed[0]=plan.departure.epochs[1]-epoch-seed[1];
        MgaProblem Problem(int mask)=>new MgaProblem(seq,altitudeMeters:plan.altitudes,capture:true,vessel:ship,
            apoapsis:plan.captureApo,dsmMask:mask,launchWindow:plan.departure.ut-epoch+3000);
        Assert.Throws<ArgumentException>(()=>Problem(1<<k).SetReturn(k,1));
        Assert.Throws<ArgumentException>(()=>Problem(1|(1<<(n-2))).SetReturn(k,1));
        var baseline=new PlanningJob.Entry(new PlanningJob.Result{Plan=plan,Bodies=seq},"b","b").Cost;
        var input=new PlanningJob{Tree=tree,From=seq[0],To=seq.Last(),Name="test",Parent=plan.departure.parent,
            Catalog=tree.Children(plan.departure.parent),Vessel=ship,Workers=1,Width=plan.departure.ut-epoch+3000,
            Budget=double.PositiveInfinity,Margin=plan.Brake.Margin,AutoMargin=plan.selectedMoon=="Karen",
            Parking=plan.parkingRadius,Apo=plan.captureApo,Capture=true,Dsm=true};
        var stream=new PlanningJob.Stream(input);
        var path=new PlanningJob.Stream.Path(seq,true);
        var original=Problem(0);
        original.SetReturn(k,plan.returnYears);
        var reference=ResonantReturn.Close(original,seed,input.Catalog,default,plan.returnSolution);
        Assert.That(reference.Status,Is.EqualTo(SolverStatus.Success));
        bool explored=false;
        stream.Detail=line=>{if(line.StartsWith($"DSM {path.key} E.{plan.returnYears}.{k}.")) explored=true;};
        var control=new PlanningJob.Entry(new PlanningJob.Result{Plan=plan,Bodies=seq,Path=reference},path.key,"control");
        stream.Publish(path,control,default);
        Assert.That(path.best,Is.SameAs(control));
        using(var cancel=new CancellationTokenSource()){
            cancel.Cancel();
            Assert.Throws<OperationCanceledException>(()=>stream.Deepen(path,cancel.Token));
        }
        var watch=System.Diagnostics.Stopwatch.StartNew();
        long startMemory=Environment.WorkingSet;
        long before=GC.GetTotalAllocatedBytes(true);
        stream.Deepen(path,default);
        Console.WriteLine(FormattableString.Invariant($"REFIT E {plan.selectedMoon} base={baseline:R} winner={path.best.Cost:R} version={path.best.Version} rssDelta={Environment.WorkingSet-startMemory} ms={watch.Elapsed.TotalMilliseconds:F1} bytes={GC.GetTotalAllocatedBytes(true)-before}"));
        Assert.That(explored,Is.True);
        Assert.That(path.best.Cost,Is.LessThanOrEqualTo(baseline));
        Assert.That(control.Row.Plan.nodes.Any(a=>a.kind=="DSM"),Is.False);
        Assert.That(stream.Current.Rows.Length,Is.EqualTo(1));
        if(path.best!=control){
            Assert.That(path.best.Row.Plan.searchPhase,Is.EqualTo("E"));
            Assert.That(path.best.Row.Plan.nodes.Count(a=>a.kind=="DSM"),Is.EqualTo(1));
        }
        // Recover real failed closes from two independent DE runs, keeping their original ratios.
        var failed=new PlanningJob.Stream.Path(seq,true);
        int rejects=0;
        for(int years=1;years<=2;years++){
            var trial=Problem(0);
            trial.SetReturn(k,years);
            trial.PrepareSearch();
            int id=41+years;
            foreach(var c in DifferentialEvolution.Top(trial,id,64,12,default)){
                var b=ResonantReturn.Close(trial,c.X,input.Catalog,default);
                if(b.Status==SolverStatus.Success)continue;
                failed.Record(c.X,id,years,c.Score.DeltaV);
                rejects++;
            }
        }
        var rescue=new PlanningJob.Stream(input);
        rescue.Deepen(failed,default);
        Console.WriteLine($"REFIT rescue {plan.selectedMoon} rejects={rejects} seeds={failed.misses?.Count(m=>m!=null)??0} recovered={rescue.Current.Rows.Length}");
        if(failed.best!=null)Assert.That(failed.best.Row.Plan.nodes.Count(a=>a.kind=="DSM"),Is.EqualTo(1));
        for(int i=0;i<n-1;i++){
            if(i==k)continue;
            var problem=Problem(1<<i);
            problem.SetReturn(k,plan.returnYears);
            var zero=seed.Concat(new[]{.5,0d,0d,0d}).ToArray();
            var tr=ResonantReturn.Close(problem,zero,tree.Children(plan.departure.parent),default,plan.returnSolution);
            Assert.That(tr.Status,Is.EqualTo(SolverStatus.Success));
            Assert.That(tr.Branch,Is.EqualTo(plan.returnBranch));
            Assert.That(tr.Legs[i].Dsm.Offset,Is.Zero);
            double best=double.PositiveInfinity,burn=0;
            int count=0,valid=0;
            long mem=GC.GetTotalAllocatedBytes(true);
            var timer=System.Diagnostics.Stopwatch.StartNew();
            ReturnDsm.Explore(problem,k,plan.returnYears,i,seed,plan.returnSeed,plan.returnSolution,plan.returnBranch,
                tree.Children(plan.departure.parent),tree,hit=>{
                    count++;
                    var r=FlightPlan.Build(seq,hit.Path,"test",plan.departure.parent);
                    r.altitudes=plan.altitudes;r.seed=hit.Times;r.returnSeed=hit.Seed;r.captureApo=plan.captureApo;
                    r.parkingRadius=plan.parkingRadius;r.arrivalMu=seq.Last().Mu;
                    var node=r.nodes.Single(a=>a.kind=="DSM");
                    var targeted=NodeChain.TargetDsm(r,node,hit.Path.Legs[i].Dsm.Before,seq[0].CentralMu);
                    Assert.That(targeted.closedLoopCorrectionDv,Is.LessThan(1e-5));
                    Assert.That(node.ut,Is.InRange(r.departure.epochs[i],r.departure.epochs[i+1]));
                    Assert.That(r.nodes.Sum(a=>EjectionPlan.Read(a.burn).Norm),Is.EqualTo(hit.Path.DeltaV).Within(1e-5));
                    var options=new List<BrakePlan>();
                    MoonBrake.Solve(r,seq.Last(),moons,plan.Brake.Margin,report:options.Add);
                    r.brakeOptions=options.ToArray();
                    var option=options.OrderByDescending(o=>r.ArrivalSaving(o)).FirstOrDefault();
                    r=r.Choose(option!=null && r.ArrivalSaving(option)>1 ? option.Moon:null);
                    double cost=new PlanningJob.Entry(new PlanningJob.Result{Plan=r,Bodies=seq},"d","d").Cost;
                    FlightPlan replay;
                    try { replay=SelectedRoute.Refit(r,seq,ship,moons,live:tree); }
                    catch(RefitFailure){return double.PositiveInfinity;}
                    Assert.That(replay.returnBranch,Is.EqualTo(plan.returnBranch));
                    Assert.That(replay.selectedMoon,Is.EqualTo(r.selectedMoon));
                    Assert.That(replay.nodes.Count(a=>a.kind=="DSM"),Is.EqualTo(1));
                    valid++;
                    if(cost<best){best=cost;burn=EjectionPlan.Read(node.burn).Norm;}
                    return cost;
                },default);
            Console.WriteLine(FormattableString.Invariant($"REFIT DSM {plan.selectedMoon} leg={i} k={k} closed={count} replay={valid} base={baseline:R} best={best:R} impulse={burn:R} ms={timer.Elapsed.TotalMilliseconds:F1} bytes={GC.GetTotalAllocatedBytes(true)-mem}"));
            Assert.That(valid,Is.Positive,$"{plan.selectedMoon} leg={i} closed={count}");
        }
    }
}

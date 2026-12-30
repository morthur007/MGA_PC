// SPDX-License-Identifier: MPL-2.0
using System.Text.Json;
using NUnit.Framework;
using MGA_PC.KSP;
namespace MGA_PC;
public partial class Cases
{
    [TestCase(1),TestCase(2),NonParallelizable]
    public void ReturnDump(int pair)
    {
        using var json=JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"Fixtures",$"Return{pair}.json")));
        var root=json.RootElement;
        var data=root.GetProperty("plan");
        double epoch=root.GetProperty("ut").GetDouble();
        Vec3d V(JsonElement el)=>EjectionPlan.Read(el.Deserialize<double[]>());
        StateVector State(JsonElement el)=>new(V(el.GetProperty("r")),V(el.GetProperty("v")));
        var bodies=root.GetProperty("bodies");
        var sun=bodies.GetProperty("Sun");
        double mu=sun.GetProperty("mu").GetDouble();
        BodySnapshot BodyAt(string name)
        {
            var b=bodies.GetProperty(name);
            return new BodySnapshot(name,b.GetProperty("mu").GetDouble(),b.GetProperty("radius").GetDouble(),
                b.GetProperty("atm").GetDouble(),b.GetProperty("soi").GetDouble(),State(b.GetProperty("state")),
                mu,sun.GetProperty("radius").GetDouble(),epoch);
        }
        var seq=new[]{"Kerbin","Eve",pair==1?"Eve":"Kerbin","Kerbin","Jool"}.Select(BodyAt).ToArray();
        var solution=data.GetProperty("returnSolution").Deserialize<double[]>();
        var seed=data.GetProperty("seed").Deserialize<double[]>();
        seed[0]=root.GetProperty("firstPe").GetDouble()-epoch-seed[1];
        var problem=new MgaProblem(seq,altitudeMeters:data.GetProperty("altitudes").Deserialize<double[]>(),
            vessel:State(root.GetProperty("vessel")),apoapsis:data.GetProperty("captureApo").GetDouble(),launchWindow:3e7);
        problem.SetReturn(pair,data.GetProperty("returnYears").GetInt32());
        var tr=ResonantReturn.Close(problem,seed,seq.DistinctBy(b=>b.Name).ToArray(),default,solution);
        Assert.That(tr.Status,Is.EqualTo(SolverStatus.Success),tr.Hazard);
        var plan=FlightPlan.Build(seq,tr,"test","Sun");

        using(var cancel=new CancellationTokenSource()){
            cancel.Cancel();
            Assert.Throws<OperationCanceledException>(()=>ResonantReturn.Close(problem,seed,seq, cancel.Token,solution));
        }
        var older=FlightPlan.Build(seq,tr,"test","Sun");
        var pin=new PlanningJob.Entry(new PlanningJob.Result{Plan=older,Bodies=seq,Path=tr},"same","a");
        var newer=new PlanningJob.Entry(new PlanningJob.Result{Plan=plan,Bodies=seq,Path=tr},"same","b");
        var src=new PlanningJob.Stream(new PlanningJob{Workers=1});
        var concurrent=Task.Run(()=>new FlightHarness.Board(src,new PlanningJob.Stream.View(new[]{newer},2),pin,older,0,false,new GameCalendar(21600,9201600,null),true));
        src.Halt(true);
        var board=concurrent.GetAwaiter().GetResult();
        Assert.That(board.Next,Is.EqualTo(0));
        Assert.That(board.Plans[board.Pin],Is.SameAs(older));
        Assert.That(board.Entries[board.Pin],Is.SameAs(pin));
        Assert.That(board.Plans[board.Next],Is.SameAs(plan));
        for(int count=1;count<=64;count++)
            for(int mode=0;mode<=5;mode++)
                Assert.That(WorkerPolicy.Count(mode,999,count),Is.InRange(1,count));
        That(plan.returnBranch,Is.EqualTo(data.GetProperty("returnBranch").GetInt32()));
        // The old Build threshold removed every intermediate node.
        That(root.GetProperty("oldSteps").Deserialize<string[]>(),Does.Not.Contain("Flyby"));
        That(tr.Burns.Skip(1).Take(3).All(v=>v.Norm<=1e-8),Is.True);
        var nodes=plan.nodes.Where(n=>n.kind=="Flyby").ToArray();
        That(nodes.Select(n=>n.body),Is.EqualTo(seq.Skip(1).Take(3).Select(b=>b.Name)));
        StateVector Entry(StateVector solar,double start,int leg,out double t)
        {
            var dest=seq[leg];
            t=plan.encounters[leg-1].ut;
            for(int j=0;j<20;j++){
                var a=Go(solar,mu,t-start);
                var b=dest.At(t-epoch);
                var r=a.R-b.R;var v=a.V-b.V;
                if(Math.Abs(r.Norm-dest.Soi)<.001) return new StateVector(r,v);
                t-=(r.Norm-dest.Soi)/r.Normalized().Dot(v);
            }
            throw new Exception("SOI");
        }
        // 145415 has stale maneuver handles from another selection. Its actual
        // Kerbin escape comes from KSP.log 11:52:08.634. 145447 contains Eve.
        StateVector incoming;
        double time;
        if(pair==1){
            double exit=root.GetProperty("exitUT").GetDouble();
            var e=State(root.GetProperty("exit"));var k=seq[0].At(exit-epoch);
            incoming=Entry(new StateVector(k.R+e.R,k.V+e.V),exit,1,out time);
        }else{
            time=root.GetProperty("entryUT").GetDouble();
            incoming=State(root.GetProperty("entry"));
        }
        for(int i=1;i<=3;i++){
            var n=nodes[i-1];var b=seq[i];
            var at=Go(incoming,b.Mu,n.ut-time);
            var next=plan.boundaries[2*i+1];
            FlybyFit Fit()=>FlybyRefit.Solve(at,n.ut,EjectionPlan.Read(n.burn),b,null,0,0,
                plan.boundaries[2*i].ut,next,seq[i+1].Mu,plan.departure.epochs[i+1],plan);
            var fit=Fit();
            Console.WriteLine($"leg={i} dv={fit.Burn.Norm:R} residual={fit.ResidualMps:R} dr={fit.NextDrM:R}");
            That(fit.Converged,Is.True);
            Assert.That(fit.NextDrM,Is.LessThanOrEqualTo(1),$"flyby {i} -> {next.body}");
            That(TcmCheck.SkipTrim(TcmCheck.OptionalTrim(n.kind,false,false,b.Radius,b.Radius),fit.Burn.Norm),Is.False);
            if(i==pair){
                int saved=plan.returnBranch;
                plan.returnBranch=99;
                That(Fit().Converged,Is.False);
                plan.returnBranch=saved;
                int years=plan.returnYears;
                plan.returnYears=years==1?2:1;
                Assert.Throws<ArithmeticException>(()=>Fit());
                plan.returnYears=years;
            }
            var solar=CourseCorrection.Escape(new StateVector(at.R,at.V+fit.Burn),n.ut,b,null,0,0,
                plan.boundaries[2*i].ut,out var when);
            incoming=Entry(solar,when,i+1,out time);
            Near(time,next.ut,.001);
            Check(incoming.R,EjectionPlan.Read(next.localR),1);
            Check(incoming.V,EjectionPlan.Read(next.localV),1e-5);
        }

        var prev=FlightGlobals.ActiveVessel;
        var clock=Planetarium.Now;
        var chain=new NodeChain();
        try
        {
            Planetarium.Now=epoch;
            var solver=new IdealSolver(seq,tr);
            solver.UpdateFlightPlan();
            var vessel=new Vessel(solver.flightPlan[0],solver);
            FlightGlobals.ActiveVessel=vessel with {packed=false};
            Assert.Throws<InvalidOperationException>(()=>chain.Apply(plan,true,false,.01));
            That(solver.maneuverNodes.Count,Is.Zero);
            FlightGlobals.ActiveVessel=vessel;
            chain.Apply(plan,true,false,.01);
            ManualEjection.OnExit(plan.departure.exitUT,tr.LocalExit[0]);
            for(int i=0;i<50;i++)chain.Tick();
            Assert.That(solver.maneuverNodes.Count,Is.EqualTo(5),chain.Status);
            That(chain.Schedule.Where(n=>n.kind=="Flyby").Count(),Is.EqualTo(3));
            Assert.That(chain.Incomplete,Is.Null,chain.Status);
            Assert.That(chain.EncounterWarning,Is.Null,chain.Status);
        }
        finally {chain.Stop();FlightGlobals.ActiveVessel=prev;Planetarium.Now=clock;}
    }
}

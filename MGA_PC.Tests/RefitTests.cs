// SPDX-License-Identifier: MPL-2.0
using MGA_PC.Cli;
using MGA_PC.Search;
using NUnit.Framework;
namespace MGA_PC;
public partial class Cases
{
    // Replayed ephemerides, not an assertion about the index of the unsaved mission.
    [TestCase("Jool", 167.26)]
    [TestCase("Jool", 199.10)]
    [TestCase("Jool", 221.08)]
    [TestCase("Jool", 269.54)]
    [TestCase("Eve", 269.54)]
    public void RebasedFlyby(string mid, double now)
    {
        var plan=Recorded("3898999");
        var d=FlightData.Load(Path.Combine(DumpPath("3898999"),"01-state.json"));
        var origin=d.Find(plan.departure.body);
        var star=d.Find(plan.departure.parent);
        var target=d.Find(plan.departure.sequence.Last());
        BodySnapshot Snap(string name,double ut) {
            var b=d.Find(name).Snapshot(star,d.Ut.Value,false);
            return new BodySnapshot(name,b.Mu,b.Radius,b.Atmosphere,b.Soi,b.At(ut-d.Ut.Value),b.CentralMu,b.CentralRadius,ut);
        }
        StateVector Ship(double ut)=>Go(d.Vessel.Orbit.State.State(),origin.GravParameter,ut-d.Ut.Value);
        const double ut=257.6;
        var seq=new[]{origin.Name,mid,target.Name}.Select(n=>Snap(n,ut)).ToArray();
        var alt=seq.Select(b=>b.Atmosphere+10000).ToArray();
        var problem=new MgaProblem(seq,9e7,altitudeMeters:alt,vessel:Ship(ut),apoapsis:plan.captureApo,t0:120,launchWindow:3e7);
        // Saved input to the optimizer replay, before synchronizing the burn.
        var x=mid=="Jool" ? new[]{24116217.408598933,17200090.69410803,72799905.7446578}
            : new[]{15175203.976987343,3400499.0646043075,54016277.23549029};
        var path=TrajectoryRefiner.Refine(problem,x,windowSeconds:3000);
        That(path.Status,Is.EqualTo(SolverStatus.Success));
        var p=FlightPlan.Build(seq,path,"replay",star.Name);
        p.altitudes=alt;p.captureApo=plan.captureApo;p.seed=x;
        That(p.nodes.Length,Is.EqualTo(3));
        var fresh=seq.Select(b=>Snap(b.Name,now)).ToArray();
        var pr=new MgaProblem(fresh,altitudeMeters:alt,vessel:Ship(now),apoapsis:p.captureApo);
        var legacy=p.departure.epochs.Select((t,i)=>t-(i==0?now:p.departure.epochs[i-1])).ToArray();
        var failed=TrajectoryRefiner.Refine(pr,legacy,windowSeconds:3000);
        That(failed.Status,Is.EqualTo(SolverStatus.InvalidInput));
        That(failed.Hazard,Is.EqualTo("seed"));
        That(failed.Iterations,Is.Zero);
        var trace=new List<string>();
        var fixedPlan=SelectedRoute.Refit(p,fresh,Ship(now),trace:trace.Add);
        Console.WriteLine($"REFIT {mid} now={now} residual={fixedPlan.gateCResidual:R} {string.Join(" ",trace)}");
        That(trace.First(),Does.Contain("Flyby[0].TurnRad"));
        That(fixedPlan.gateCResidual,Is.LessThanOrEqualTo(1e-9));
        for(int i=1;i<3;i++) Near(fixedPlan.departure.epochs[i],p.departure.epochs[i],1e-6);
    }

    [TestCase(0d)]
    [TestCase(60000000d)]
    public void RecordedOuterRefit(double limit)
    {
        var p=Recorded("3898999");
        var d=FlightData.Load(Path.Combine(DumpPath("3898999"),"01-state.json"));
        var b=d.Find(p.departure.sequence.Last());
        var seq=p.departure.sequence.Select(n=>d.Find(n).Snapshot(d.Find(b.Parent),d.Ut.Value,false)).ToArray();
        var moons=d.Bodies.Where(m=>m.Parent==b.Name).Select(m=>m.Snapshot(b,d.Ut.Value,false)).ToArray();
        var ship=d.Vessel.Orbit.State.State();
        if(limit>0) p.captureApo=limit;
        var direct=SelectedRoute.Refit(p,seq,ship);
        That(direct.gateCResidual,Is.LessThanOrEqualTo(1e-9));
        var options=new List<BrakePlan>();
        MoonBrake.Solve(direct,seq.Last(),moons,10000,report:options.Add);
        direct.brakeOptions=options.ToArray();
        var chosen=direct.Choose("Slate");
        var moon=SelectedRoute.Refit(chosen,seq,ship,moons);
        Console.WriteLine($"REFIT direct={direct.gateCResidual:R} Slate={moon.gateCResidual:R} nodes={moon.nodes.Length}");
        That(moon.gateCResidual,Is.LessThanOrEqualTo(1e-9));
        That(moon.Brake.Moon,Is.EqualTo("Slate"));
        if(limit>0) That(moon.nodes.Length,Is.EqualTo(3));
        That(moon.seed.Length,Is.EqualTo(2));
        That(moon.nodes.Any(n=>n.kind=="MoonAim"),Is.True);
    }

    [TestCase("Length")]
    [TestCase("X[1]")]
    [TestCase("Epochs[1]")]
    [TestCase("Leg[1].ToF")]
    [TestCase("Leg[1].DepartureLead")]
    [TestCase("Body[1].MinPeR")]
    [TestCase("Leg[1].CaptureApR")]
    [TestCase("DSM[0].X[2]")]
    [TestCase("Leg[1].Parking.PeR,ApR,e")]
    public void InvalidRefit(string field)
    {
        var p=Recorded("3898999");
        var d=FlightData.Load(Path.Combine(DumpPath("3898999"),"01-state.json"));
        var seq=p.departure.sequence.Select(n=>d.Find(n).Snapshot(d.Find(p.departure.parent),d.Ut.Value,false)).ToArray();
        var ship=d.Vessel.Orbit.State.State();
        switch(field)
        {
            case "Length": p.seed=new[]{1d};break;
            case "X[1]": p.seed[1]=double.NaN;break;
            case "Epochs[1]": p.departure.epochs[1]=double.PositiveInfinity;break;
            case "Leg[1].ToF": p.departure.epochs[1]=p.departure.epochs[0];break;
            case "Leg[1].DepartureLead": p.departure.epochs[0]=d.Ut.Value; break;
            case "Body[1].MinPeR": p.altitudes[1]=seq[1].Atmosphere-1;break;
            case "Leg[1].CaptureApR": p.captureApo=seq[1].Soi;break;
            case "DSM[0].X[2]":
                p.nodes=p.nodes.Append(new FlightNode{kind="DSM",ut=p.departure.ut+5000}).ToArray();
                p.seed=p.seed.Concat(new[]{1.1,0,0,0}).ToArray();
                break;
            default: ship=new StateVector(ship.R,3*ship.V);break;
        }
        var error=Assert.Throws<RefitFailure>(()=>SelectedRoute.Refit(p,seq,ship));
        That(error.Field,Is.EqualTo(field));
        That(error.Message,Does.Contain("route=Kerbin→Sarnus"));
        That(error.Message,Does.Contain("expected="));
        That(error.Hint,Does.Contain("replaneje"));
    }
}

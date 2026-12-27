// SPDX-License-Identifier: MPL-2.0
using MGA_PC.KSP;
using MGA_PC.Search;
using MGA_PC.Cli;
using System.Text.Json;
using NUnit.Framework;

namespace MGA_PC;
public partial class Cases
{
    [Test]
    public void ArrivalPlaneLimits()
    {
        var u = new Vec3d(Math.Sqrt(.75),0,.5);
        foreach(int sign in new[]{-1,1})
        foreach(double target in new[]{0d,30,60,90,120,150,180})
        {
            var h=ArrivalPlane.Normal(u,target,sign,out var minimum);
            Near(minimum,30,1e-10);
            Near(h.Dot(u),0,1e-12);
            Near(h.Norm,1,1e-12);
            Near(Math.Acos(h.Z)*180/Math.PI,Math.Clamp(target,30,150),1e-5);
        }
    }

    [TestCase(0,0)]
    [TestCase(0,90)]
    [TestCase(0,140)]
    [TestCase(1,0)]
    [TestCase(1,90)]
    [TestCase(1,180)]
    [TestCase(2,40)]
    [TestCase(3,145)]
    [TestCase(3,180)]
    [TestCase(1,-1)]
    public void ArrivalPlanePlan(int mode,double degrees)
    {
        var cat=StockCatalog();
        var job=new PlanningJob{
            From=cat.Single(b=>b.Name=="Kerbin"),To=cat.Single(b=>b.Name=="Eve"),
            Via=Array.Empty<BodySnapshot>(),Catalog=cat,Name="test",Parent="Sun",
            Start=120,Width=30000000,Budget=90000000,Legs=1,Milliseconds=10000,
            Margin=10000,Capture=mode!=0,Vessel=Real("snapshot").Vessel.Orbit.State.State(),
            Inclination=degrees
        };
        if(mode>=2)job.Apo=job.To.Soi*.65;
        if(mode==3)job.Parking=job.Apo.Value;
        job.Run(default);
        var r=job.Results.Single();
        var p=r.Plan;
        if (degrees<0){
            var free=FlightPlan.Build(r.Bodies,r.Path,job.Name,job.Parent);
            That(p.nodes.SelectMany(n=>n.burn),Is.EqualTo(free.nodes.SelectMany(n=>n.burn)));
            That(p.plane.Active(),Is.False);
            return;
        }
        Console.WriteLine($"mode={mode} target={degrees} min={p.plane.minimum} got={p.plane.achieved} side={p.plane.approach}/{p.plane.branch} strategy={p.plane.strategy} tcm={p.plane.correction}");
        That(p.plane.Active(),Is.True);
        Near(p.plane.achieved,mode==0?p.plane.Goal():degrees,.1);
        Near(p.departure.total,p.nodes.Sum(n=>EjectionPlan.Read(n.burn).Norm),1e-6);
        var root=new ConfigNode();
        new FlightStore().Save(root,new FlightMemory{id="plane",planeMode=3,retrograde=degrees>90,tracked=p,results=new[]{p}});
        var store=new FlightStore(); store.Load(root);
        var saved=store.Find("plane").tracked;
        That(store.Find("plane").planeMode,Is.EqualTo(3));
        That(store.Find("plane").retrograde,Is.EqualTo(degrees>90));
        That(saved.plane,Is.EqualTo(p.plane));
        PlanJson.Validate(JsonSerializer.Serialize(p,PlanWriter.Options),"inclined.json",false);
        var revised=SelectedRoute.Refit(saved,r.Bodies,job.Vessel.Value,null);
        That(revised.plane.branch,Is.EqualTo(p.plane.branch));
        That(revised.plane.approach,Is.EqualTo(p.plane.approach));
        Near(revised.plane.achieved,p.plane.achieved,.1);
        var entry=p.boundaries.Last();
        var actual=new StateVector(EjectionPlan.Read(entry.localR),EjectionPlan.Read(entry.localV));
        if(p.plane.aim!=0){
            var tc=p.nodes.Single(n=>n.kind=="TCM");
            var coast=Go(new StateVector(EjectionPlan.Read(entry.primaryR),EjectionPlan.Read(entry.primaryV)),job.From.CentralMu,tc.ut-entry.ut);
            var drift=new StateVector(coast.R,coast.V+new Vec3d(.12,.04,-.01));
            That(p.plane.Target(drift,job.From.CentralMu,tc.ut,entry,job.To.Mu,p.encounters.Last().pe,p.departure.epochs.Last(),out var dv,out var pe,out _),Is.True);
            Check(drift.V+dv,coast.V+EjectionPlan.Read(tc.burn),1e-5);
            actual=pe;
        }else actual=Go(actual,job.To.Mu,p.departure.epochs.Last()-entry.ut);
        foreach(var n in p.nodes.Where(n=>n.kind=="Capture"||n.kind=="Circularize")){
            if(n.kind=="Circularize")actual=Go(actual,job.To.Mu,n.ut-p.departure.epochs.Last());
            actual=new StateVector(actual.R,actual.V+EjectionPlan.Read(n.burn));
        }
        Near(ArrivalPlane.Inclination(actual),p.plane.achieved,.001);
    }
}

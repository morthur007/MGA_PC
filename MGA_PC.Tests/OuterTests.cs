// SPDX-License-Identifier: MPL-2.0
using MGA_PC.Search;
using MGA_PC.KSP;
using MGA_PC.Cli;
using NUnit.Framework;
namespace MGA_PC;
public partial class Cases
{
    [Test]
    public void PackedReview()
    {
        using var lang = new LocaleScope("pt-BR");
        var p = Recorded("2929242");
        var before = p.nodes.ToArray();
        That(before.Length, Is.EqualTo(4));
        That(ReviewPolicy.Changed(p,p.selectedMoon), Is.False);
        That(ReviewPolicy.Changed(p,null), Is.True);
        var d = p.departure;
        ReviewAction Decide(double now,int count,double ap) => ReviewPolicy.Decide(d,now,count,d.body,ap,d.soi);
        That(Decide(355,4,700000), Is.EqualTo(ReviewAction.Refit));
        That(Decide(355,0,700000), Is.EqualTo(ReviewAction.Rebuild));
        That(Decide(d.ut+50,4,700000), Is.EqualTo(ReviewAction.Missed));
        That(ReviewPolicy.Missed, Does.Contain("replaneje"));
        That(ReviewPolicy.Excess(p,d.ut+50,"Flyby",2197.26), Does.Contain("Ejeção anterior passou"));
        That(ReviewPolicy.Excess(p,d.ut+50,"Flyby",.001),Is.Null);
        foreach (int count in new[]{4,3,0})
            That(Decide(d.ut+50,count,-1), Is.EqualTo(ReviewAction.AdjustFlight));
        That(Decide(d.exitUT+1,3,700000), Is.EqualTo(ReviewAction.AdjustFlight));
        That(p.nodes, Is.EqualTo(before));
    }
    [Test]
    public void ArrivalAtRecordedGiant()
    {
        const string id="2929242";
        var d = FlightData.Load(Path.Combine(DumpPath(id),"01-state.json"));
        var observed=Recorded(id);
        var body=d.Find(observed.departure.sequence.Last());
        var seq=observed.departure.sequence.Select(name=>d.Find(name).Snapshot(d.Find(body.Parent),d.Ut.Value,false)).ToArray();
        var b=seq.Last();
        var moons=d.Bodies.Where(x=>x.Parent==body.Name).Select(x=>x.Snapshot(body,d.Ut.Value,false)).ToArray();
        double r=Arrival.Parking(b,10000,0);
        Near(Arrival.Parking(b,10000,(r-b.Radius)/1000),r,1e-5);
        Assert.Throws<ArgumentException>(() => Arrival.Parking(b,10000,1));
        var cards=new List<Card>();
        foreach(int mode in new[]{1,2,3})
        {
            var src=observed.Choose(null);
            src.arrivalMu=b.Mu;
            src.captureApo=mode==1?0:mode==2?.95*b.Soi:r;
            src.parkingRadius=mode==3?r:0;
            var p=SelectedRoute.Refit(src,seq,d.Vessel.Orbit.State.State(),moons);
            var options=new List<BrakePlan>();
            var best=MoonBrake.Solve(p,b,moons,10000,report:options.Add);
            That(best,Is.Not.Null);
            p.brakeOptions=options.ToArray();
            var direct=new Card(mode,p,KerbinCalendar);
            cards.Add(direct);
            Console.WriteLine($"ARR {mode} R={r:F1} Direct burn={direct.Capture-p.ParkingCost():F3} post={p.ParkingCost():F3} total={direct.Capture:F3}");
            That(options.Select(x=>x.Moon),Does.Contain("Laythe"));
            That(options.Select(x=>x.Moon),Does.Contain("Tylo"));
            foreach(var x in options)
            {
                var selected=p.Choose(x.Moon);
                var lunar=new Card(mode,selected,KerbinCalendar);
                double post=mode==1?x.PostCaptureCircularizationDv:p.ParkingCost(x);
                Near(lunar.Capture,x.AimDv+x.CaptureDv+post,.001);
                Near(direct.Capture-lunar.Capture,p.ArrivalSaving(x),.01);
                Console.WriteLine($"ARR {mode} {x.Moon} aim={x.AimDv:F3} burn={x.CaptureDv:F3} post={post:F3} total={lunar.Capture:F3}");
            }
        }
        That(cards[2].Capture,Is.LessThan(.6*cards[0].Capture));
        That(Card.Rank(cards.ToArray(),0,false).Select(c=>c.Index),Is.EqualTo(new[]{2,3,1}));
    }
    [TestCase(3,50)]
    [TestCase(6,150)]
    public void OuterWindows(int factor,int years)
    {
        using var lang = new LocaleScope("pt-BR");
        const double year=426*21600,mu=1.17e18;
        BodySnapshot Make(string name,double a)=>new BodySnapshot(name,1e13,1e6,0,1e8,
            new StateVector(new Vec3d(a,0,0),new Vec3d(0,Math.Sqrt(mu/a),0)),mu,1e8);
        var a=Make("inner",1.36e10);
        var b=Make("outer",factor*6.88e10);
        double budget=Arrival.Budget(a,b,1), width=Arrival.Window(a,b);
        var problem=new MgaProblem(new[]{a,b},budget,launchWindow:width);
        That(budget,Is.GreaterThan(20*year));
        That(budget,Is.GreaterThan(problem.Upper[1]));
        That(width,Is.GreaterThan(Arrival.Period(a)));
        var x=new[]{width*.25,problem.Upper[1]/1.85};
        That(problem.Evaluate(x).Valid, Is.True);
        That(Math.Abs(b.At(year*years).R.Norm-b.Axis)/b.Axis,Is.LessThan(1e-10));
        That(KerbinCalendar.Duration(year*years+180*21600),Is.EqualTo(years+"a 180d"));
        That(KerbinCalendar.Date(year*years),Does.StartWith("A"+(years+1)+" D1"));
        Console.WriteLine($"OUTER {factor} period={Arrival.Period(b)/year:F3} width={width/year:F3} budget={budget/year:F3}");
    }
    [TestCase(false,false)]
    [TestCase(true,false)]
    [TestCase(true,true)]
    [NonParallelizable]
    public void LunarNextEncounter(bool spent,bool deleted)
    {
        const string id="2929242";
        var d=FlightData.Load(Path.Combine(DumpPath(id),"01-state.json"));
        var p=Recorded(id);
        var dep=p.departure;
        var seq=dep.sequence.Distinct().Select(n=>d.Find(n).Snapshot(d.Find(dep.parent),d.Ut.Value,false)).ToArray();
        var solver=new IdealSolver(seq,null);
        var primary=new BodySnapshot(dep.parent,seq[0].CentralMu,seq[0].CentralRadius,0,1e14,
            seq[0].Epoch,seq[0].CentralMu,seq[0].CentralRadius);
        System.Text.Json.JsonElement[] Read(string file)=>System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement[]>(
            File.ReadAllText(Path.Combine(DumpPath(id),file+".json")));
        Vec3d V(System.Text.Json.JsonElement a)=>EjectionPlan.Read(a.EnumerateArray().Select(x=>x.GetDouble()).ToArray());
        var arcs=Read("04-ksp-patches").Take(5).Select(o=>{
            string name=o.GetProperty("body").GetString();
            var s=o.GetProperty("start");
            return new Orbit(new Body(name==dep.parent?primary:seq.Single(x=>x.Name==name)),o.GetProperty("StartUT").GetDouble(),
                o.GetProperty("EndUT").GetDouble(),o.GetProperty("PeR").GetDouble(),new StateVector(V(s.GetProperty("r")),V(s.GetProperty("v"))),
                o.GetProperty("startTransition").GetString()=="MANEUVER");
        }).ToArray();
        var memory=new FlightMemory{id=id,tracked=p,aligned=dep,steps=Read("03-ksp-nodes").Select((n,i)=>{
            var v=V(n.GetProperty("DeltaV"));
            if(i>0||!deleted) solver.maneuverNodes.Add(new ManeuverNode(solver,n.GetProperty("UT").GetDouble()){DeltaV=Vector3d.From(v)});
            return new SavedStep{step=p.nodes[i],signature=FlightPlan.V(v),status="live"};
        }).ToArray()};
        var original=FlightGlobals.ActiveVessel;
        var chain=new NodeChain();
        var handles=solver.maneuverNodes.ToArray();
        var flyby=handles[deleted?0:1];
        bool invalidate=false;
        solver.Rebuild=()=>{
            solver.flightPlan.AddRange(arcs);
            if (!spent)
            {
                var launch=handles[0];
                launch.patch=arcs[0];
                var parking=arcs[0].State(launch.UT);
                launch.nextPatch=new Orbit(arcs[0].referenceBody,launch.UT,arcs[1].EndUT,0,
                    new StateVector(parking.R,parking.V+new NodeFrame(parking).Decode(launch.DeltaV.V)),true);
            }
            flyby.patch=arcs[3];
            var at=arcs[3].State(flyby.UT);
            var v=at.V+new NodeFrame(at).Decode(flyby.DeltaV.V);
            flyby.nextPatch=invalidate?null:new Orbit(arcs[3].referenceBody,flyby.UT,arcs[4].EndUT,arcs[4].PeR,new StateVector(at.R,v),true);
        };
        try
        {
            Planetarium.Now=spent?dep.ut+60:355;
            var vessel=FlightGlobals.ActiveVessel=new Vessel(arcs[spent?1:0],solver);
            chain.Rebind(memory,vessel,id,Planetarium.Now);
            var signature=flyby.DeltaV;
            var revised=Recorded(id);
            var initial=handles[0].DeltaV;
            void Run()
            {
                if (spent) chain.Adjust(p,.01,true);
                else chain.UpdateDeparture(p,revised,.01);
            }
            invalidate=true;
            Assert.Throws<InvalidOperationException>(()=>Run());
            That(chain.Active(p),Is.True);
            Near((handles[0].DeltaV-initial).magnitude,0);
            That(solver.maneuverNodes,Is.EqualTo(handles));
            Near((flyby.DeltaV-signature).magnitude,0);
            invalidate=false;
            Run();
            That(chain.Active(spent ? p : revised),Is.True);
            That(chain.Status,Does.Contain("Flyby"));
            That(solver.maneuverNodes,Is.EqualTo(handles));
            That(chain.Schedule.Length,Is.EqualTo(spent?3:4));
        }
        finally{chain.Stop();Planetarium.Now=0;FlightGlobals.ActiveVessel=original;}
    }
    [Test]
    public void OuterRing()
    {
        const double mu=2.8e17, radius=6e7;
        BodySnapshot Satellite(string name,double gm,double distance,double atm,double soi) =>
            new BodySnapshot(name,gm,4e6,atm,soi,new StateVector(new Vec3d(distance,0,0),
                new Vec3d(0,Math.Sqrt(mu/distance),0)),mu,radius);
        var dense=Satellite("dense",1e15,1e9,1e6,8e7);
        var remote=Satellite("remote",1e15,9e9,0,5e8);
        var small=Satellite("ice",1e12,4e9,0,1e7);
        var close=Satellite("tight",1e15,2e9,2e6,8e6);
        That(new[]{dense,remote,small,close}.Where(LunarPolicy.Massive),Is.EqualTo(new[]{dense,remote}));
        Near(Arrival.Margin(dense),50000);
        Near(Arrival.Margin(remote),4000);
        That(LunarPolicy.Shell(remote,1e8,2e9), Is.False);
        That(LunarPolicy.Shell(remote,1e8,1e10), Is.True);
        Near(LunarFlight.PeLimit(6e6),5);
        Near(LunarFlight.PeLimit(radius),12);
        Near(LunarFlight.PeLimit(1e10),25);
    }
}

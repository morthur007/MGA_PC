// SPDX-License-Identifier: MPL-2.0
using MGA_PC.Cli;
using MGA_PC.KSP;
using MGA_PC.Search;
using NUnit.Framework;
using System.Globalization;
namespace MGA_PC;
public partial class Cases
{
    [Test]
    public void LaytheParkingReplay()
    {
        const string id="7075682";
        var d=FlightData.Load(Path.Combine(DumpPath(id),"01-state.json"));
        var p=Recorded(id).Choose(null);
        var b=d.Find("Jool");
        var target=b.Snapshot(d.Find(b.Parent),d.Ut.Value,false);
        var moons=d.Bodies.Where(x=>x.Parent==b.Name).Select(x=>x.Snapshot(b,d.Ut.Value,false)).ToArray();
        var moon=moons.Single(m=>m.Name=="Laythe");
        double r=Arrival.Parking(target,10000,15000);
        Near(p.parkingRadius,r);
        Near(r,21000000);
        var options=new List<BrakePlan>();
        MoonBrake.Solve(p,target,moons,10000,report:options.Add,autoMargin:true);
        var brake=options.Single(x=>x.Moon==moon.Name);
        That(brake.MoonPe,Is.GreaterThan(MoonBrake.SafeRadius(moon,0)));
        That(brake.Pe,Is.GreaterThanOrEqualTo(target.Safe+10000));
        p.brakeOptions=options.ToArray();
        var direct=new Card(0,p,KerbinCalendar);
        var lunar=new Card(0,p.Choose(moon.Name),KerbinCalendar);
        // Independent vis-viva evaluation at each apsis, including the transfer burn.
        double V(double x,double y)=>Math.Sqrt(target.Mu*(2/x-2/(x+y)));
        double Via(double x,double y)=>Math.Abs(V(x,y)-V(x,r))+Math.Abs(V(r,x)-Math.Sqrt(target.Mu/r));
        double after=Math.Min(Via(brake.Pe,brake.Ap),Via(brake.Ap,brake.Pe));
        double baseline=EjectionPlan.Read(p.nodes.Last(n=>n.kind=="Capture").burn).Norm+Via(r,p.encounters.Last().pe);
        Near(direct.Capture,baseline,1e-6);
        Near(lunar.Capture,brake.AimDv+brake.CaptureDv+after,1e-6);
        Near(direct.Total-lunar.Total,p.ArrivalSaving(brake),1e-6);
        That(p.ArrivalSaving(brake),Is.GreaterThan(0));
        Console.WriteLine(FormattableString.Invariant($"ARR 15000 direct={baseline:F5} aim={brake.AimDv:F5} burn={brake.CaptureDv:F5} after={after:F5} lunar={lunar.Capture:F5} gain={p.ArrivalSaving(brake):F5} peAlt={brake.MoonPeAlt:F3}"));
    }
    [Test]
    public void PerfLineAndPresentation()
    {
        using var lang = new LocaleScope("pt-BR");
        var saved=CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture=new CultureInfo("pt-BR");
            var perf=new SearchPerf { Generated=32, Finished=32,Pruned=2, Evaluations=1200 };
            var log=perf.Line("X Y",3,8,4);
            That(log,Does.StartWith("[MGA_PC][PERF] target=X%20Y maxFlybys=3 workers=8 seq=0.00"));
            That(log,Does.Contain("seqs=30/32 pruned=2 evals=1200 routes=4"));
            That(log.Contains('\n'),Is.False);
            That(Human.TotalSpeed(4119),Is.EqualTo("4.119,0"));
            That(RouteAppearance.Tone(true,true),Is.EqualTo(RouteTone.Selected));
            That(RouteAppearance.Tone(false,true),Is.EqualTo(RouteTone.Hover));
            That(RouteAppearance.Tone(false,false),Is.EqualTo(RouteTone.Neutral));
            That(RouteAppearance.Mark(true),Is.Not.EqualTo(RouteAppearance.Mark(false)));
            That(RouteAppearance.SelectedEdge,Is.EqualTo(0x3ca7c7));
            That(RouteAppearance.HoverEdge,Is.EqualTo(0x4b5f6f));
        }
        finally {CultureInfo.CurrentCulture=saved;}
    }
    [Test]
    public void SearchBisectionRetainsReference()
    {
        var rng=new Random(41);
        for(int i=0;i<5000;i++)
        {
            Vec3d Make()=>new Vec3d(rng.NextDouble()*2-1,rng.NextDouble()*2-1,rng.NextDouble()*2-1);
            var a=Make(); var b=Make();
            double expected=Flyby.Radius(a,b,1,.01,100,out double e);
            double actual=Flyby.SearchRadius(a,b,1,.01,100,out double v);
            That(v,Is.EqualTo(e));
            That(actual,Is.EqualTo(expected));
        }
    }
    [Test]
    public void MemoizedMarchOneHasNoHeapAndKeepsTimeKeys()
    {
        var seq=StockCatalog().Take(3).ToArray();
        var reference=new MgaProblem(seq);
        var fast=new MgaProblem(seq);
        fast.PrepareSearch();
        var x=(double[])fast.Lower.Clone();
        for(int i=0;i<1000;i++)
        {
            x[0]=i%53*100;
            x[1]+=27;
            That(fast.Evaluate(x),Is.EqualTo(reference.Evaluate(x)));
        }
        That(Allocated(fast,x),Is.Zero);
    }
    [TestCase(.09113)]
    [TestCase(.6421)]
    [TestCase(.9722)]
    public void SafeSkippingBracketsNarrowIntersections(double impact)
    {
        const double mu=1e21,r=1e7;
        var ship=new StateVector(new Vec3d(r,0,0),new Vec3d(0,r,0));
        var start=new BodySnapshot("a",1e6,100,0,1000,ship,mu,10000);
        var opposite=Go(new StateVector(ship.R,-1*ship.V),mu,-2*impact);
        var other=new BodySnapshot("b",1e6,100,0,1000,opposite,mu,10000);
        var p=new MgaProblem(new[]{start,other});
        var trajectory=new Trajectory(2);
        trajectory.Legs[0]=new Leg{Start=0,End=1,Departure=ship,Arrival=Go(ship,mu,1)};
        That(EncounterScanner.Scan(p,trajectory,new[]{other},default),Is.EqualTo(other.Name));
        trajectory.Legs[0].End=impact/2;
        trajectory.Legs[0].Arrival=Go(ship,mu,impact/2);
        That(EncounterScanner.Scan(p,trajectory,new[]{other},default),Is.Null);
    }
}

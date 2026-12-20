// SPDX-License-Identifier: MPL-2.0
using MGA_PC.Cli;
using MGA_PC.KSP;
using MGA_PC.Search;
using NUnit.Framework;
namespace MGA_PC;
public partial class Cases
{
    [TestCase(220000,0,0,230000)]
    [TestCase(500000,50000,0,560000)]
    [TestCase(370000,0,385000,395000)]
    [TestCase(2000000,0,0,2020000)]
    public void SafeHyperbola(double radius,double atm,double terrain,double floor)
    {
        Near(MoonBrake.SafeRadius(radius,atm,terrain,0),floor);
        double mu=1e12;
        StateVector In(double r) => Go(new StateVector(new Vec3d(r,0,0),
            new Vec3d(0,Math.Sqrt(4e8+2*mu/r),0)),mu,-10);
        That(MoonBrake.SafeInbound(In(radius-500),mu,floor,out var impact),Is.False);
        That(impact,Is.LessThan(radius));
        That(MoonBrake.SafeInbound(In(floor-1),mu,floor,out _),Is.False);
        That(MoonBrake.SafeInbound(In(floor+1),mu,floor,out _),Is.True);
    }
    [Test]
    public void UrlumRejectsLegacyCorridor()
    {
        using var language = new LocaleScope("pt-BR");
        const string id="7738571";
        var p=Recorded(id);
        var d=FlightData.Load(Path.Combine(DumpPath(id),"01-state.json"));
        var old=p.Brake;
        var planet=d.Find(old.Planet);
        var target=planet.Snapshot(d.Find(planet.Parent),d.Ut.Value,false);
        var moons=d.Bodies.Where(b=>b.Parent==planet.Name).Select(b=>b.Snapshot(planet,d.Ut.Value,false)).ToArray();
        var moon=moons.Single(b=>b.Name==old.Moon);
        var patch=System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement[]>(
            File.ReadAllText(Path.Combine(DumpPath(id),"04-ksp-patches.json"))).Single(o=>o.GetProperty("body").GetString()==moon.Name);
        double pe=patch.GetProperty("PeR").GetDouble();
        Near(pe-moon.Radius,444.074351,.001);
        var arc=new Orbit(new Body(moon),patch.GetProperty("StartUT").GetDouble(),patch.GetProperty("EndUT").GetDouble(),pe,default);
        var rejection=Assert.Throws<InvalidOperationException>(()=>LunarFlight.Verify(old,new[]{arc}));
        That(rejection.Message,Does.Contain("inseguro"));
        That(p.Choose(null).Brake,Is.Null);
        var choices=new List<BrakePlan>();
        MoonBrake.Solve(p.Choose(null),target,moons,old.Margin,report:choices.Add,autoMargin:true);
        foreach(var x in choices)
        {
            var body=moons.Single(b=>b.Name==x.Moon);
            That(x.MoonPe,Is.GreaterThan(MoonBrake.SafeRadius(body,0)));
            Console.WriteLine($"SAFETY {x.Moon} alt={x.MoonPeAlt:R} floor={x.MoonMargin:R} aim={x.AimDv:R}");
        }
        That(choices.Any(x=>x.Moon==old.Moon),Is.True);
    }
}

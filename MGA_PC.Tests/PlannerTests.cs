// SPDX-License-Identifier: MPL-2.0
using MGA_PC.Cli;
using NUnit.Framework;
namespace MGA_PC;
public partial class Cases
{
    [Test]
    public void RealPhaseDrift()
    {
        var data = FlightData.Load(Example("epoch-183031"));
        var p = System.Text.Json.JsonSerializer.Deserialize<EjectionPlan>(File.ReadAllText(Example("burn-183031")), PlanWriter.Options);
        var b = data.Find(p.body).Snapshot(data.Find(p.parent), data.Ut.Value, false);
        var state = new StateVector(EjectionPlan.Read(p.position), EjectionPlan.Read(p.velocity));
        var q = Resync.Align(p, b, Go(state, p.mu, 5), null);
        Near(q.ut, p.ut - 5, 1e-4);
        Assert.Throws<ArgumentException>(() => Resync.Align(p, b, new StateVector(state.R, 1.1 * state.V), null));
        Near(FlightPlan.BurnSeconds(10, 100, 300, 500), 45.98, .1);
    }
    [Test]
    public void EveTargeting()
    {
        var r = Sensitivity.Run(Example("epoch-183031"), Example("burn-183031"), Example("exit-183031") + "l");
        Near(r.Actual - r.Nominal, -22838, 2);
        Near(r.Burn.Norm, .010814, 1e-6);
        Near(r.Corrected, r.Nominal, 20);
    }
    [TestCase(1e11)]
    [TestCase(1e13)]
    public void GridAndDsm(double radius)
    {
        double gm = 1.327e20;
        BodySnapshot B(string name, double a) => new(name, 4e14, 6e6, 1e5, 1e9, new StateVector(new(a, 0), new(0, Math.Sqrt(gm / a))), gm, 7e8);
        var pair = new[] { B("A", radius), B("B", radius * 1.3) };
        var basic = new MgaProblem(pair, t0: 30, launchWindow: 1000);
        var grid = new Porkchop(basic, 6);
        Near(grid.Departure[5], 1030);
        var p = new MgaProblem(pair, dsmMask: 1, t0: 30, launchWindow: 1000);
        double[] x = { 30, grid.Duration[1], .35, 0, 0, 0 };
        Near(p.Evaluate(x).DeltaV, grid.Cost[6], 1e-5);
        x[3] = 10;
        That(p.Evaluate(x).Valid, Is.True);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1024; i++)
            p.Evaluate(x);
        Near(GC.GetAllocatedBytesForCurrentThread() - before, 0);
        x[2] = 1;
        That(p.Evaluate(x).Valid, Is.False);
    }
}

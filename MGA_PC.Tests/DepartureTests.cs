// SPDX-License-Identifier: MPL-2.0
using NUnit.Framework;
using static System.Math;
namespace MGA_PC;
public partial class Cases
{
    static BodySnapshot[] StockCatalog()
    {
        var data = Real("snapshot");
        return data.Bodies.Where(b => b.Parent == "Sun").Select(b => b.Snapshot(data.Find("Sun"), data.Ut.Value, false)).ToArray();
    }
    static void VerifyBurn(Trajectory t, StateVector vessel, BodySnapshot b, double preferred)
    {
        That(t.Status, Is.EqualTo(SolverStatus.Success));
        var before = Go(vessel, b.Mu, t.Tau[0]);
        var after = new StateVector(before.R, before.V + t.Burns[0]);
        Check(after.R, t.Ejection.R, 1e-6);
        Check(after.V, t.Ejection.V, 1e-9);
        Near(after.R.Normalized().Dot(after.V), 0, 1e-8);
        That(Abs(t.Tau[0] - preferred) <= 3000, Is.True);
        var exit = Go(after, b.Mu, t.OutTime[0] - t.Tau[0]);
        var planet = b.At(t.OutTime[0]);
        Near(exit.R.Norm, b.Soi, .01);
        Check(exit.R + planet.R, t.Legs[0].Departure.R, .01);
        Check(exit.V + planet.V, t.Legs[0].Departure.V, .010001);
        Near(t.DeltaV, t.Burns.Sum(v => v.Norm), 1e-8);
    }
    [Test]
    public void RetooledFourRoutes()
    {
        var catalog = StockCatalog();
        var vessel = Real("snapshot").Vessel.Orbit.State.State();
        foreach (var names in new[] { "Kerbin,Eve", "Kerbin,Duna", "Kerbin,Eve,Jool", "Kerbin,Eve,Duna" })
        {
            var b = names.Split(',').Select(n => catalog.Single(c => c.Name == n)).ToArray();
            var p = new MgaProblem(b, altitudeMeters: b.Select(c => c.Name switch { "Kerbin" => 80000d, "Eve" => 110000d, "Jool" => 300000d, _ => 70000d }).ToArray());
            var best = DifferentialEvolution.Optimize(p, 42);
            var t = TrajectoryRefiner.Refine(p, best.X, catalog: catalog, vessel: vessel, windowSeconds: 3000);
            VerifyBurn(t, vessel, b[0], best.X[0]);
        }
    }
    [Test]
    public void InclinedEccentricDeparture()
    {
        var catalog = StockCatalog();
        var b = catalog.Single(c => c.Name == "Kerbin");
        // Periapsis 800 km from center, e=0.35, i=32 degrees.
        double i = 32 * PI / 180;
        var vessel = new StateVector(800000 * X, Sqrt(b.Mu * 1.35 / 800000) * new Vec3d(0, Cos(i), Sin(i)));
        var p = new MgaProblem(new[] { b, catalog.Single(c => c.Name == "Duna") }, altitudeMeters: new double[] { 80000, 70000 });
        var a = DifferentialEvolution.Optimize(p, 42);
        var t = TrajectoryRefiner.Refine(p, a.X, catalog: catalog, vessel: vessel, windowSeconds: 3000);
        VerifyBurn(t, vessel, b, a.X[0]);
        That(Abs(t.SynchronizedDeparture.Value.Before.V.Dot(t.Ejection.R.Normalized())) > 1, Is.True);
        var coupled = new MgaProblem(p.Bodies, altitudeMeters: new double[] { 80000, 70000 }, vessel: vessel);
        var best = DifferentialEvolution.Optimize(coupled, 42);
        VerifyBurn(TrajectoryRefiner.Refine(coupled, best.X, catalog: catalog, windowSeconds: 3000), vessel, b, best.X[0]);
    }
    [Test]
    public void NoWindowOrUnsafe()
    {
        var b = StockCatalog().Single(c => c.Name == "Kerbin");
        var s = new StateVector(800000 * X, Sqrt(b.Mu / 800000) * Y);
        That(DepartureSync.Solve(s, b, 1000 * X, b.Safe, 0, 0, 1, out _), Is.EqualTo(SolverStatus.NoSolution));
        That(DepartureSync.Solve(s, b, 1000 * X, 900000, 1000, 0, 3000, out _), Is.EqualTo(SolverStatus.NoSolution));
    }
    [Test]
    public void DepartureAllocation()
    {
        var b = StockCatalog().Single(c => c.Name == "Kerbin");
        var s = Real("snapshot").Vessel.Orbit.State.State();
        SolverStatus Run() => DepartureSync.Solve(s, b, 1000 * Y, b.Safe, 1000, 0, 3000, out _);
        That(Run(), Is.EqualTo(SolverStatus.Success));
        long mark = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 500; i++)
            Run();
        Near(GC.GetAllocatedBytesForCurrentThread() - mark, 0);
    }
}

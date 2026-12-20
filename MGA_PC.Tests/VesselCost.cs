// SPDX-License-Identifier: MPL-2.0
using NUnit.Framework;
namespace MGA_PC;
public partial class Cases
{
    [Test]
    public void EveCoupledCost()
    {
        var catalog = StockCatalog();
        var b = new[] { "Kerbin", "Eve" }.Select(n => catalog.Single(x => x.Name == n)).ToArray();
        var ship = Real("snapshot").Vessel.Orbit.State.State();
        var p = new MgaProblem(b, altitudeMeters: new double[] { 80000, 110000 }, vessel: ship);
        var x = DifferentialEvolution.Optimize(p, 42).X;
        var t = TrajectoryRefiner.Refine(p, x, catalog: catalog, windowSeconds: 3000);
        VerifyBurn(t, ship, b[0], x[0]);
        That(t.DeltaV < 2700 && EjectionSolver.PlaneResidual(ship, t.Ejection) < .1, Is.True);
        p.Evaluate(x);
        long mark = GC.GetAllocatedBytesForCurrentThread();
        double sum = 0;
        for (int j = 0; j < 1024; j++)
            sum += p.Evaluate(x).DeltaV;
        long bytes = GC.GetAllocatedBytesForCurrentThread() - mark;
        That(sum > 0, Is.True);
        Near(bytes, 0);
    }
}

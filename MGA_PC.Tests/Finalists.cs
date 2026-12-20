// SPDX-License-Identifier: MPL-2.0
using NUnit.Framework;
namespace MGA_PC;
public partial class Cases
{
    [Test]
    public void FinalistsAreDistinct()
    {
        var p = Synthetic.Route(false);
        var pool = DifferentialEvolution.Top(p, 42, 40, 4, default);
        That(pool.Length > 1 && pool.Length <= 4, Is.True);
        for (int i = 0; i < pool.Length; i++)
            for (int j = 0; j < i; j++)
            {
                That(pool[j].Score.DeltaV <= pool[i].Score.DeltaV, Is.True);
                That(pool[i].Score.DeltaV - pool[j].Score.DeltaV >= 5 ||
                    pool[i].X.Zip(pool[j].X, (a, b) => Math.Abs(a - b)).Max() >= 900, Is.True);
            }
    }
    [Test]
    public void FreeRegression()
    {
        var catalog = StockCatalog();
        var b = new[] { "Kerbin", "Eve" }.Select(n => catalog.Single(c => c.Name == n)).ToArray();
        var p = new MgaProblem(b, altitudeMeters: new double[] { 80000, 110000 });
        var best = DifferentialEvolution.Optimize(p, 42);
        Near(best.Score.DeltaV, 2575.178, .001);
        var t = TrajectoryRefiner.Refine(p, best.X, catalog: catalog);
        Near(t.DeltaV, 2540.946907, .00001);
        Near(TrajectoryRefiner.Refine(p, best.X, catalog: catalog, polish: false).DeltaV, 2540.950, .001);
        var old = TrajectoryRefiner.Refine(p, best.X, catalog: catalog, vessel: Real("snapshot").Vessel.Orbit.State.State(), windowSeconds: 3000, polish: false);
        Near(old.DeltaV, 3693.527, .001);
    }
}

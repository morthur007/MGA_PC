// SPDX-License-Identifier: MPL-2.0
using NUnit.Framework;
namespace MGA_PC;
public partial class Cases
{
    [TestCase(false)]
    [TestCase(true)]
    public void ReplayWithoutSoiReset(bool chain)
    {
        var catalog = StockCatalog();
        var seq = (chain ? "Kerbin,Eve,Kerbin,Duna" : "Kerbin,Eve").Split(',').Select(name => catalog.Single(b => b.Name == name)).ToArray();
        var x = chain ? new[] { 12743084.370823015, 2248789.0815001996, 6473549.486826616, 6841399.517122129 } : new[] { 12582128.345975634, 4269287.8138330765 };
        var p = new MgaProblem(seq, 9e7, altitudeMeters: seq.Select(b => b.Atmosphere + 10000).ToArray(), vessel: Real("snapshot").Vessel.Orbit.State.State());
        var old = TrajectoryRefiner.Refine(p, x, catalog: catalog, windowSeconds: 3000, polish: false);
        var fine = TrajectoryRefiner.Refine(p, x, catalog: catalog, windowSeconds: 3000);
        That(old.Status, Is.EqualTo(SolverStatus.Success));
        That(fine.Status, Is.EqualTo(SolverStatus.Success));
        That(old.EscapeVelocityError, Is.GreaterThan(.002));
        That(fine.EscapeVelocityError, Is.LessThan(1e-8));
        var before = BallisticReplay.Run(seq, old);
        var after = BallisticReplay.Run(seq, fine);
        int i = chain ? 1 : 0;
        That(Math.Abs(before[i].PeError), Is.GreaterThan(chain ? 5e6 : 2e4));
        That(Math.Abs(after[i].PeError), Is.LessThan(chain ? 10 : .1));
        That(after.Last(), Is.Not.Null);
    }
}

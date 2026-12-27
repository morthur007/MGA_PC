// SPDX-License-Identifier: MPL-2.0
using NUnit.Framework;
using MGA_PC.KSP;
namespace MGA_PC;
public partial class Cases
{
    [TestCase(.05)]
    [TestCase(.5)]
    [TestCase(1)]
    public void RetargetCoast(double error)
    {
        const double mu = 3.5316e12, r = 900000;
        double speed = Math.Sqrt(mu / r);
        var actual = new StateVector(new Vec3d(r, 0, 0), new Vec3d(.6 * error, speed, .8 * error));
        var dv = LiveTarget.Aim(actual, mu, new Vec3d(0, r, 0), Math.PI * r / (2 * speed));
        That((dv + new Vec3d(.6 * error, 0, .8 * error)).Norm, Is.LessThan(1e-6));
    }
    [Test]
    public void TcmDeadband()
    {
        That(NodeFrame.NeedsCorrection(3.4604619272302636e-6, .01), Is.False);
        That(NodeFrame.NeedsCorrection(.01, .01), Is.True);
        That(NodeFrame.NeedsCorrection(.005, .001), Is.True);
        Assert.Throws<ArgumentException>(() => NodeFrame.NeedsCorrection(.005, double.NaN));
    }
    [TestCase(false, 0d)]
    [TestCase(true, 0d)]
    [TestCase(true, 0d, true)]
    [TestCase(false, 329.1)]
    [NonParallelizable]
    public void ApplyIdealChain(bool multi, double drift, bool ghost=false)
    {
        var catalog = StockCatalog();
        var seq = (multi ? "Kerbin,Eve,Kerbin,Duna" : "Kerbin,Eve").Split(',').Select(s => catalog.Single(b => b.Name == s)).ToArray();
        var x = multi ? new[] { 12743084.370823015, 2248789.0815001996, 6473549.486826616, 6841399.517122129 } : new[] { 12582128.345975634, 4269287.8138330765 };
        var p = new MgaProblem(seq, 9e7, altitudeMeters: seq.Select(b => b.Atmosphere + 10000).ToArray(), vessel: Real("snapshot").Vessel.Orbit.State.State());
        var tr = TrajectoryRefiner.Refine(p, x, catalog: catalog, windowSeconds: 3000);
        var plan = FlightPlan.Build(seq, tr, "ideal", "Sun");
        var solver = new IdealSolver(seq, tr) { InjectPe = drift, HideKerbin=ghost };
        solver.UpdateFlightPlan();
        FlightGlobals.ActiveVessel = new Vessel(solver.flightPlan[0], solver);
        int dumps = 0;
        var chain = new NodeChain { Dump = _ => dumps++ };
        var logs = UnityEngine.Debug.Lines;
        logs.Clear();
        chain.Apply(plan, true, false, .01);
        ManualEjection.OnExit(plan.departure.exitUT, tr.LocalExit[0]);
        for (int i = 0; i < 60; i++)
            chain.Tick();
        That(logs.Count(l => l.Contains("encounter Eve ")), Is.EqualTo(1));
        using var evidence = System.Text.Json.JsonDocument.Parse(chain.LastInsertion);
        That(evidence.RootElement.GetProperty("identical").GetBoolean(), Is.True);
        if (drift > 0)
        {
            That(solver.maneuverNodes.Count, Is.EqualTo(1));
            That(chain.Status, Does.Contain("recuperados=True"));
            return;
        }
        Assert.That(solver.maneuverNodes.Count, Is.EqualTo(seq.Length), chain.Status);
        if (ghost) {
            That(solver.ProbeAdds,Is.EqualTo(1));
            That(chain.HasProbes,Is.False);
            That(chain.Incomplete,Is.Null);
        }
        Near(dumps, seq.Length);
        var replay = BallisticReplay.Run(seq, tr);
        for (int i = 1; i < seq.Length; i++)
        {
            var n = solver.maneuverNodes[i];
            var err = (KspOrbitAdapter.FromWorld(n.GetBurnVector(n.patch)) - EjectionPlan.Read(chain.Schedule[i].burn)).Norm;
            That(err, Is.LessThan(1e-6));
            That(chain.Schedule[i].closedLoopCorrectionDv, Is.LessThan(.01));
            Near(n.patch.StartUT, seq[i].ReferenceUT + replay[i - 1].EntryTime, 1e-7);
            Console.WriteLine($"ideal {plan.nodes[i].kind} {seq[i].Name} errorMps={err:G9}");
        }
        foreach (var line in logs.Where(l => l.Contains("] prefix ")))
        {
            That(line, Does.Contain("dtS=0 endDtS=0 dPeM=0 dr_sameUT=0 dv_sameUT=0 endDr_sameUT=0 endDv_sameUT=0 stable=True"));
        }
        That(logs.Count(l => l.Contains("stable=True")), Is.EqualTo(multi ? 21 : 4));
        chain.Adjust(plan, .01);
        Assert.That(solver.maneuverNodes.Count, Is.EqualTo(seq.Length), chain.Status);
        That(chain.Status, Does.Contain("Capture"));
        if (multi)
            That(chain.Status, Does.Contain("Flyby"));
    }
}

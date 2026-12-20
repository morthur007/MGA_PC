// SPDX-License-Identifier: MPL-2.0
using NUnit.Framework;
using static System.Math;
namespace MGA_PC;
public partial class Cases
{
    [Test]
    public void RssClosure()
    {
        var p = Synthetic.Route(true);
        var x = DifferentialEvolution.Optimize(p, 42).X;
        var t = TrajectoryRefiner.Refine(p, x);
        That(t.Status, Is.EqualTo(SolverStatus.Success));
        foreach (var leg in t.Legs)
            That(leg.PositionResidual < 1 && leg.EntryResidual < .01 && leg.ExitResidual < .01, Is.True);
        That(TrajectoryRefiner.Refine(p, x, limit: 4, tolerance: 1e-12).Status, Is.EqualTo(SolverStatus.NonConvergence));
    }
    [Test]
    public void Collision()
    {
        var leg = new Leg { Departure = new(X, .5 * Y), Arrival = new(-.5 * X, -1 * Y) };
        That(EncounterScanner.Central(leg, 1, .2), Is.True);
        That(EncounterScanner.Central(leg, 1, .1), Is.False);
    }
    [Test]
    public void SecondaryEncounter()
    {
        var p = Synthetic.Route(false);
        var t = TrajectoryRefiner.Refine(p, DifferentialEvolution.Optimize(p, 42).X);
        var l = t.Legs[0];
        var epoch = Go(l.Departure, p.Mu, -l.Start);
        var intruder = new BodySnapshot("intruso", 1e9, 1000, 0, 1e6, epoch, p.Mu, p.Bodies[0].CentralRadius);
        That(EncounterScanner.Scan(p, t, new[] { intruder }, default), Is.EqualTo("intruso"));
    }
    [Test]
    public void EjectionAndFrame()
    {
        var z = new Vec3d(0, 0, 1);
        var u = new Vec3d(1, 2, .3);
        Check(CoordinateFrame.Xzy(CoordinateFrame.Xzy(u)), u);
        That(EjectionSolver.Circular(u, z, 1, 1, out var r, out var dv), Is.EqualTo(SolverStatus.Success));
        Near(r.Z, 0);
        Near(r.Norm, 1);
        Near(r.Dot(dv), 0);
        Near((dv + z.Cross(r)).Norm, Sqrt(u.NormSq + 2));
        That(SoiCrossing.Create(Synthetic.Route(false).Bodies[0], 650000, 900, X, Y, true, out _), Is.EqualTo(SolverStatus.InvalidInput));
    }
}

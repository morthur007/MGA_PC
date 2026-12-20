// SPDX-License-Identifier: MPL-2.0
using NUnit.Framework;
using static System.Math;
namespace MGA_PC;
public partial class Cases
{
    [Test]
    public void Kerbin()
    {
        var b = Synthetic.Route(false).Bodies[0];
        double h = SoiCrossing.Transit(b.Mu, 700000, b.Soi, 900) / 3600;
        Near(h, 22.49, .01);
        Near(2 * h, 44.99, .01);
        Near(Flyby.Peri(900, b.Mu, 700000), 3301.6, .1);
        Near(360 / PI * Flyby.Half(900, b.Mu, 700000), 119.01, .02);
        foreach (bool inbound in new[] { true, false })
        {
            That(SoiCrossing.Create(b, 700000, 900, X, Y, inbound, out var c), Is.EqualTo(SolverStatus.Success));
            That(c.Inbound, Is.EqualTo(inbound));
            Check(Go(new(700000 * X, Flyby.Peri(900, b.Mu, 700000) * Y), b.Mu, c.Dt).R, c.Relative.R, .001);
        }
    }
    [Test]
    public void Refine()
    {
        var p = Synthetic.Route(false);
        var a = DifferentialEvolution.Optimize(p, 42);
        var t = TrajectoryRefiner.Refine(p, a.X);
        That(t.Status, Is.EqualTo(SolverStatus.Success));
        That(t.Residual < t.InitialResidual && t.Residual < .01, Is.True);
        That(Abs(t.InTime[1] + t.OutTime[1] - 2 * t.Tau[1]) > 1, Is.True);
    }
}

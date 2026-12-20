// SPDX-License-Identifier: MPL-2.0
using NUnit.Framework;
namespace MGA_PC;
public partial class Cases
{
    [Test]
    public void ExplicitAltitudes()
    {
        var bodies = Synthetic.Route(false).Bodies;
        var h = new double[] { 100000, 90000, 500000 };
        var p = new MgaProblem(bodies, altitudeMeters: h, capture: false);
        h[0] = 0;
        Near(p.MinRadius(0), 700000);
        Near(p.Burn(2, 1000), 0);
        try
        {
            _ = new MgaProblem(bodies, altitudeMeters: h);
        }
        catch (ArgumentOutOfRangeException) { return; }
        throw new Exception("Atmospheric periapsis accepted");
    }
    [Test]
    public void PlaneMismatch()
    {
        Near(EjectionSolver.PlaneResidual(new(X, Y), new(X, new(0, 0, 1))), Math.PI / 2);
        Near(EjectionSolver.PlaneResidual(new(X, Y), new(X, -1 * Y)), Math.PI);
    }
}

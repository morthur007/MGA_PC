// SPDX-License-Identifier: MPL-2.0
using NUnit.Framework;
namespace MGA_PC;
public partial class Cases
{
    [Test]
    public void ArrivalEnergy()
    {
        var b = Synthetic.Route(false).Bodies;
        var dest = b[^1];
        double ra = .95 * dest.Soi;
        var p = new MgaProblem(b, apoapsis: ra);
        double rp = p.MinRadius(2);
        double v = Flyby.Peri(2000, dest.Mu, rp) - p.Burn(2, 2000);
        Near((v * v / 2 - dest.Mu / rp) / (-dest.Mu / (rp + ra)), 1, 1e-11);
        That(p.Burn(2, 2000) < p.CircularArrival(2000), Is.True);
        try
        {
            _ = new MgaProblem(b, apoapsis: dest.Soi);
        }
        catch (ArgumentException) { return; }
        throw new Exception("Expected rejection");
    }
}

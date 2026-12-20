// SPDX-License-Identifier: MPL-2.0
using NUnit.Framework;
using static System.Math;
namespace MGA_PC;
public partial class Cases
{
    const double Earth = 398600441800000.0, Safe = 7015800.000000001;
    static void Fb(Vec3d a, Vec3d b, double e, double i, double d)
    {
        That(Flyby.Constraints(a, b, Earth, Safe, out var eq, out var iq, out var dv), Is.EqualTo(SolverStatus.Success));
        Near(eq, e, 1e-7);
        Near(iq, i);
        Near(dv, d, 1e-10);
    }
    [Test]
    public void F01()
    {
        Fb(7000 * X, 7100 * X, -1410000, -.5765796227347073, 100);
        Near(Flyby.Oberth(7000, 7100, Earth, Safe), 55.2, .05);
    }
    [Test] public void F02() => Fb(new(7200, -4567.7655, 1234.4233), new(7100, 220.123, -144.432), 23748967.80882015, -.1917270314802898, 1510.704060449003);
    [Test]
    public void F03()
    {
        // The reference case uses the literal 3.1415 instead of Math.PI.
        That(Flyby.Vout(X, Y, 2, 3.1415 / 3, 1, out var v), Is.EqualTo(SolverStatus.Success));
        Check(v, new(.5805947972994727, -.2594052027005272, .27714295365321495));
    }
    [Test]
    public void F04()
    {
        // e=2: turn limit pi/3, requested pi, residual 2pi/3.
        Flyby.Constraints(X, -2 * X, 1, 1, out _, out var iq, out var dv);
        Near(iq, 1.5);
        Near(dv, Sqrt(7));
        That(Flyby.Vout(X, 2 * X, 1, 0, 1, out _), Is.EqualTo(SolverStatus.DegenerateGeometry));
        That(Flyby.Vout(X, Y, 1, 0, 1, out _, 2), Is.EqualTo(SolverStatus.InvalidInput));
        That(Flyby.Constraints(default, Y, 1, 1, out _, out _, out _), Is.EqualTo(SolverStatus.InvalidInput));
    }
}

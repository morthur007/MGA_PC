// SPDX-License-Identifier: MPL-2.0
using NUnit.Framework;
using static System.Math;
namespace MGA_PC;
public partial class Cases
{
    static LambertArc Transfer(Vec3d a, Vec3d b, double t, bool cw, int max, int n)
    {
        var r = LambertIzzo.Solve(a, b, 1, t, cw, max);
        That(r.Status, Is.EqualTo(SolverStatus.Success));
        Near(r.Nmax, n);
        Near(r.Solutions.Count, 2 * n + 1);
        foreach (var arc in r.Solutions)
        {
            var end = Go(new(a, arc.V0), 1, t);
            Check(end.R, b, 2e-11);
            Check(end.V, arc.V1, 2e-11);
        }
        return r.Solutions[0];
    }
    [Test]
    public void L01()
    {
        var a = Transfer(X, Y, PI / 2, false, 0, 0);
        Check(a.V0, Y);
        Check(a.V1, -1 * X);
    }
    [Test]
    public void L02()
    {
        var a = Transfer(X, Y, 3 * PI / 2, true, 5, 0);
        Check(a.V0, -1 * Y);
        Check(a.V1, X);
        Near(a.X, -.3826834323650896);
    }
    [Test] public void L03() => Transfer(new(1.23, .1253232342323, .57235553354), new(.234233423, 1.8645645645, .234234234), 25.254856435, true, 10, 2);
    [Test]
    public void L04()
    {
        var a = Transfer(X, new(.75, -1.299038105676658), 1.5 - Log(2), true, 0, 0);
        Check(a.V0, -Sqrt(3) * Y);
        Check(a.V1, new(-.5, -1.4433756729740645));
    }
    [Test]
    public void Limits()
    {
        foreach (var b in new[] { X, 2 * X, -1 * X })
            That(LambertIzzo.Solve(X, b, 1, 2).Status, Is.EqualTo(SolverStatus.DegenerateGeometry));
        That(LambertIzzo.Solve(X, Y, 0, 1).Status, Is.EqualTo(SolverStatus.InvalidInput));
        That(LambertIzzo.Solve(X, Y, 1, 0).Status, Is.EqualTo(SolverStatus.InvalidInput));
        That(LambertIzzo.Solve(default, Y, 1, 1).Status, Is.EqualTo(SolverStatus.InvalidInput));
        var st = new StateVector(X, Sqrt(2) * Y);
        Check(Go(st, 1, 0).V, st.V);
        Near(Transfer(X, Go(st, 1, 1).R, 1, false, 0, 0).X, 1, 1e-12);
    }
    [Test]
    public void Stress2048()
    {
        var rng = new Random(892);
        for (int i = 0; i < 2048; i++)
        {
            double speed = (i % 2 == 0 ? .8 : 1.5) + .45 * rng.NextDouble(), t = .05 + 1.5 * rng.NextDouble();
            var s = new StateVector(X, new(.1 * rng.NextDouble(), speed, .05));
            var e = Go(s, 1, t);
            Orbit(s, 1, t, e);
            var a = Transfer(X, e.R, t, false, 0, 0);
            Check(a.V0, s.V, 2e-11);
        }
    }
}

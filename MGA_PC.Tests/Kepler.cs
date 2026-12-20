// SPDX-License-Identifier: MPL-2.0
using NUnit.Framework;
using static System.Math;
namespace MGA_PC;
public partial class Cases
{
    static void That<T>(T value, NUnit.Framework.Constraints.IResolveConstraint rule)
    {
        if (!rule.Resolve().ApplyTo(value).IsSuccess)
            throw new Exception($"Actual {value}, expected {rule}");
    }
    static void Near(double a, double b, double tol = 1e-13)
    {
        if (!(Abs(a - b) <= tol))
            throw new Exception($"{a:R} vs {b:R} tol {tol}");
    }
    static void Check(Vec3d a, Vec3d b, double tol = 1e-13) => Near((a - b).Norm, 0, tol);
    static StateVector Go(StateVector s, double mu, double t)
    {
        That(KeplerPropagator.Propagate(s, mu, t, out var e), Is.EqualTo(SolverStatus.Success));
        return e;
    }
    static void Orbit(StateVector s, double mu, double t, StateVector expected)
    {
        var e = Go(s, mu, t);
        Check(e.R, expected.R);
        Check(e.V, expected.V);
        That(KeplerPropagator.Lagrangian(s, mu, t, out var l), Is.EqualTo(SolverStatus.Success));
        Check(e.R, l.R);
        Check(e.V, l.V);
        var back = Go(e, mu, -t);
        Check(back.R, s.R, 2e-11);
        Check(back.V, s.V, 2e-11);
        Near(e.V.NormSq - 2 * mu / e.R.Norm, s.V.NormSq - 2 * mu / s.R.Norm, 1e-11);
        Check(e.R.Cross(e.V), s.R.Cross(s.V), 1e-11);
    }
    static Vec3d X = new(1, 0), Y = new(0, 1);
    [Test] public void K01() => Orbit(new(X, Y), 1, PI / 2, new(Y, -1 * X));
    [Test] public void K02() => Orbit(new(new(1.223, .3123, -.432), new(-3.06345, 4.43234, -.874634)), 1.24, 3.56, new(new(-10.013920557372745, 15.352639797672829, -3.183259872422725), new(-3.149440891315251, 4.191641432837292, -.762179106990393)));
    [Test] public void K03() => Orbit(new(new(1.23, .12, -.53), new(.0456, 1, .2347623)), 1.34, 7.32, new(new(.04322525778936694, -1.3187148031966465, -.3566980626026463), new(.9223897138305034, .18875607625417432, -.3722128151635408)));
}

// SPDX-License-Identifier: MPL-2.0
using System;
using static System.Math;
namespace MGA_PC
{
    public sealed class Targeting
    {
        public double Nominal, Actual, Corrected, CorrectionUT, DirectionalDerivative;
        public Vec3d Burn;
        // Each exit state is relative to the departing body at its own UT.
        public static Targeting Measure(BodySnapshot origin, BodySnapshot target, EjectionPlan p, double actualUT, StateVector actual)
        {
            double mu = origin.CentralMu, epoch = origin.ReferenceUT;
            if (target.ReferenceUT != epoch || target.CentralMu != mu || target.Name != p.sequence[1])
                throw new ArgumentException("Referencial incompatível");
            StateVector Go(StateVector s, double dt)
            {
                if (KeplerPropagator.Propagate(s, mu, dt, out var a) != SolverStatus.Success)
                    throw new ArithmeticException("Propagação TCM");
                return a;
            }
            StateVector Global(double time, StateVector local)
            {
                var b = origin.At(time - epoch);
                return new StateVector(b.R + local.R, b.V + local.V);
            }
            var nominal = Global(p.exitUT, new StateVector(EjectionPlan.Read(p.exitPosition), EjectionPlan.Read(p.exitVelocity)));
            var measured = Global(actualUT, actual);
            var aligned = Go(measured, p.exitUT - actualUT);
            double Peri(StateVector start, double ut, out double entry, out Vec3d point)
            {
                StateVector Local(double t)
                {
                    var b = target.At(t - epoch);
                    var ship = Go(start, t - ut);
                    return new StateVector(ship.R - b.R, ship.V - b.V);
                }
                double lo = ut, hi = p.epochs[1];
                if (!(hi > lo && Local(lo).R.Norm > target.Soi && Local(hi).R.Norm < target.Soi))
                    throw new ArithmeticException("Entrada SOI fora do intervalo balístico");
                for (int j = 0; j < 55; j++)
                {
                    double mid = (lo + hi) / 2;
                    if (Local(mid).R.Norm > target.Soi)
                        lo = mid;
                    else
                        hi = mid;
                }
                entry = hi;
                point = Go(start, hi - ut).R;
                var s = Local(hi);
                if (s.R.Dot(s.V) >= 0)
                    throw new ArithmeticException("Saída em vez de entrada");
                var h = s.R.Cross(s.V);
                return h.NormSq / target.Mu / (1 + (s.V.Cross(h) / target.Mu - s.R.Normalized()).Norm);
            }
            var r = new Targeting();
            r.Nominal = Peri(nominal, p.exitUT, out var end, out var aim);
            r.Actual = Peri(measured, actualUT, out _, out _);
            var opposite = new StateVector(2 * nominal.R - aligned.R, 2 * nominal.V - aligned.V);
            r.DirectionalDerivative = (r.Actual - Peri(opposite, p.exitUT, out _, out _)) / 2;
            r.CorrectionUT = (actualUT + end) / 2;
            var coast = Go(measured, r.CorrectionUT - actualUT);
            if (LambertIzzo.Single(coast.R, aim, mu, end - r.CorrectionUT, out var arc, coast.R.Cross(coast.V).Z < 0) != SolverStatus.Success)
                throw new ArithmeticException("Lambert TCM");
            r.Burn = arc.V0 - coast.V;
            r.Corrected = Peri(new StateVector(coast.R, arc.V0), r.CorrectionUT, out _, out _);
            return r;
        }
    }
}

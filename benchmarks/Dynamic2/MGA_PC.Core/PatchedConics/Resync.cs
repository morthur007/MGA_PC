// SPDX-License-Identifier: MPL-2.0
using System;
using static System.Math;
namespace MGA_PC
{
    public static class Resync
    {
        // State of the current osculating orbit evaluated at the original burn epoch.
        public static EjectionPlan Align(EjectionPlan p, BodySnapshot b, StateVector state, Action<string> log)
        {
            double mu = b.Mu;
            var original = new StateVector(EjectionPlan.Read(p.position), EjectionPlan.Read(p.velocity));
            double Axis(StateVector s) => 1 / (2 / s.R.Norm - s.V.NormSq / mu);
            double E(StateVector s) => (s.V.Cross(s.R.Cross(s.V)) / mu - s.R.Normalized()).Norm;
            Vec3d Normal(StateVector s) => s.R.Cross(s.V).Normalized();
            double a = Axis(original), da = Axis(state) - a, de = E(state) - E(original);
            double di = Acos(MathCompat.Unit(Normal(state).Dot(Normal(original))));
            double dr = (original.R - state.R).Norm, dv = (original.V - state.V).Norm;
            string report = $"da={da:R} m de={de:R} di={di:R} rad dr={dr:R} m dv={dv:R} m/s dtUT={p.ut - b.ReferenceUT:R} s";
            log?.Invoke(report);
            if (!(Abs(da) < .002 * a && Abs(de) < .002 && di < .002 && dr < 2.01 * a && dv < 2.1 * original.V.Norm))
                throw new ArgumentException("Drift excedido " + report);
            var fired = original.V + EjectionPlan.Read(p.burn);
            double speed = Sqrt(fired.NormSq - 2 * mu / original.R.Norm);
            double half = Flyby.Half(speed, mu, original.R.Norm);
            var excess = speed * (Cos(half) * fired.Normalized() - Sin(half) * original.R.Normalized());
            double period = 2 * PI * Sqrt(a * a * a / mu);
            if (KeplerPropagator.Propagate(state, mu, -period, out var epoch) != SolverStatus.Success ||
               DepartureSync.Solve(epoch, b, excess, b.Safe, period, Max(0, b.ReferenceUT + 31 - p.ut + period), 2 * period, out var d) != SolverStatus.Success ||
               SoiCrossing.Create(b, d.After.R.Norm, speed, d.After.R.Normalized(), d.After.V.Normalized(), false, out var exit) != SolverStatus.Success)
                throw new ArgumentException("Sem fase de saída segura");
            var q = p.Copy();
            q.position = FlightPlan.V(d.Before.R);
            q.velocity = FlightPlan.V(d.Before.V);
            q.burn = FlightPlan.V(d.Burn);
            q.ut = q.epochs[0] = p.ut + d.Tau - period;
            q.total += d.Burn.Norm - EjectionPlan.Read(p.burn).Norm;
            q.exitUT = q.ut + exit.Dt;
            q.exitPosition = FlightPlan.V(exit.Relative.R);
            q.exitVelocity = FlightPlan.V(exit.Relative.V);
            log?.Invoke($"DepartureSync dtUT={q.ut - p.ut:R} s");
            q.Check(p.vessel, b.Name, p.parent, b.ReferenceUT, mu, b.Soi);
            return q;
        }
    }
}

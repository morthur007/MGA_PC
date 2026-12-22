// SPDX-License-Identifier: MPL-2.0
using System;
using static System.Math;
namespace MGA_PC
{
    public static class CourseCorrection
    {
        public const double Lead = 120, Buffer = 120;
        public static bool Allowed(double now, double ut, double entry) =>
            MathCompat.IsFinite(ut) && ut > now && ut >= now + Lead && ut <= entry - Buffer;

        // Latest feasible sample first. A pre-existing impulse is re-evaluated at its own UT.
        public static bool Select(double now, double start, double entry, double budget, double minimum,
            Func<double, Vec3d?> evaluate, out double ut, out Vec3d burn, out string reason, double? fixedUT = null)
        {
            ut = 0;
            burn = default;
            if (!(minimum >= 0 && minimum <= budget && budget > 0 && MathCompat.IsFinite(budget)))
                throw new ArgumentException("Confira mínimo e orçamento de TCM.");
            double lo = Max(now + Lead, start), hi = entry - Buffer;
            reason = "Sem janela futura para TCM antes da próxima SOI";
            if (hi < lo)
                return false;
            bool tiny = false, attempted = false;
            for (int i = 18; i >= 0; i--)
            {
                double t = fixedUT ?? (lo + (hi - lo) * (i / 20.0));
                if (t >= lo && Allowed(now, t, entry))
                {
                    attempted = true;
                    try
                    {
                        var dv = evaluate(t);
                        if (dv.HasValue && dv.Value.Norm <= budget)
                        {
                            if (dv.Value.Norm >= minimum && dv.Value.Norm > 0)
                            {
                                ut = t;
                                burn = dv.Value;
                                reason = "";
                                return true;
                            }
                            tiny = true;
                        }
                    }
                    catch (ArithmeticException) { /* Try an earlier point. */ }
                }
                if (fixedUT.HasValue)
                    break;
            }
            if (attempted)
                reason = tiny ? "TCM abaixo do mínimo executável" : "Sem TCM viável nos patches e orçamento disponíveis";
            return false;
        }

        static StateVector Move(StateVector s, double mu, double dt)
        {
            if (KeplerPropagator.Propagate(s, mu, dt, out var y) != SolverStatus.Success)
                throw new ArithmeticException("Propagação do encontro secundário");
            return y;
        }

        // One observed child encounter on the outbound branch. Refine the two lunar
        // crossings and the parent's escape against their own moving SOI surfaces.
        public static StateVector Escape(StateVector post, double ut, BodySnapshot parent, BodySnapshot child,
            double ingress, double egress, double escape, out double end)
        {
            var state = post;
            double epoch = ut;
            for (int stage = child == null ? 2 : 0; stage < 3; stage++)
            {
                bool enter = stage == 0, outer = stage == 2;
                // At long mission epochs one UT step can span more than the
                // crossing tolerance. Iterate on elapsed time on this arc.
                double dt = (enter ? ingress : outer ? escape : egress) - epoch;
                double radius = outer ? parent.Soi : child.Soi;
                bool found = false;
                for (int j = 0; j < 12; j++)
                {
                    double t = epoch + dt;
                    if (t <= epoch)
                        break;
                    var s = Move(state, stage == 1 ? child.Mu : parent.Mu, dt);
                    var moon = outer ? default : child.At(t - child.ReferenceUT);
                    var rel = enter ? new StateVector(s.R - moon.R, s.V - moon.V) : s;
                    double rate = rel.R.Normalized().Dot(rel.V);
                    if (enter ? rate >= 0 : rate <= 0)
                        break;
                    double gap = rel.R.Norm - radius;
                    if (Abs(gap) < .0001)
                    {
                        if (enter)
                        {
                            var h = rel.R.Cross(rel.V);
                            if (h.NormSq / child.Mu / (1 + (rel.V.Cross(h) / child.Mu - rel.R.Normalized()).Norm) < child.Safe)
                                throw new ArithmeticException("Periastro secundário inseguro");
                        }
                        state = stage == 1 ? new StateVector(s.R + moon.R, s.V + moon.V) : rel;
                        epoch = t;
                        found = true;
                        break;
                    }
                    dt -= gap / rate;
                }
                if (!found)
                    throw new ArithmeticException(outer ? "Saída da SOI não confirmada: " + parent.Name : "Travessia secundária não confirmada: " + child.Name);
            }
            end = epoch;
            var body = parent.At(end - parent.ReferenceUT);
            return new StateVector(body.R + state.R, body.V + state.V);
        }

        public static Vec3d Assist(StateVector incoming, double ut, Vec3d nominal, BodySnapshot parent,
            BodySnapshot child, double ingress, double egress, double escape, Boundary target, double mu, double periUT)
        {
            Vec3d Residual(Vec3d dv)
            {
                var solar = Escape(new StateVector(incoming.R, incoming.V + dv), ut, parent, child, ingress, egress, escape, out double t);
                return LiveTarget.AimEncounter(solar, parent.CentralMu, t, target, mu, periUT);
            }
            var x = nominal;
            for (int i = 0; i < 10; i++)
            {
                var f = Residual(x);
                if (f.Norm < (child == null ? 1e-10 : 1e-8))
                    return x;
                const double h = .0001;
                Vec3d Col(Vec3d d) => (Residual(x + d) - Residual(x - d)) / (2 * h);
                var a = Col(new Vec3d(h, 0, 0));
                var b = Col(new Vec3d(0, h, 0));
                var c = Col(new Vec3d(0, 0, h));
                double det = a.Dot(b.Cross(c));
                if (!(Abs(det) > 1e-12))
                    break;
                x -= new Vec3d(f.Dot(b.Cross(c)), a.Dot(f.Cross(c)), a.Dot(b.Cross(f))) / det;
            }
            throw new ArithmeticException("Sem fechamento com encontro secundário");
        }
    }
}

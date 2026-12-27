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
            Func<double, Vec3d?> evaluate, out double ut, out Vec3d burn, out string reason, double? fixedUT = null, bool allowFallback = false)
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
            if (fixedUT.HasValue)
            {
                double t = fixedUT.Value;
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
                    catch (ArithmeticException) { /* Fall through if fallback allowed. */ }
                }
                if (!allowFallback)
                {
                    if (attempted)
                        reason = tiny ? "TCM abaixo do mínimo executável" : "Sem TCM viável nos patches e orçamento disponíveis";
                    return false;
                }
            }
            for (int i = 18; i >= 0; i--)
            {
                double t = lo + (hi - lo) * (i / 20.0);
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
            }
            if (attempted)
                reason = tiny ? "TCM abaixo do mínimo executável" : "Sem TCM viável nos patches e orçamento disponíveis";
            return false;
        }

        // Sensitivity- and Δv-aware selection across the transfer window.
        // Avoids giant-lever-arm boundary spikes (e.g., right at origin SOI exit) when a
        // lower-sensitivity heliocentric sample exists within budget.
        // Reports belowMinimum=true when the correction is smaller than minimum so callers
        // treat it as on-target rather than a failure.
        public static bool SelectBest(double now, double start, double entry, double budget, double minimum,
            Func<double, Vec3d?> evaluate, Func<double, Vec3d, double> sensitivity,
            out double ut, out Vec3d burn, out double chosenSensitivity, out bool belowMinimum, out string reason,
            bool avoidStartBoundary = false)
        {
            ut = 0;
            burn = default;
            chosenSensitivity = double.NaN;
            belowMinimum = false;
            if (!(minimum >= 0 && minimum <= budget && budget > 0 && MathCompat.IsFinite(budget)))
                throw new ArgumentException("Confira mínimo e orçamento de TCM.");
            double lo = Max(now + Lead, start), hi = entry - Buffer;
            reason = "Sem janela futura para TCM antes da próxima SOI";
            if (hi < lo)
                return false;

            bool attempted = false, tiny = false, found = false;
            double bestScore = double.PositiveInfinity;
            double bestFallbackScore = double.PositiveInfinity;
            double bestFallbackUt = 0, bestFallbackSens = double.NaN;
            Vec3d bestFallbackBurn = default;
            double startMargin = avoidStartBoundary ? Max(60.0, 0.02 * (hi - lo)) : 0.0;

            for (int i = 18; i >= 0; i--)
            {
                double t = lo + (hi - lo) * (i / 20.0);
                if (t < lo || !Allowed(now, t, entry))
                    continue;
                attempted = true;
                try
                {
                    var dv = evaluate(t);
                    if (!dv.HasValue)
                        continue;
                    double mag = dv.Value.Norm;
                    if (!MathCompat.IsFinite(mag))
                        continue;
                    if (mag < minimum || mag <= 0)
                    {
                        tiny = true;
                        continue;
                    }
                    if (mag > budget)
                        continue;

                    double sens = sensitivity != null ? sensitivity(t, dv.Value) : double.NaN;
                    // Score combines Δv with sensitivity penalty (prefer lower sensitivity & lower Δv).
                    double score = MathCompat.IsFinite(sens) && sens > 0 ? mag * (1.0 + sens / 1e7) : mag;
                    bool nearStart = avoidStartBoundary && (t - lo) < startMargin;
                    if (nearStart)
                    {
                        if (score < bestFallbackScore)
                        {
                            bestFallbackScore = score;
                            bestFallbackUt = t;
                            bestFallbackBurn = dv.Value;
                            bestFallbackSens = sens;
                        }
                    }
                    else if (score < bestScore)
                    {
                        bestScore = score;
                        ut = t;
                        burn = dv.Value;
                        chosenSensitivity = sens;
                        found = true;
                    }
                }
                catch (ArithmeticException) { /* Try another sample. */ }
            }

            if (!found && bestFallbackScore < double.PositiveInfinity)
            {
                ut = bestFallbackUt;
                burn = bestFallbackBurn;
                chosenSensitivity = bestFallbackSens;
                found = true;
            }

            if (found)
            {
                reason = "";
                return true;
            }
            if (attempted && tiny)
            {
                belowMinimum = true;
                reason = "TCM abaixo do mínimo executável";
                return false;
            }
            if (attempted)
                reason = "Sem TCM viável nos patches e orçamento disponíveis";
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
            BodySnapshot child, double ingress, double egress, double escape, Boundary target, double mu, double periUT, FlightPlan plan = null)
        {
            var fit = FlybyRefit.Solve(incoming, ut, nominal, parent, child, ingress, egress, escape, target, mu, periUT, plan);
            if (!fit.Converged)
                throw new ArithmeticException("Sem fechamento com encontro secundário");
            return fit.Burn;
        }
    }
}

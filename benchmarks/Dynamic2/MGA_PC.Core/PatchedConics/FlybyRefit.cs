// SPDX-License-Identifier: MPL-2.0
using System;
using static System.Math;
namespace MGA_PC
{
    public struct FlybyFit
    {
        public Vec3d Burn;
        public bool Converged;
        public int Iterations;
        // Velocity discontinuity still left at the next encounter (m/s).
        public double ResidualMps;
        // Predicted next SOI entry against the plan. NaN when no crossing is found.
        public double NextDtS, NextDrM, NextDPeM;
    }

    // A flyby impulse must reach the next encounter. Aiming only at the nominal
    // SOI exit position leaves the exit velocity free, and the error then grows
    // over the whole following leg and feeds the next flyby.
    public static class FlybyRefit
    {
        const int MaxIterations = 20;
        const double Exact = 1e-8, Acceptable = 1e-5, Step = 1e-4;

        public static FlybyFit Solve(StateVector incoming, double ut, Vec3d nominal, BodySnapshot parent,
            BodySnapshot child, double ingress, double egress, double escape, Boundary next, double nextMu, double periUT,
            FlightPlan plan = null)
        {
            int? branch = null;
            bool clockwise = false;
            if (plan != null && plan.IsReturn(next.leg))
            {
                // A split return is retargeted at the DSM, never with the full ballistic arc.
                if(plan.returnArc?.Length>0)throw new ArithmeticException("Split return requires DSM targeting");
                double span = plan.returnYears * Search.Arrival.Period(parent);
                double elapsed = periUT - plan.departure.epochs[next.leg - 1];
                // A 2:1 return is not necessarily a two-revolution Lambert arc.
                // Check the stored ratio independently from the finite-SOI branch.
                if (parent.Name != next.body || (plan.returnYears != 1 && plan.returnYears != 2) ||
                    !(Abs(elapsed - span) <= span / 2) || plan.returnBranch < 0)
                    throw new ArithmeticException("Invalid resonant flyby ratio or branch");
                int offset=6*plan.encounters.Length;
                if (plan.returnSolution==null || plan.returnSolution.Length<=offset ||
                    !(Abs(elapsed-span-plan.returnSolution[offset]*100)<=.001))
                    throw new ArithmeticException("Inconsistent resonant return epoch");
                var savedExit=plan.boundaries[2*(next.leg-1)];
                clockwise=EjectionPlan.Read(savedExit.primaryR).Cross(EjectionPlan.Read(savedExit.primaryV)).Z<0;
                branch = plan.returnBranch;
            }
            bool Residual(Vec3d dv, out Vec3d f)
            {
                f = default;
                try
                {
                    var solar = CourseCorrection.Escape(new StateVector(incoming.R, incoming.V + dv), ut, parent, child,
                        ingress, egress, escape, out double t);
                    if (branch.HasValue)
                    {
                        // Match the same finite SOI endpoint and solution ordering as Close.
                        var arcs = LambertIzzo.Solve(solar.R, EjectionPlan.Read(next.primaryR),
                            parent.CentralMu, next.ut-t, clockwise, 1);
                        if (branch.Value >= arcs.Solutions.Count) return false;
                        f = arcs.Solutions[branch.Value].V0 - solar.V;
                    }
                    else f = LiveTarget.AimEncounter(solar, parent.CentralMu, t, next, nextMu, periUT);
                    return MathCompat.IsFinite(f.Norm);
                }
                catch (ArithmeticException) { return false; }
            }

            var fit = new FlybyFit { Burn = nominal, ResidualMps = double.PositiveInfinity, NextDtS = double.NaN, NextDrM = double.NaN, NextDPeM = double.NaN };
            var x = nominal;
            if (!Residual(x, out var current))
                return fit;
            for (; fit.Iterations < MaxIterations && current.Norm >= Exact; fit.Iterations++)
            {
                bool Column(Vec3d d, out Vec3d c)
                {
                    c = default;
                    if (!Residual(x + d, out var plus) || !Residual(x - d, out var minus))
                        return false;
                    c = (plus - minus) / (2 * Step);
                    return true;
                }
                if (!Column(new Vec3d(Step, 0, 0), out var a) || !Column(new Vec3d(0, Step, 0), out var b) || !Column(new Vec3d(0, 0, Step), out var c2))
                    break;
                double det = a.Dot(b.Cross(c2));
                if (!(Abs(det) > 1e-12))
                    break;
                var step = new Vec3d(current.Dot(b.Cross(c2)), a.Dot(current.Cross(c2)), a.Dot(b.Cross(current))) / det;
                bool improved = false;
                for (double scale = 1; scale > 1e-3; scale *= .5)
                {
                    var trial = x - scale * step;
                    if (Residual(trial, out var f) && f.Norm < current.Norm)
                    {
                        x = trial;
                        current = f;
                        improved = true;
                        break;
                    }
                }
                if (!improved)
                    break;
            }
            fit.Burn = x;
            fit.ResidualMps = current.Norm;
            fit.Converged = current.Norm < Acceptable;
            Measure(ref fit, incoming, ut, parent, child, ingress, egress, escape, next, nextMu);
            return fit;
        }

        static void Measure(ref FlybyFit fit, StateVector incoming, double ut, BodySnapshot parent, BodySnapshot child,
            double ingress, double egress, double escape, Boundary next, double nextMu)
        {
            try
            {
                var solar = CourseCorrection.Escape(new StateVector(incoming.R, incoming.V + fit.Burn), ut, parent, child,
                    ingress, egress, escape, out double exit);
                var localR = EjectionPlan.Read(next.localR);
                var planet = new StateVector(EjectionPlan.Read(next.primaryR) - localR,
                    EjectionPlan.Read(next.primaryV) - EjectionPlan.Read(next.localV));
                double soi = localR.Norm, t = next.ut;
                for (int i = 0; i < 16; i++)
                {
                    if (KeplerPropagator.Propagate(solar, parent.CentralMu, t - exit, out var s) != SolverStatus.Success ||
                        KeplerPropagator.Propagate(planet, parent.CentralMu, t - next.ut, out var p) != SolverStatus.Success)
                        return;
                    var r = s.R - p.R;
                    var v = s.V - p.V;
                    double rate = r.Normalized().Dot(v), miss = r.Norm - soi;
                    if (Abs(miss) < .01)
                    {
                        var h = r.Cross(v);
                        double pe = h.NormSq / nextMu / (1 + (v.Cross(h) / nextMu - r.Normalized()).Norm);
                        var nh = localR.Cross(EjectionPlan.Read(next.localV));
                        double expected = nh.NormSq / nextMu / (1 + (EjectionPlan.Read(next.localV).Cross(nh) / nextMu - localR.Normalized()).Norm);
                        fit.NextDtS = t - next.ut;
                        fit.NextDrM = (r - localR).Norm;
                        fit.NextDPeM = pe - expected;
                        return;
                    }
                    if (!(rate < 0))
                        return;
                    t -= miss / rate;
                }
            }
            catch (ArithmeticException) { }
        }
    }
}

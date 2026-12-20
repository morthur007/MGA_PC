// SPDX-License-Identifier: MPL-2.0
using System;
using System.Threading;
using static System.Math;
namespace MGA_PC
{
    public readonly struct Departure
    {
        public readonly double Tau;
        public readonly StateVector Before, After;
        public Vec3d Burn => After.V - Before.V;
        public Departure(double tau, StateVector before, Vec3d velocity)
        {
            Tau = tau;
            Before = before;
            After = new StateVector(before.R, velocity);
        }
    }

    // One impulse at the periapsis of an outgoing hyperbola. The incoming
    // parking ellipse need not have zero radial velocity at this point.
    public static class DepartureSync
    {
        public static SolverStatus Solve(StateVector epoch, BodySnapshot body, Vec3d excess,
            double minimum, double preferred, double earliest, double latest, out Departure result,
            CancellationToken token = default, Action<Departure> trace = null, int cells = 128, bool reducedPhase = false)
        {
            result = default;
            if (cells < 2 || cells > 1048576)
                return SolverStatus.InvalidInput;
            double mu = body.Mu, speed = excess.Norm;
            var h = epoch.R.Cross(epoch.V);
            if (!(h.Norm > 0 && speed > 0 && minimum >= body.Safe && minimum < body.Soi &&
                earliest >= 0 && latest >= earliest && MathCompat.IsFinite(latest + Abs(preferred) + speed)))
                return SolverStatus.InvalidInput;
            var u = excess / speed;
            var r0 = epoch.R.Normalized();
            var eccentricity = epoch.V.Cross(h) / mu - r0;
            double e = eccentricity.Norm, p = h.NormSq / mu;
            if (!(e < 1 && p / (1 + e) >= body.Safe && p / (1 - e) < body.Soi))
                return SolverStatus.NoSolution;
            double a = p / (1 - e * e), n = Sqrt(mu / (a * a * a)), period = 2 * PI / n;
            var x = e > 1e-12 ? eccentricity / e : r0;
            var y = h.Normalized().Cross(x);
            double Mean(double f)
            {
                double E = Atan2(Sqrt(1 - e * e) * Sin(f), e + Cos(f));
                return E - e * Sin(E);
            }
            double m0 = Mean(Atan2(r0.Dot(y), r0.Dot(x)));
            double ux = u.Dot(x), uy = u.Dot(y), k = p * speed * speed / mu;
            // rhat dot u = -1/e_h, e_h = 1 + r*vinf²/mu.
            double Gap(double f)
            {
                double c = Cos(f), d = 1 + e * c;
                return ux * c + uy * Sin(f) + d / (d + k);
            }
            double best = double.PositiveInfinity;
            double left = 0, fl = Gap(0);
            for (int j = 1; j <= cells; j++)
            {
                token.ThrowIfCancellationRequested();
                double right = 2 * PI * j / cells, fr = Gap(right);
                if (fl * fr <= 0)
                {
                    double lo = left, hi = right;
                    for (int i = 0; i < 54; i++)
                    {
                        double mid = (lo + hi) / 2;
                        if (fl * Gap(mid) <= 0)
                            hi = mid;
                        else
                            lo = mid;
                    }
                    double baseTime = (Mean((lo + hi) / 2) - m0) / n;
                    double first = Ceiling((earliest - baseTime) / period), last = Floor((latest - baseTime) / period);
                    if (first <= last)
                    {
                        double tau = baseTime + period * MathCompat.Clamp(Round((preferred - baseTime) / period), first, last);
                        // Retain the anomaly root before adding thousands of whole periods.
                        if (KeplerPropagator.Propagate(epoch, mu, reducedPhase ? baseTime : tau, out var before) != SolverStatus.Success)
                            return SolverStatus.NumericalFailure;
                        if (reducedPhase)
                        {
                            var root = before.R.Normalized();
                            for (int step = 0; step < 3; step++)
                            {
                                if (KeplerPropagator.Propagate(epoch, mu, tau, out before) != SolverStatus.Success)
                                    return SolverStatus.NumericalFailure;
                                if (step == 2)
                                    break;
                                double phase = before.R.Normalized().Cross(root).Dot(h.Normalized());
                                double corrected = tau + phase * before.R.NormSq / h.Norm;
                                if (corrected == tau || corrected < earliest || corrected > latest)
                                    break;
                                tau = corrected;
                            }
                        }
                        double r = before.R.Norm;
                        var radial = before.R / r;
                        double projection = u.Dot(radial);
                        if (r >= minimum && r < body.Soi && Abs(projection + 1 / (1 + r * speed * speed / mu)) < 1e-8)
                        {
                            var tangent = (u - projection * radial).Normalized();
                            var velocity = Flyby.Peri(speed, mu, r) * tangent;
                            if (reducedPhase)
                            {
                                // Match the asymptote at the actual representable UT. Solve the
                                // eccentricity-vector equation for transverse and radial speed.
                                double sine = u.Dot(tangent), w = speed * sine;
                                double vt = .5 * (w + Sqrt(w * w + 4 * mu / r * (1 - projection)));
                                double vr = speed * projection + mu / r * sine / vt;
                                velocity = vt * tangent + vr * radial;
                            }
                            var candidate = new Departure(tau, before, velocity);
                            double cost = candidate.Burn.Norm;
                            trace?.Invoke(candidate);
                            if (cost < best)
                            {
                                best = cost;
                                result = candidate;
                            }
                        }
                    }
                }
                left = right;
                fl = fr;
            }
            return MathCompat.IsFinite(best) ? SolverStatus.Success : SolverStatus.NoSolution;
        }
    }
}

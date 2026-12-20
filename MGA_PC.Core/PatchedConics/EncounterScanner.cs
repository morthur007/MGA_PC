// SPDX-License-Identifier: MPL-2.0
using System;
using static System.Math;
namespace MGA_PC
{
    using System.Threading;
    public static class EncounterScanner
    {
        static double Angle(Vec3d a, Vec3d b, Vec3d n)
        {
            double x = Atan2(n.Dot(a.Cross(b)), a.Dot(b));
            return x < 0 ? x + 2 * PI : x;
        }
        public static bool Central(Leg leg, double mu, double radius)
        {
            var a = leg.Departure;
            var h = a.R.Cross(a.V);
            if (h.Norm == 0)
                return true;
            var e = a.V.Cross(h) / mu - a.R.Normalized();
            if (Min(a.R.Norm, leg.Arrival.R.Norm) <= radius)
                return true;
            if (h.NormSq / (mu * (1 + e.Norm)) > radius)
                return false;
            var n = h.Normalized();
            return Angle(a.R, e, n) <= Angle(a.R, leg.Arrival.R, n);
        }
        // Global speed bound from the osculating periapsis. Uncertain geometry
        // disables skipping. Preserve the original 512 samples near every SOI.
        static double PeakSpeed(StateVector state, double mu, out double low, out double high)
        {
            var h = state.R.Cross(state.V);
            double e = (state.V.Cross(h) / mu - state.R.Normalized()).Norm;
            double l = h.NormSq / mu;
            low = l / (1 + e);
            high = e < 1 ? l / (1 - e) : double.PositiveInfinity;
            return (1 + e) * mu / h.Norm;
        }
        public static string Scan(MgaProblem p, Trajectory route, BodySnapshot[] catalog, CancellationToken token)
        {
            for (int i = 0; i < route.Legs.Length; i++)
                foreach (var leg in route.Legs[i].Segments())
                {

                    if (Central(leg, p.Mu, p.Bodies[0].CentralRadius))
                        return "central";
                    double peak = PeakSpeed(leg.Departure,p.Mu,out var loShip,out var hiShip);
                    foreach (var b in catalog)
                    {
                        double other = PeakSpeed(b.Epoch,b.CentralMu,out var loBody,out var hiBody);
                        double pad = 1 + 1e-8 * Max(leg.Departure.R.Norm, b.Epoch.R.Norm);
                        if (loShip > hiBody + b.Soi + pad || loBody > hiShip + b.Soi + pad)
                            continue;
                        double Gap(double tau)
                        {
                            if (KeplerPropagator.Propagate(leg.Departure, p.Mu, tau - leg.Start, out var state) != SolverStatus.Success)
                                return double.NegativeInfinity;
                            return (state.R - b.At(tau).R).Norm - b.Soi;
                        }
                        // Sample and refine every bracketed local minimum of g(t).
                        double eps = Max(.01, 2e-14 * leg.Departure.R.Norm);
                        double step = (leg.End - leg.Start) / 512;
                        double travel = 1.000001 * (peak + other) * step + pad;
                        double prev = Gap(leg.Start), mid = Gap(leg.Start + step);
                        if (prev < -eps || mid <= 0)
                            return b.Name;
                        for (int j = 2; j <= 512; j++)
                        {
                            token.ThrowIfCancellationRequested();
                            // |dg/dt| <= v_ship,max + v_body,max. Leave a full
                            // neighbor on either side of any possible minimum.
                            if (mid > 3 * travel)
                                j += (int)Min(512-j, Floor(mid/travel)-2);
                            double t = leg.Start + j * step, next = Gap(t);
                            if (next < (j == 512 ? -eps : 0))
                                return b.Name;
                            if (mid <= prev && mid <= next && !(mid > travel))
                            {
                                double lo = t - 2 * step, hi = t;
                                for (int k = 0; k < 35; k++)
                                {
                                    double a = (2 * lo + hi) / 3, c = (lo + 2 * hi) / 3;
                                    if (Gap(a) < Gap(c))
                                        hi = c;
                                    else
                                        lo = a;
                                }
                                if (Gap((lo + hi) / 2) <= 0)
                                    return b.Name;
                            }
                            prev = mid;
                            mid = next;
                        }
                    }
                }
            return null;
        }
    }
}

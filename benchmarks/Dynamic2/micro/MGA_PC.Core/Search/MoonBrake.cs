// SPDX-License-Identifier: MPL-2.0
using System;
using System.Linq;
using System.Threading;
using static System.Math;
namespace MGA_PC.Search
{
    [Serializable]
    public sealed class BrakePlan
    {
        public string Moon, Planet;
        public double AimUT, EntryUT, MoonPeUT, ExitUT, PeUT, Margin, MoonPe, Pe, Ap, Low, Limit;
        public double MoonPeAlt, TargetPeAlt, TargetApAlt, EnergyDrop, AimDv, CaptureDv;
        public double DirectEllipticalCaptureDv, MoonAssistedEllipticalCaptureDv, PostCaptureCircularizationDv, DirectLowCircularDv, MoonAssistedLowCircularDv;
        public double[] EntryR, EntryV, Aim, Burn, ReturnR, ReturnV;
        public double ApoTrimDv, MoonMargin;
        public double Clearance => MoonMargin > 0 ? MoonMargin : Margin;
        public double MatchedSaving => EllipseSaving - ApoTrimDv;
        public double EllipseSaving => DirectEllipticalCaptureDv - MoonAssistedEllipticalCaptureDv;
        public double CircularSaving => DirectLowCircularDv - MoonAssistedLowCircularDv;
        public bool Ballistic => CaptureDv == 0;
        internal BrakePlan Copy() => (BrakePlan)MemberwiseClone();
    }
    public static class MoonBrake
    {
        // The SOI model uses a mean radius. PQS may extend above it.
        public const double MinimumBuffer = PeriapsisSafety.LunarBuffer;
        public static double SafeRadius(double radius, double atmosphere, double terrain, double requested)
        {
            return PeriapsisSafety.ComputeSafePeriapsisRadius(radius,atmosphere,terrain,true,requested);
        }
        public static double SafeRadius(BodySnapshot moon, double requested) =>
            SafeRadius(moon.Radius, moon.Atmosphere, moon.TerrainRadius, requested);

        public static bool SafeInbound(StateVector entry, double mu, double floor, out double pe)
        {
            pe = double.NaN;
            if (!(entry.R.Norm > 0 && mu > 0 && floor > 0)) return false;
            var h = entry.R.Cross(entry.V);
            double ecc = (entry.V.Cross(h) / mu - entry.R.Normalized()).Norm;
            pe = h.NormSq / (mu * (1 + ecc));
            return ecc > 1 && entry.R.Dot(entry.V) < 0 && MathCompat.IsFinite(pe) && pe > floor;
        }
        static StateVector Go(StateVector s, double mu, double t)
        {
            if (KeplerPropagator.Propagate(s, mu, t, out var r) != SolverStatus.Success)
                throw new ArithmeticException("Propagação lunar");
            return r;
        }
        static double Speed(double mu, double pe, double ap) => Sqrt(2 * mu * (1 / pe - 1 / (pe + ap)));
        public static Vec3d Capture(StateVector at, double mu, double ap) => Speed(mu, at.R.Norm, ap) * at.R.Cross(at.V).Cross(at.R).Normalized() - at.V;
        public static Vec3d Retarget(StateVector from, double ut, BodySnapshot m, BrakePlan p)
        {
            var target = m.At(p.EntryUT - m.ReferenceUT).R + EjectionPlan.Read(p.EntryR);
            if (LambertIzzo.Single(from.R, target, m.CentralMu, p.EntryUT - ut, out var arc, from.R.Cross(target).Z < 0) != SolverStatus.Success)
                throw new ArithmeticException("Mira lunar indisponível");
            return arc.V0 - from.V;
        }
        // Retarget only fixes the entry point and time, so a drifted arrival changes
        // the periapsis. Trim the impulse (minimum norm) until the pass is at goalPe.
        public static bool TryRetargetPe(StateVector from, double ut, BodySnapshot m, BrakePlan p,
            double floor, double goalPe, out Vec3d burn, out double pe, out int iterations)
        {
            const double h = 1e-3, tolerance = 1;
            burn = Retarget(from, ut, m, p);
            iterations = 0;
            double duration = p.MoonPeUT - ut;
            double Pe(Vec3d dv) =>
                LunarPolicy.Find(m, new StateVector(from.R, from.V + dv), ut, duration)?.PeR ?? double.NaN;
            pe = Pe(burn);
            for (; iterations < 20 && MathCompat.IsFinite(pe) && Abs(pe - goalPe) > tolerance; iterations++)
            {
                var g = new Vec3d(
                    (Pe(burn + new Vec3d(h, 0, 0)) - Pe(burn - new Vec3d(h, 0, 0))) / (2 * h),
                    (Pe(burn + new Vec3d(0, h, 0)) - Pe(burn - new Vec3d(0, h, 0))) / (2 * h),
                    (Pe(burn + new Vec3d(0, 0, h)) - Pe(burn - new Vec3d(0, 0, h))) / (2 * h));
                if (!(g.NormSq > 0 && MathCompat.IsFinite(g.NormSq)))
                    break;
                var step = (goalPe - pe) / g.NormSq * g;
                double scale = 1, trial = double.NaN;
                for (; scale > 1e-3; scale *= .5)
                {
                    trial = Pe(burn + scale * step);
                    if (Abs(trial - goalPe) < Abs(pe - goalPe))
                        break;
                }
                if (!(Abs(trial - goalPe) < Abs(pe - goalPe)))
                    break;
                burn += scale * step;
                pe = trial;
            }
            return pe > floor && Abs(pe - goalPe) <= tolerance;
        }
        // Time to the next periapsis on the inbound branch.
        static double UntilPe(StateVector s, double mu, double pe)
        {
            double a = 1 / (2 / s.R.Norm - s.V.NormSq / mu);
            if (a < 0)
                return SoiCrossing.Transit(mu, pe, s.R.Norm, Sqrt(-mu / a));
            double e = 1 - pe / a;
            double E = Acos(MathCompat.Unit((1 - s.R.Norm / a) / e));
            return (E - e * Sin(E)) * Sqrt(a * a * a / mu);
        }
        public static BrakePlan Solve(FlightPlan plan, BodySnapshot target, BodySnapshot[] children, double margin,
            CancellationToken ct = default, string only = null, Action<BrakePlan> report = null, double? satelliteMargin = null, bool autoMargin = false)
        {Audit.Inc(3);
            if (plan.encounters.Length + 1 > 6 || margin < 0 || plan.boundaries.Length == 0 || plan.encounters.Last().body != target.Name ||
                plan.secondaryMoonEncounters?.Any(h => h.Index < plan.encounters.Length) == true)
                return null;
            var edge = plan.boundaries.Last();
            var start = new StateVector(EjectionPlan.Read(edge.localR), EjectionPlan.Read(edge.localV));
            double low = plan.encounters.Last().pe, limit = plan.captureApo > 0 ? plan.captureApo : .9 * target.Soi;
            double mu = target.Mu, span = plan.departure.epochs.Last() - edge.ut;
            if (!(span > 0 && limit > low && limit < target.Soi && low >= target.Safe))
                return null;
            double aimTime = edge.ut + Min(120, span * .01);
            var aim = Go(start, mu, aimTime - edge.ut);
            foreach (var child in children)
                if (LunarPolicy.Find(child, start, edge.ut, aimTime - edge.ut, token: ct) != null)
                    return null;
            double prior = start.V.NormSq - 2 * mu / start.R.Norm;
            BrakePlan best = null;
            foreach (var moon in children)
            {
                ct.ThrowIfCancellationRequested();
                double clearance = autoMargin ? Arrival.Margin(moon) : (satelliteMargin ?? margin);
                if (!(clearance >= 0))
                    throw new ArgumentOutOfRangeException(nameof(satelliteMargin));
                double minPe = SafeRadius(moon, clearance);
                if ((only != null && moon.Name != only) || !LunarPolicy.Massive(moon) || !(minPe < moon.Soi))
                    continue;
                clearance = minPe - moon.Safe;
                double scale = moon.Axis / Sqrt(2 * mu / moon.Axis + Max(0, prior));
                double center = plan.departure.epochs.Last() - .78 * scale;
                BrakePlan local = null;
                double incumbent = double.PositiveInfinity;
                double bestT = 0, bestQ = 0, bestAngle = 0;
                // The angular sweep shares its center ephemeris and first Lambert arc.
                double cachedTime = double.NaN;
                StateVector cachedMoon = default;
                LambertArc cachedArc = default;
                void Try(double t, double q, double angle)
                {
                    ct.ThrowIfCancellationRequested();
                    if (t <= aimTime || q <= 1 || q * minPe >= moon.Soi || Abs(angle) >= PI / 2)
                        return;
                    try
                    {
                        var body = cachedTime == t ? cachedMoon : moon.At(t - moon.ReferenceUT);
                        Vec3d r = default, v = default;
                        LambertArc arc = default;
                        // Target the finite-SOI impact parameter using the incoming relative velocity.
                        for (int i = 0; i < 6; i++)
                        {
                            var end = body.R + r;
                            if (i == 0 && cachedTime == t) arc = cachedArc;
                            else if (LambertIzzo.Single(aim.R, end, mu, t - aimTime, out arc, aim.R.Cross(end).Z < 0) != SolverStatus.Success)
                                return;
                            if (i == 0) { cachedTime=t; cachedMoon=body; cachedArc=arc; }
                            v = arc.V1 - body.V;
                            if (i == 5)
                                break;
                            var u = v.Normalized();
                            var front = (body.V - u.Dot(body.V) * u).Normalized();
                            double rp = q * minPe, b = rp * Sqrt(1 + 2 * moon.Mu * (1 / rp - 1 / moon.Soi) / v.NormSq);
                            if (!(b < moon.Soi))
                                return;
                            r = b * (Cos(angle) * front + Sin(angle) * u.Cross(front)) - Sqrt(moon.Soi * moon.Soi - b * b) * u;
                        }
                        if (aim.R.Dot(arc.V0) >= 0)
                            return;
                        double aimDv = (arc.V0 - aim.V).Norm;
                        if ((plan.captureApo > 0 && aimDv >= incumbent) || aimDv < 1e-6 || r.Dot(v) >= 0 || arc.V1.Dot(body.R + r) >= 0)
                            return;
                        var localIn = new StateVector(r, v);
                        if (!SafeInbound(localIn, moon.Mu, minPe, out double mp))
                            return;
                        double half = SoiCrossing.Transit(moon.Mu, mp, moon.Soi, Sqrt(v.NormSq - 2 * moon.Mu / moon.Soi));
                        if (!(half > 0 && MathCompat.IsFinite(half)))
                            return;
                        if (Go(localIn, moon.Mu, half).R.Dot(moon.At(t + half - moon.ReferenceUT).V) <= 0)
                            return;
                        var leave = Go(localIn, moon.Mu, 2 * half);
                        double exit = t + 2 * half;
                        var moonOut = moon.At(exit - moon.ReferenceUT);
                        var back = new StateVector(leave.R + moonOut.R, leave.V + moonOut.V);
                        if (back.R.Dot(back.V) >= 0)
                            return;
                        double energy = back.V.NormSq - 2 * mu / back.R.Norm;
                        double drop = (arc.V1.NormSq - 2 * mu / (body.R + r).Norm - energy) / 2;
                        if (!(drop > 0 && energy < prior))
                            return;
                        var j = back.R.Cross(back.V);
                        double ecc = (back.V.Cross(j) / mu - back.R.Normalized()).Norm;
                        double pe = j.NormSq / mu / (1 + ecc);
                        if (!(pe >= Max(low, PeriapsisSafety.ComputeSafePeriapsisRadius(target,false,margin)) && pe < limit))
                            return;
                        double ap = ecc < 1 ? pe * (1 + ecc) / (1 - ecc) : double.PositiveInfinity;
                        bool free = ap <= limit;
                        if (!free)
                            ap = limit;
                        double burn = free ? 0 : Sqrt(energy + 2 * mu / pe) - Speed(mu, pe, ap);
                        double cost = aimDv + burn;
                        double trim = Abs(pe * Speed(mu, pe, ap) - low * Speed(mu, low, ap)) / ap;
                        // Compare both paths at identical Pe and Ap, charging the apoapsis
                        // trim even when the actual flight stops at the first bound ellipse.
                        double directSpeed = Sqrt(prior + 2 * mu / low), circ = Sqrt(mu / low);
                        double post = trim + Speed(mu, low, ap) - circ;
                        if (plan.arrivalMu > 0)
                            post = Arrival.ViaPe(mu, pe, ap, low);
                        double score = cost + (plan.parkingRadius > 0 ? Arrival.ViaPe(mu, pe, ap, plan.parkingRadius) :
                            plan.captureApo > 0 ? 0 : post);
                        if (!(burn >= 0 && score < incumbent))
                            return;
                        double dt = UntilPe(back, mu, pe);
                        if (!(dt > 0 && MathCompat.IsFinite(dt)))
                            return;
                        if (back.R.Norm > target.Soi || body.R.Norm + moon.Soi >= target.Soi)
                            return;
                        var outbound = new StateVector(aim.R, arc.V0);
                        foreach (var other in children)
                        {
                            var first = LunarPolicy.Find(other, outbound, aimTime, t - aimTime + .01, token: ct);
                            if (other == moon ? (first == null || Abs(first.UT - t) > .05 ||
                                !(first.PeR > minPe && Abs(first.PeR - mp) < 5)) : first != null)
                                return;
                            double skip = other == moon ? Min(.1, dt * .01) : 0;
                            if (LunarPolicy.Find(other, Go(back, mu, skip), exit + skip, dt - skip, token: ct) != null)
                                return;
                        }
                        var atPe = Go(back, mu, dt);
                        if (Abs(atPe.R.Norm - pe) > .1)
                            return;
                        // The half-orbit to parking may cross the braking moon again.
                        if (plan.arrivalMu > 0 && (plan.parkingRadius > 0 || plan.captureApo <= 0))
                        {
                            double park = plan.parkingRadius > 0 ? plan.parkingRadius : low;
                            if (Abs(park-pe) > .001)
                            {
                                var transfer = new StateVector(atPe.R, atPe.V + Capture(atPe,mu,park));
                                foreach (var other in children)
                                    if (LunarPolicy.Find(other,transfer,exit+dt,Arrival.HalfPeriod(mu,pe,park),token:ct) != null)
                                        return;
                            }
                        }
                        local = new BrakePlan
                        {
                            Moon = moon.Name,
                            Planet = target.Name,
                            AimUT = aimTime,
                            EntryUT = t,
                            MoonPeUT = t + half,
                            ExitUT = exit,
                            PeUT = exit + dt,
                            Margin = margin,
                            MoonMargin = clearance,
                            MoonPe = mp,
                            Pe = pe,
                            Ap = ap,
                            Low = low,
                            Limit = limit,
                            MoonPeAlt = mp - moon.Radius,
                            TargetPeAlt = pe - target.Radius,
                            TargetApAlt = ap - target.Radius,
                            ApoTrimDv = trim,
                            EnergyDrop = drop,
                            AimDv = aimDv,
                            CaptureDv = burn,
                            DirectEllipticalCaptureDv = directSpeed - Speed(mu, low, ap),
                            MoonAssistedEllipticalCaptureDv = cost,
                            PostCaptureCircularizationDv = post,
                            DirectLowCircularDv = directSpeed - circ,
                            MoonAssistedLowCircularDv = cost + post,
                            EntryR = FlightPlan.V(r),
                            EntryV = FlightPlan.V(v),
                            Aim = FlightPlan.V(arc.V0 - aim.V),
                            Burn = FlightPlan.V(free ? default : Capture(atPe, mu, ap)),
                            ReturnR = FlightPlan.V(back.R),
                            ReturnV = FlightPlan.V(back.V)
                        };
                        incumbent = score;
                        bestT = t;
                        bestQ = q;
                        bestAngle = angle;
                    }
                    catch (ArithmeticException) { }
                }
                for (int k = -60; k <= 60; k++)
                    for (int a = -2; a <= 2; a++)
                        Try(center + k * scale / 16, 1.015, a * .55);
                if (local == null)
                    continue;
                double step = scale / 16, turn = .35, rad = .25;
                for (int pass = 0; pass < 25; pass++)
                {
                    var t = bestT;
                    var q = bestQ;
                    var a = bestAngle;
                    Try(t - step, q, a);
                    Try(t + step, q, a);
                    Try(t, q, a - turn);
                    Try(t, q, a + turn);
                    Try(t, q + rad, a);
                    Try(t, Max(1.0002, q - rad), a);
                    if (t == bestT && q == bestQ && a == bestAngle)
                    {
                        step *= .5;
                        turn *= .5;
                        rad *= .5;
                    }
                }
                report?.Invoke(local);
                if (best == null || (plan.captureApo > 0 ? local.MoonAssistedEllipticalCaptureDv + plan.ParkingCost(local) < best.MoonAssistedEllipticalCaptureDv + plan.ParkingCost(best) : local.MatchedSaving > best.MatchedSaving))
                    best = local;
            }
            return best;
        }
    }
}

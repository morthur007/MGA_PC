// SPDX-License-Identifier: MPL-2.0
using System;
using System.Linq;
using System.Threading;
using MGA_PC.Search;
using static System.Math;

namespace MGA_PC
{
    internal static class ResonantReturn
    {
        // One spacecraft revolution in one or two planetary periods.
        internal static bool Cone(MgaProblem p, StateVector a, Vec3d vin, double phase, out LambertArc arc)
        {
            arc = default;
            var body = p.Bodies[p.PairIndex];
            double axis = body.Axis * Pow((double)p.Years, 2d / 3);
            double speed2 = p.Mu * (2 / a.R.Norm - 1 / axis);
            double c = (speed2 - a.V.NormSq - vin.NormSq) / (2 * a.V.Norm * vin.Norm);
            if (!(Abs(c) < 1))
                return false;
            var h = a.V.Normalized();
            var normal = h.Cross(vin);
            if (normal.Norm < 1e-10)
                return false;
            var y = normal.Normalized();
            var x = y.Cross(h);
            double angle = phase - .001 - PI;
            var velocity = a.V + vin.Norm * (c * h + Sqrt(1 - c * c) * (Cos(angle) * x + Sin(angle) * y));
            arc = new LambertArc(velocity, velocity, 0, 1);
            return true;
        }

        static Vec3d Read(double[] v, int i) => new Vec3d(v[i], v[i + 1], v[i + 2]);
        static void Put(double[] v, int i, Vec3d a)
        {
            v[i] = a.X;
            v[i + 1] = a.Y;
            v[i + 2] = a.Z;
        }

        // Pivoted elimination for the finite-difference shooting system.
        static bool Solve(double[,] a, double[] b)
        {
            int n = b.Length;
            for (int i = 0; i < n; i++)
            {
                int k = i;
                for (int j = i + 1; j < n; j++)
                    if (Abs(a[j, i]) > Abs(a[k, i]))
                        k = j;
                if (!(Abs(a[k, i]) > 1e-13))
                    return false;
                for (int j = i; j < n; j++)
                    (a[i, j], a[k, j]) = (a[k, j], a[i, j]);
                (b[i], b[k]) = (b[k], b[i]);
                for (int j = i + 1; j < n; j++)
                {
                    double f = a[j, i] / a[i, i];
                    for (int l = i; l < n; l++)
                        a[j, l] -= f * a[i, l];
                    b[j] -= f * b[i];
                }
            }
            for (int i = n - 1; i >= 0; i--)
            {
                for (int j = i + 1; j < n; j++)
                    b[i] -= a[i, j] * b[j];
                b[i] /= a[i, i];
            }
            return true;
        }

        internal static Trajectory Close(MgaProblem p, double[] x, BodySnapshot[] catalog, CancellationToken token, double[] initial = null, Action<double[,]> diagnose=null)
            => Shoot(p,x,catalog,token,initial,null,diagnose);

        internal static Trajectory Split(MgaProblem p,double[] x,BodySnapshot[] catalog,CancellationToken token,
            double[] initial, ReturnArc arc) => Shoot(p,x,catalog,token,initial,arc ?? throw new ArgumentNullException(nameof(arc)));

        static Trajectory Shoot(MgaProblem p,double[] x,BodySnapshot[] catalog,CancellationToken token,
            double[] initial,ReturnArc split,Action<double[,]> diagnose=null)
        {
            int n = p.Bodies.Length, k = p.PairIndex, d = 6 * (n - 1);
            var vin = new Vec3d[n];
            var vout = new Vec3d[n];
            var entry = new StateVector[n];
            var exit = new StateVector[n];
            var vessel = p.Vessel;
            const double windowSeconds = 3000;
            bool reducedPhase = true;
            var tr = new Trajectory(n);
            Trajectory Fail(SolverStatus status, string reason)
            {
                tr.Status = status;
                tr.Hazard = reason;
                return tr;
            }
            if (initial == null && !p.Evaluate(x, vin, vout, token).Valid)
                return Fail(SolverStatus.InvalidInput, "seed");
            double span = p.Years * Arrival.Period(p.Bodies[k]);
            // One speed-continuity constraint per flyby. Hold the first encounter
            // epoch fixed and solve the remaining flight times, starting after the pair.
            bool powered = split != null;
            int size = d + n - 1 - (powered ? 2 : 0);
            if (powered && (initial == null || x.Length != n || p.Lower.Length != n || !(Abs(split.Delay) <= span/2)))
                return Fail(SolverStatus.InvalidInput,"split");
            int Offset(int i) => d + (powered ? 0 : 2) + (i - (k + 2) + n - 2) % (n - 2);
            if (initial != null && (initial.Length != size || initial.Any(v => !MathCompat.IsFinite(v))))
                return Fail(SolverStatus.InvalidInput, "solution");
            var z = initial == null ? new double[size] : (double[])initial.Clone();
            for (int i = 0; initial == null && i < n - 1; i++)
            {
                Put(z, 6 * i, vout[i]);
                Put(z, 6 * i + 3, vin[i + 1]);
            }
            // Use a short signed propagation interval as an independent variable.
            // Its equality to flight time minus m periods is a separate constraint.
            Trajectory Residual(double[] q, double[] errors)
            {
                token.ThrowIfCancellationRequested();
                for (int i = 0; i < n - 1; i++)
                {
                    vout[i] = Read(q, 6 * i);
                    vin[i + 1] = Read(q, 6 * i + 3);
                }
                for (int i = 0; i < n; i++)
                    tr.Tau[i] = (i > 0 ? tr.Tau[i - 1] : 0) + (i == k + 1 ? span + (powered ? split.Delay : q[d] * 100) : x[i])
                        + (i >= 2 && i != k + 1 ? q[Offset(i)] * 1000 : 0);
                tr.Status = SolverStatus.Success;
                tr.DeltaV = 0;
                double geometry = 0;
                for (int i = 0; i < n; i++)
                {
                    var b = p.Bodies[i];
                    double u = vin[i].Norm, v = vout[i].Norm, r = p.MinRadius(i);
                    Vec3d radial, tangent;
                    if (i == 0 && vessel.HasValue)
                    {
                        double earliest = Max(Max(p.Lower[0], x[0] - windowSeconds), Max(tr.Tau[n - 1] - p.Budget, tr.Tau[1] - p.Upper[1]));
                        double latest = Min(Min(p.Upper[0], x[0] + windowSeconds), tr.Tau[1] - p.Lower[1]);
                        var status = DepartureSync.Solve(vessel.Value, b, vout[0], r, x[0], earliest, latest, out var departure, token, reducedPhase: reducedPhase);
                        if (status != SolverStatus.Success)
                            return Fail(status, "ejection window");
                        tr.SynchronizedDeparture = departure;
                        tr.Tau[0] = departure.Tau;
                        tr.Ejection = departure.After;
                        tr.Burns[0] = departure.Burn;
                        radial = departure.After.R.Normalized();
                        tangent = radial.Cross(departure.After.V).Normalized().Cross(radial);
                        r = departure.After.R.Norm;
                    }
                    else if (i == 0 || i == n - 1)
                    {
                        bool last = i > 0;
                        var status = EjectionSolver.Basis(last ? vin[i] : vout[i], b.Epoch.R.Cross(b.Epoch.V), b.Mu, r, last, out radial, out tangent);
                        if (status != SolverStatus.Success)
                            return Fail(status, b.Name);
                        if (!last)
                            tr.Ejection = new StateVector(r * radial, Flyby.Peri(v, b.Mu, r) * tangent);
                        tr.Burns[i] = (last ? -1 : 1) * p.Burn(i, last ? u : v) * tangent;
                        if (last)
                            tr.ArrivalSavings = p.CircularArrival(u) - p.Burn(i, u);
                    }
                    else
                    {
                        if (!(u > 0 && v > 0))
                            return Fail(SolverStatus.DegenerateGeometry, b.Name);
                        r = Flyby.Radius(vin[i], vout[i], b.Mu, p.MinRadius(i), b.Soi, out var miss);
                        geometry = Max(geometry, miss);
                        var a = vin[i] / u;
                        var normal = a.Cross(vout[i] / v);
                        if (normal.Norm < 1e-12)
                            return Fail(SolverStatus.DegenerateGeometry, b.Name);
                        var w = normal.Normalized().Cross(a);
                        double angle = Flyby.Half(u, b.Mu, r);
                        radial = Sin(angle) * a - Cos(angle) * w;
                        tangent = Cos(angle) * a + Sin(angle) * w;
                        var before = Flyby.Peri(u, b.Mu, r) * tangent;
                        var after = Flyby.Peri(v, b.Mu, r) * tangent;
                        tr.Burns[i] = after - before;
                    }
                    tr.Periapsis[i] = r;
                    tr.DeltaV += tr.Burns[i].Norm;
                    for (int side = 0; side < 2; side++)
                    {
                        bool inbound = side == 0;
                        if (inbound ? i == 0 : i == n - 1)
                            continue;
                        var status = SoiCrossing.Create(b, r, inbound ? u : v, radial, tangent, inbound, out var crossing);
                        if (status != SolverStatus.Success || crossing.Inbound != inbound)
                            return Fail(SolverStatus.NoSolution, b.Name);
                        double time = tr.Tau[i] + crossing.Dt;

                        var peri = new StateVector(r * radial, Flyby.Peri(inbound ? u : v, b.Mu, r) * tangent);
                        if (KeplerPropagator.Propagate(peri, b.Mu, crossing.Dt, out var propagated) != SolverStatus.Success)
                            return Fail(SolverStatus.NumericalFailure, "boundary replay");
                        var local = crossing.Relative;
                        if (reducedPhase && i == 0 && vessel.HasValue)
                        {
                            // The rounded burn epoch can lie just off periapsis.
                            for (int pass = 0; pass < 3; pass++)
                            {
                                if (KeplerPropagator.Propagate(tr.Ejection, b.Mu, time - tr.Tau[0], out propagated) != SolverStatus.Success)
                                    return Fail(SolverStatus.NumericalFailure, "fine escape");
                                double rate = propagated.R.Normalized().Dot(propagated.V);
                                if (!(rate > 0))
                                    return Fail(SolverStatus.NoSolution, "outbound");
                                if (pass < 2)
                                    time += (b.Soi - propagated.R.Norm) / rate;
                            }
                            if (Abs(propagated.R.Norm - b.Soi) > .01)
                                return Fail(SolverStatus.NonConvergence, "escape radius");
                            local = propagated;
                        }
                        var planet = b.At(time);
                        (inbound ? tr.LocalEntry : tr.LocalExit)[i] = propagated;
                        (inbound ? tr.InTime : tr.OutTime)[i] = time;
                        (inbound ? entry : exit)[i] = new StateVector(planet.R + local.R, planet.V + local.V);
                    }
                }
                for (int i = 0; i < n - 1; i++)
                {
                    double start = tr.OutTime[i], end = tr.InTime[i + 1], dt = end - start;
                    if (dt <= 0)
                        return Fail(SolverStatus.NoSolution, "chronology");
                    Impulse impulse = default;
                    var a = exit[i];
                    var b = entry[i + 1];
                    if (i == k && powered)
                    {
                        if (!split.Match(p, tr.Tau[i], vin[i], vout[i], a, b, dt,
                            out impulse, out var angular, out var terminal))
                            return Fail(SolverStatus.NoSolution, "split branch");
                        errors[6*i] = angular.X;
                        errors[6*i+1] = angular.Y;
                        Put(errors,6*i+2,terminal);
                        for(int j=1;j<n-1;j++) errors[d-2+j]=vin[j].Norm-vout[j].Norm;
                    }
                    else if (i == k)
                    {
                        double axis = 1 / (2 / a.R.Norm - a.V.NormSq / p.Mu);
                        if (!(axis > 0))
                            return Fail(SolverStatus.NoSolution, "unbound");
                        double t = q[d + 1] * 100;
                        if (KeplerPropagator.Propagate(a, p.Mu, t, out var check) != SolverStatus.Success)
                            return Fail(SolverStatus.NoSolution, "coast");
                        Put(errors, 6 * i, (check.R - b.R) / 10000);
                        Put(errors, 6 * i + 3, check.V - b.V);
                        errors[d] = (dt - t - 2 * PI * Sqrt(axis * axis * axis / p.Mu)) / 1000;
                        errors[d + 1] = vin[i].Norm - vout[i].Norm;
                        errors[d + 2] = vin[i + 1].Norm - vout[i + 1].Norm;
                        int extra = d + 3;
                        for (int j = 1; j < n - 1; j++)
                            if (j != k && j != k + 1)
                                errors[extra++] = vin[j].Norm - vout[j].Norm;
                    }
                    else
                    {
                        if (p.Transfer(i, x, a.R, b.R, dt, out var arc, out impulse) != SolverStatus.Success)
                            return Fail(SolverStatus.NoSolution, "Lambert");
                        int row=6*i-(powered && i>k ? 1 : 0);
                        Put(errors, row, arc.V0 - a.V);
                        Put(errors, row + 3, arc.V1 - b.V);
                        a = new StateVector(a.R, arc.V0);
                        b = new StateVector(b.R, arc.V1);
                    }
                    tr.DeltaV += impulse.Burn.Norm;
                    tr.Legs[i] = new Leg { Dsm = impulse, Start = start, End = end, Departure = a, Arrival = b };
                }
                tr.Hazard = geometry > 1e-10 ? "turn" : null;
                return tr;
            }
            double Norm(double[] errors) => errors.Max(a => Abs(a));
            var f = new double[size];
            for (int step = 0; step < 24; step++)
            {
                token.ThrowIfCancellationRequested();
                if (Residual(z, f).Status != SolverStatus.Success)
                    return tr;
                tr.Iterations = step;
                tr.Residual = Norm(f);
                if (step == 0)
                    tr.InitialResidual = tr.Residual;
                if (tr.Residual < 1e-8)
                {
                    var observe=powered ? split.Diagnose : diagnose;
                    if (observe!=null)
                    {
                        var matrix=new double[size,size];
                        var plus=new double[size];
                        var minus=new double[size];
                        for(int j=0;j<size;j++){
                            double old=z[j], dh=1e-4;
                            z[j]=old+dh;
                            if(Residual(z,plus).Status!=SolverStatus.Success)return tr;
                            z[j]=old-dh;
                            if(Residual(z,minus).Status!=SolverStatus.Success)return tr;
                            z[j]=old;
                            for(int r=0;r<size;r++)matrix[r,j]=(plus[r]-minus[r])/(2*dh);
                        }
                        observe(matrix);
                        if(Residual(z,f).Status!=SolverStatus.Success)return tr;
                    }
                    for (int i = 1; i < n; i++)
                    {
                        double legTime = tr.Tau[i] - tr.Tau[i - 1];
                        if (i != k + 1 && (legTime < p.Lower[i] || legTime > p.Upper[i]))
                            return Fail(SolverStatus.NoSolution, "bounds");
                    }
                    if (tr.Hazard != null || tr.Tau[n - 1] - tr.Tau[0] > p.Budget)
                        return Fail(SolverStatus.NoSolution, tr.Hazard ?? "budget");
                    var repeated = tr.Legs[k].Departure;
                    var h = repeated.R.Cross(repeated.V);
                    double e = (repeated.V.Cross(h) / p.Mu - repeated.R.Normalized()).Norm;
                    if (!powered && h.NormSq / (p.Mu * (1 + e)) <= p.Bodies[0].CentralRadius)
                        return Fail(SolverStatus.NoSolution, "star");
                    // Replay the actual pre-burn parking state and both local halves.
                    for (int j = 0; j < n; j++)
                    {
                        var body = p.Bodies[j];
                        if (j > 0 && j < n - 1)
                        {
                            if (tr.Burns[j].Norm > 1e-6 || tr.Periapsis[j] < p.MinRadius(j) ||
                               KeplerPropagator.Propagate(tr.LocalEntry[j], body.Mu, tr.OutTime[j] - tr.InTime[j], out var local) != SolverStatus.Success ||
                               (local.R - tr.LocalExit[j].R).Norm > 1 || (local.V - tr.LocalExit[j].V).Norm > 1e-5)
                                return Fail(SolverStatus.NoSolution, "local");
                        }
                        for (int side = 0; side < 2; side++)
                        {
                            bool inbound = side == 0;
                            if (inbound ? j == 0 : j == n - 1)
                                continue;
                            var leg = inbound ? tr.Legs[j - 1] : tr.Legs[j];
                            var state = inbound ? leg.Arrival : leg.Departure;
                            var planet = body.At(inbound ? leg.End : leg.Start);
                            var localState = inbound ? tr.LocalEntry[j] : tr.LocalExit[j];
                            if (Abs(localState.R.Norm - body.Soi) > .1 || (localState.R.Dot(localState.V) < 0) != inbound ||
                               (state.R - planet.R - localState.R).Norm > 1 || (state.V - planet.V - localState.V).Norm > 1e-5)
                                return Fail(SolverStatus.NoSolution, "boundary");
                        }
                    }
                    bool Replay(Leg leg)
                    {
                        return KeplerPropagator.Propagate(leg.Departure, p.Mu, leg.End - leg.Start, out var actual) == SolverStatus.Success &&
                            (leg.PositionResidual = (actual.R - leg.Arrival.R).Norm) <= 1 && (actual.V - leg.Arrival.V).Norm <= 1e-5;
                    }
                    foreach (var leg in tr.Legs)
                    {
                        if (leg.Dsm.Offset == 0)
                        {
                            if (!Replay(leg)) return Fail(SolverStatus.NoSolution, "replay");
                            continue;
                        }
                        foreach (var segment in leg.Segments())
                        {
                            if (!Replay(segment)) return Fail(SolverStatus.NoSolution, "DSM replay");
                            leg.PositionResidual = Max(leg.PositionResidual, segment.PositionResidual);
                        }
                    }
                    // The two finite SOI endpoints resolve the point-model singularity.
                    // Record the Lambert branch for replay, never infer it from the ratio.
                    var arc = tr.Legs[k];
                    int branch;
                    if(powered)
                    {
                        if(!split.Check(arc,p.Mu)) return Fail(SolverStatus.NoSolution,"winding");
                        branch=split.Parent;
                        tr.Split=split;
                    }
                    else
                    {
                        var solutions = LambertIzzo.Solve(arc.Departure.R, arc.Arrival.R, p.Mu, arc.End - arc.Start,
                            arc.Departure.R.Cross(arc.Departure.V).Z < 0, 1);
                        branch = solutions.Solutions.FindIndex(s => (s.V0 - arc.Departure.V).Norm < 1e-5 &&
                            (s.V1 - arc.Arrival.V).Norm < 1e-5);
                        if (branch < 0 || Abs(z[d + 1] * 100) > span / 2 || Abs(z[d] * 100) > span / 2)
                            return Fail(SolverStatus.NoSolution, "branch");
                    }
                    tr.Pair = k;
                    tr.Years = p.Years;
                    tr.Branch = branch;
                    tr.Solution = z;
                    var hazard = EncounterScanner.Scan(p, tr, catalog ?? p.Bodies, token);
                    if (hazard != null)
                        return Fail(SolverStatus.NoSolution, hazard);
                    return tr;
                }
                var jac = new double[size, size];
                var test = new double[size];
                for (int j = 0; j < size; j++)
                {
                    double old = z[j], h = 1e-4;
                    z[j] = old + h;
                    if (Residual(z, test).Status != SolverStatus.Success)
                        return tr;
                    for (int i = 0; i < size; i++)
                        jac[i, j] = (test[i] - f[i]) / h;
                    z[j] = old;
                }
                if (!Solve(jac, f))
                    return Fail(SolverStatus.NonConvergence, "rank");
                double scale = 1;
                for (; scale >= 1d / 128; scale *= .5)
                {
                    var next = new double[size];
                    for (int i = 0; i < size; i++)
                        next[i] = z[i] - scale * f[i];
                    if (Residual(next, test).Status == SolverStatus.Success && Norm(test) < tr.Residual)
                    {
                        z = next;
                        break;
                    }
                }
                if (scale < 1d / 128)
                    return Fail(SolverStatus.NonConvergence, "step");
            }
            return Fail(SolverStatus.NonConvergence, "limit");
        }
    }
}

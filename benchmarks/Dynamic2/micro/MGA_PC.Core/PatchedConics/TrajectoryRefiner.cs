// SPDX-License-Identifier: MPL-2.0
using System;
using static System.Math;
namespace MGA_PC
{
    using System.Threading;
    public static class TrajectoryRefiner
    {
        public static Trajectory Refine(MgaProblem p, double[] x, double damping = .86, int limit = 32, double tolerance = .01, BodySnapshot[] catalog = null, CancellationToken token = default, StateVector? vessel = null, double windowSeconds = double.PositiveInfinity, bool polish = true, bool reducedPhase = false)
        {
            // Retry looser targets from a clean seed if roundoff or geometry stalls.
            if (polish && limit == 32 && tolerance == .01)
            {
                var fine = Refine(p, x, damping, 64, 1e-9, catalog, token, vessel, windowSeconds, false);
                if (fine.Status == SolverStatus.Success || fine.Status == SolverStatus.InvalidInput)
                    return fine;
                if ((vessel ?? p.Vessel).HasValue && fine.Status == SolverStatus.NonConvergence)
                {
                    var precise = Refine(p, x, damping, 64, 1e-9, catalog, token, vessel, windowSeconds, false, true);
                    if (precise.Status == SolverStatus.Success)
                        return precise;
                }
                var relaxed = Refine(p, x, damping, 64, 1e-5, catalog, token, vessel, windowSeconds, false);
                if (relaxed.Status == SolverStatus.Success)
                    return relaxed;
            }
            vessel = vessel ?? p.Vessel;
            int n = p.Bodies.Length;
            var tr = new Trajectory(n);
            Trajectory Fail(SolverStatus status, string reason)
            {
                tr.Status = status;
                tr.Hazard = reason;
                return tr;
            }
            var vin = new Vec3d[n];
            var vout = new Vec3d[n];
            var entry = new StateVector[n];
            var exit = new StateVector[n];
            if (!(damping > 0 && damping <= 1 && limit >= 4 && limit <= 64 && tolerance > 0) || !p.Evaluate(x, vin, vout, token).Valid)
                return Fail(SolverStatus.InvalidInput, "seed");
            for (int i = 0; i < n; i++)
                tr.Tau[i] = x[i] + (i == 0 ? 0 : tr.Tau[i - 1]);
            Anderson accelerator = null;
            double prior = double.PositiveInfinity;
            for (int iteration = 1; iteration <= limit; iteration++)
            {
                token.ThrowIfCancellationRequested();
                tr.Iterations = iteration;
                tr.Residual = tr.DeltaV = 0;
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
                            for (int k = 0; k < 3; k++)
                            {
                                if (KeplerPropagator.Propagate(tr.Ejection, b.Mu, time - tr.Tau[0], out propagated) != SolverStatus.Success)
                                    return Fail(SolverStatus.NumericalFailure, "fine escape");
                                double rate = propagated.R.Normalized().Dot(propagated.V);
                                if (!(rate > 0))
                                    return Fail(SolverStatus.NoSolution, "outbound");
                                if (k < 2)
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
                    double start = tr.OutTime[i], end = tr.InTime[i + 1];
                    var a = exit[i];
                    var b = entry[i + 1];
                    var status = p.Transfer(i, x, a.R, b.R, end - start, out var arc, out var impulse);
                    if (status != SolverStatus.Success)
                        return Fail(status, "Lambert SOI");
                    var da = arc.V0 - a.V;
                    var db = arc.V1 - b.V;
                    tr.DeltaV += impulse.Burn.Norm;
                    tr.Legs[i] = new Leg { Dsm = impulse, Start = start, End = end, Departure = new StateVector(a.R, arc.V0), Arrival = new StateVector(b.R, arc.V1), ExitResidual = da.Norm, EntryResidual = db.Norm };
                    tr.Residual = Max(tr.Residual, Max(da.Norm, db.Norm));
                    if (accelerator != null)
                        accelerator.Set(i, vout[i], vin[i + 1], da, db, damping);
                    else
                    {
                        vout[i] = vout[i] + damping * da;
                        vin[i + 1] = vin[i + 1] + damping * db;
                    }
                }
                if (accelerator != null)
                    accelerator.Step(vout, vin, tr.Residual);
                else if (tr.Residual > .48 * prior)
                    accelerator = new Anderson(n - 1);
                prior = tr.Residual;
                if (iteration == 1)
                    tr.InitialResidual = tr.Residual;
                if (iteration < 4 || tr.Residual > tolerance)
                    continue;
                if (geometry > 1e-10)
                    return Fail(SolverStatus.NoSolution, "periapsis");
                foreach (var full in tr.Legs)
                    foreach (var leg in full.Segments())
                    {
                        if (KeplerPropagator.Propagate(leg.Departure, p.Mu, leg.End - leg.Start, out var check) != SolverStatus.Success)
                            return Fail(SolverStatus.NumericalFailure, "propagation");
                        leg.PositionResidual = (check.R - leg.Arrival.R).Norm;
                        full.PositionResidual = Max(full.PositionResidual, leg.PositionResidual);
                        if (leg.PositionResidual > Max(1, 2e-12 * leg.Arrival.R.Norm))
                            return Fail(SolverStatus.NumericalFailure, "position");
                    }
                if (tr.SynchronizedDeparture.HasValue)
                {
                    // Reconstruct independently from the actual pre-impulse state.
                    var departure = tr.SynchronizedDeparture.Value;
                    var body = p.Bodies[0];
                    var fired = new StateVector(departure.Before.R, departure.Before.V + tr.Burns[0]);
                    var dt = tr.OutTime[0] - departure.Tau;
                    if (KeplerPropagator.Propagate(fired, body.Mu, dt, out var escape) != SolverStatus.Success)
                        return Fail(SolverStatus.NumericalFailure, "escape propagation");
                    var planet = body.At(tr.OutTime[0]);
                    var target = tr.Legs[0].Departure;
                    tr.EscapePositionError = (planet.R + escape.R - target.R).Norm;
                    tr.EscapeVelocityError = (planet.V + escape.V - target.V).Norm;
                    if (!(tr.EscapePositionError <= 1 && tr.EscapeVelocityError <= tolerance))
                        return Fail(SolverStatus.NonConvergence, "escape replay");
                }
                var hazard = EncounterScanner.Scan(p, tr, catalog ?? p.Bodies, token);
                if (hazard != null)
                    return Fail(SolverStatus.NoSolution, hazard);
                tr.Status = SolverStatus.Success;
                return tr;
            }
            return Fail(SolverStatus.NonConvergence, "SOI");
        }
    }
}

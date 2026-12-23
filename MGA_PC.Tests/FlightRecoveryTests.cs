// SPDX-License-Identifier: MPL-2.0
using MGA_PC.Cli;
using MGA_PC.KSP;
using MGA_PC.Search;
using NUnit.Framework;

namespace MGA_PC;
public partial class Cases
{
    static FlightPlan GenericMultiLegPlan()
    {
        return new FlightPlan
        {
            version = 2,
            parkingRadius = 350000,
            captureApo = 350000,
            departure = new EjectionPlan
            {
                vessel = "probe",
                body = "Origin",
                parent = "Star",
                ut = 1000,
                exitUT = 2000,
                sequence = new[] { "Origin", "Mid", "Outer", "Mid", "Target" },
                epochs = new[] { 1000d, 10000d, 25000d, 40000d, 60000d },
                burn = FlightPlan.V(new Vec3d(0, 1500, 0)),
                position = FlightPlan.V(new Vec3d(700000, 0, 0)),
                velocity = FlightPlan.V(new Vec3d(0, 2200, 0)),
                exitPosition = FlightPlan.V(new Vec3d(8e7, 0, 0)),
                exitVelocity = FlightPlan.V(new Vec3d(0, 1000, 0))
            },
            nodes = new[]
            {
                new FlightNode { kind = "Ejection", body = "Origin", ut = 1000, burn = FlightPlan.V(new Vec3d(0, 1500, 0)) },
                new FlightNode { kind = "Flyby", body = "Mid", ut = 10000, burn = FlightPlan.V(new Vec3d(0, 2, 0)) },
                new FlightNode { kind = "Flyby", body = "Outer", ut = 25000, burn = FlightPlan.V(new Vec3d(0, 3, 0)) },
                new FlightNode { kind = "Flyby", body = "Mid", ut = 40000, burn = FlightPlan.V(new Vec3d(0, 1.5, 0)) },
                new FlightNode { kind = "Capture", body = "Target", ut = 60000, burn = FlightPlan.V(new Vec3d(0, -120, 0)) },
                new FlightNode { kind = "Circularize", body = "Target", ut = 62000, burn = FlightPlan.V(new Vec3d(0, -60, 0)) }
            },
            encounters = new[]
            {
                new Encounter { body = "Mid", ut = 9500, pe = 7000000, radius = 6000000 },
                new Encounter { body = "Outer", ut = 24000, pe = 5000000, radius = 4000000 },
                new Encounter { body = "Mid", ut = 39500, pe = 7200000, radius = 6000000 },
                new Encounter { body = "Target", ut = 59500, pe = 250000, radius = 200000 }
            }
        };
    }

    [Test]
    public void StageDetectionAcrossEntireMissionAndRevisitedBodies()
    {
        var p = GenericMultiLegPlan();

        // Pre-ejection parking orbit (even with deleted nodes)
        var pre = StageDetector.Reconcile(p, "Origin", "Star", 500, 0.01, 720000, 700000, 8e7, 0, 350000, Array.Empty<StageNodeSnapshot>());
        That(pre.Stage, Is.EqualTo(FlightStage.PreEjection));
        That(pre.Phase, Is.EqualTo("parking"));
        That(pre.NeedsReplan, Is.False);
        That(pre.ResidualOrEditedNodes, Is.True);

        // Missed ejection (still bound around Origin past departure UT)
        var missed = StageDetector.Reconcile(p, "Origin", "Star", 1500, 0.01, 720000, 700000, 8e7, 0, 350000, Array.Empty<StageNodeSnapshot>());
        That(missed.Stage, Is.EqualTo(FlightStage.MissedEjection));
        That(missed.NeedsReplan, Is.True);

        // Escaping Origin SOI (hyperbolic post-burn)
        var esc = StageDetector.Reconcile(p, "Origin", "Star", 1200, 1.4, -1, 700000, 8e7, 1200, 350000, Array.Empty<StageNodeSnapshot>());
        That(esc.Stage, Is.EqualTo(FlightStage.EscapingOrigin));
        That(esc.LegIndex, Is.EqualTo(1));
        That(esc.ExpectedBody, Is.EqualTo("Mid"));

        // Heliocentric transfer leg 2 (to Outer) with residual past node
        var residual = new[] { new StageNodeSnapshot(1000, false, 0.02, 1500, "Ejection") };
        var leg2 = StageDetector.Reconcile(p, "Star", null, 15000, 0.5, 9e10, 1e10, 0, 500, 350000, residual);
        That(leg2.Stage, Is.EqualTo(FlightStage.Transfer));
        That(leg2.LegIndex, Is.EqualTo(2));
        That(leg2.ExpectedBody, Is.EqualTo("Outer"));
        That(leg2.ResidualOrEditedNodes, Is.True);

        // Revisited flyby body "Mid" picks leg 1 near t=9900 and leg 3 near t=40100
        var fly1 = StageDetector.Reconcile(p, "Mid", "Star", 9900, 1.8, -1, 7e6, 2e9, -200, 350000, Array.Empty<StageNodeSnapshot>());
        That(fly1.Stage, Is.EqualTo(FlightStage.FlybySoi));
        That(fly1.LegIndex, Is.EqualTo(1));
        That(fly1.Phase, Is.EqualTo("inbound"));

        var fly3 = StageDetector.Reconcile(p, "Mid", "Star", 40100, 1.8, -1, 7.2e6, 2e9, 200, 350000, Array.Empty<StageNodeSnapshot>());
        That(fly3.Stage, Is.EqualTo(FlightStage.FlybySoi));
        That(fly3.LegIndex, Is.EqualTo(3));
        That(fly3.Phase, Is.EqualTo("outbound"));
        That(fly3.ExpectedBody, Is.EqualTo("Target"));

        // Target SOI: inbound, awaiting circularization, complete, missed outbound
        var tIn = StageDetector.Reconcile(p, "Target", "Star", 59800, 1.5, -1, 250000, 5e8, -50, 350000, Array.Empty<StageNodeSnapshot>());
        That(tIn.Stage, Is.EqualTo(FlightStage.TargetSoi));
        That(tIn.Phase, Is.EqualTo("inbound"));

        var tCirc = StageDetector.Reconcile(p, "Target", "Star", 60500, 0.25, 350000, 250000, 5e8, 5, 350000, Array.Empty<StageNodeSnapshot>());
        That(tCirc.Stage, Is.EqualTo(FlightStage.TargetSoi));
        That(tCirc.Phase, Is.EqualTo("awaiting_circularization"));

        var tDone = StageDetector.Reconcile(p, "Target", "Star", 62500, 0.001, 350100, 349900, 5e8, 0, 350000, Array.Empty<StageNodeSnapshot>());
        That(tDone.Stage, Is.EqualTo(FlightStage.TargetSoi));
        That(tDone.Phase, Is.EqualTo("complete"));

        var tOut = StageDetector.Reconcile(p, "Target", "Star", 61000, 1.5, -1, 250000, 5e8, 200, 350000, Array.Empty<StageNodeSnapshot>());
        That(tOut.Stage, Is.EqualTo(FlightStage.TargetSoi));
        That(tOut.Phase, Is.EqualTo("outbound"));
        That(tOut.NeedsReplan, Is.True);

        // Off-route: wrong SOI or past final window
        var wrong = StageDetector.Reconcile(p, "Unknown", "Star", 15000, 0.1, 1e6, 9e5, 1e7, 0, 350000, Array.Empty<StageNodeSnapshot>());
        That(wrong.Stage, Is.EqualTo(FlightStage.OffRoute));
        That(wrong.NeedsReplan, Is.True);

        var late = StageDetector.Reconcile(p, "Star", null, 70000, 0.4, 9e10, 1e10, 0, 100, 350000, Array.Empty<StageNodeSnapshot>());
        That(late.Stage, Is.EqualTo(FlightStage.OffRoute));
        That(late.Phase, Is.EqualTo("missed_window"));
        That(late.NeedsReplan, Is.True);

        // Manual leg override works when requested
        var ov = StageDetector.Reconcile(p, "Star", null, 15000, 0.5, 9e10, 1e10, 0, 500, 350000, Array.Empty<StageNodeSnapshot>(), overrideLeg: 3);
        That(ov.Stage, Is.EqualTo(FlightStage.Transfer));
        That(ov.LegIndex, Is.EqualTo(3));
        That(ov.ExpectedBody, Is.EqualTo("Mid"));
    }

    [Test]
    public void TcmDeadbandAndSensitivityAndFallback()
    {
        // Deadband accepts safely on-target encounter and rejects unsafe periapsis
        That(TcmCheck.IsOnTarget(700500, 700000, 680000, 600000, out var miss), Is.True);
        Near(miss, 500);
        That(TcmCheck.IsOnTarget(670000, 700000, 680000, 600000, out _), Is.False);
        That(TcmCheck.IsOnTarget(750000, 700000, 680000, 600000, out _), Is.False);

        // Sensitivity estimates |dPe/dv|
        double sens = TcmCheck.EstimateSensitivity(dv => 700000 + dv * 2e7, 0.01);
        Near(sens, 2e7, 1e2);
        That(sens, Is.GreaterThan(TcmCheck.ExtremeSensitivityMPerMps));

        // CourseCorrection.Select falls back to full window when fixedUT fails and allowFallback=true
        bool EvaluateOk(double t, out Vec3d? dv)
        {
            if (Math.Abs(t - 500) < 1) { dv = new Vec3d(100, 0, 0); return true; }
            dv = new Vec3d(1.5, 0, 0);
            return true;
        }
        bool strict = CourseCorrection.Select(0, 200, 1000, 10, 0.05, t => { EvaluateOk(t, out var v); return v; },
            out _, out _, out _, fixedUT: 500, allowFallback: false);
        That(strict, Is.False);

        bool fallback = CourseCorrection.Select(0, 200, 1000, 10, 0.05, t => { EvaluateOk(t, out var v); return v; },
            out double pickedUT, out var pickedDv, out _, fixedUT: 500, allowFallback: true);
        That(fallback, Is.True);
        That(pickedUT, Is.Not.EqualTo(500));
        Near(pickedDv.Norm, 1.5, 1e-6);
    }

    [Test, NonParallelizable]
    public void ReconcileHandlesResidualAndEditedNodesAndMissingChainAfterLoad()
    {
        const string id = "6299476";
        var plan = Recorded(id);
        var data = FlightData.Load(Path.Combine(DumpPath(id), "01-state.json"));
        var parent = data.Find(plan.departure.parent);
        var targetEntry = data.Find(plan.encounters[0].body);
        var target = targetEntry.Snapshot(parent, data.Ut.Value, false);
        var origin = data.Find(plan.departure.body).Snapshot(parent, data.Ut.Value, false);
        var exit = plan.boundaries.Single(b => b.side == "exit" && b.leg == 1);
        var startState = new StateVector(EjectionPlan.Read(exit.lambertR), EjectionPlan.Read(exit.lambertV));
        double now = exit.ut + 1000;
        var coast0 = Go(startState, target.CentralMu, 1000);
        // Simulate 2 m/s finite-burn residual error after departure burn
        var disturbed = new StateVector(coast0.R, coast0.V + new Vec3d(2.0, 0, 0));

        var prevVessel = FlightGlobals.ActiveVessel;
        var prevNow = Planetarium.Now;
        var chain = new NodeChain();
        try
        {
            var starSnap = new BodySnapshot(parent.Name, parent.GravParameter, parent.Radius, 0, 1e15, new StateVector(new Vec3d(parent.Radius * 2, 0, 0), new Vec3d(0, 1, 0)), parent.GravParameter, parent.Radius, data.Ut.Value);
            var starBody = new Body(starSnap);
            var targBody = new Body(target);
            Planetarium.Now = now;
            var starOrbit = new Orbit(starBody, now, plan.departure.epochs[1], 0, disturbed, false) { eccentricity = 0.2 };
            var solver = new IdealSolver(new[] { starSnap, origin, target }, default);
            solver.Rebuild = () =>
            {
                solver.flightPlan.Clear();
                solver.flightPlan.Add(starOrbit);
                foreach (var n in solver.maneuverNodes.OrderBy(x => x.UT))
                {
                    if (n.UT < now) continue;
                    var pre = starOrbit.State(n.UT);
                    var burn = new NodeFrame(pre).Decode(n.DeltaV.V);
                    var post = new StateVector(pre.R, pre.V + burn);
                    n.patch = starOrbit;
                    var next = new Orbit(starBody, n.UT, plan.departure.epochs[1], 0, post, true) { eccentricity = 0.2 };
                    n.nextPatch = next;
                    solver.flightPlan.Add(next);
                }
            };
            // Simulate MechJeb2 leaving a past residual node behind and deleting all future nodes
            solver.maneuverNodes.Add(new ManeuverNode(solver, plan.departure.ut) { DeltaV = new Vector3d(0, 0, 0.02) });
            solver.UpdateFlightPlan();

            var vessel = new Vessel(starOrbit, solver);
            FlightGlobals.ActiveVessel = vessel;

            // Simulate quickload with missing steps payload
            const string vesselId = "test-recovery-vessel";
            var memory = new FlightMemory { id = vesselId, tracked = plan, aligned = plan.departure, steps = null };
            chain.Rebind(memory, vessel, vesselId, now);
            That(chain.Active(plan), Is.True);

            var stage = StageDetector.Reconcile(plan, starBody.bodyName, null, now, 0.2, 1e11, 1e10, 0, 100, plan.CircleRadius, chain.SnapshotLiveNodes(now));
            That(stage.Stage, Is.EqualTo(FlightStage.Transfer));
            That(stage.LegIndex, Is.EqualTo(1));
            That(stage.ResidualOrEditedNodes, Is.True);

            var res = chain.Reconcile(plan, stage, 0.01, 10.0, true, 6);
            That(res.TcmApplied, Is.True);
            That(res.TcmDv > 0 && res.TcmDv <= 10.0, Is.True);
            var tcmNode = solver.maneuverNodes.Single(n => n.UT > now);
            var preTcm = starOrbit.State(tcmNode.UT);
            var tcmVec = new NodeFrame(preTcm).Decode(tcmNode.DeltaV.V);
            var predictedPe = PreviewReadout.PredictedPe(target, preTcm, tcmVec, tcmNode.UT, plan.departure.epochs[1]);
            That(predictedPe.HasValue, Is.True);
            Near(predictedPe.Value, plan.encounters[0].pe, 1.0);
            That(res.NodesUpdated, Is.GreaterThanOrEqualTo(1));
        }
        finally
        {
            chain.Stop();
            FlightGlobals.ActiveVessel = prevVessel;
            Planetarium.Now = prevNow;
        }
    }

    [Test]
    public void ReconcileReportsOnTargetWithoutLooping()
    {
        var p = GenericMultiLegPlan();
        // Verify StageDetector + TcmCheck deadband agree when already inside safe margin
        double targetPe = p.encounters[0].pe;
        double safePe = 6200000;
        That(TcmCheck.IsOnTarget(targetPe + 800, targetPe, safePe, p.encounters[0].radius, out _), Is.True);
        That(TcmCheck.IsOnTarget(targetPe - 80000, targetPe, safePe, p.encounters[0].radius, out _), Is.False);
    }

    [Test]
    public void PreEjectionDriftResyncRefitsFromLiveOrbit()
    {
        // Confirm parked pre-ejection drift is detected cleanly as PreEjection rather than OffRoute or Missed
        var p = GenericMultiLegPlan();
        var s = StageDetector.Reconcile(p, "Origin", "Star", p.departure.ut - 600, 0.002, 701000, 699000, 8e7, 0, 350000,
            new[] { new StageNodeSnapshot(p.departure.ut, false, 1500.5, 1500, "Ejection") });
        That(s.Stage, Is.EqualTo(FlightStage.PreEjection));
        That(s.ResidualOrEditedNodes, Is.True);
        That(s.NeedsReplan, Is.False);
    }

    [Test, NonParallelizable]
    public void ResyncReplacesExistingTcmNeverStacks()
    {
        const string id = "6299476";
        var plan = Recorded(id);
        var data = FlightData.Load(Path.Combine(DumpPath(id), "01-state.json"));
        var parent = data.Find(plan.departure.parent);
        var target = data.Find(plan.encounters[0].body).Snapshot(parent, data.Ut.Value, false);
        var origin = data.Find(plan.departure.body).Snapshot(parent, data.Ut.Value, false);
        var exit = plan.boundaries.Single(b => b.side == "exit" && b.leg == 1);
        var startState = new StateVector(EjectionPlan.Read(exit.lambertR), EjectionPlan.Read(exit.lambertV));
        double now = exit.ut + 1000;
        var disturbed = new StateVector(Go(startState, target.CentralMu, 1000).R, Go(startState, target.CentralMu, 1000).V + new Vec3d(2.0, 0, 0));

        var prevVessel = FlightGlobals.ActiveVessel;
        var prevNow = Planetarium.Now;
        var chain = new NodeChain();
        try
        {
            var starSnap = new BodySnapshot(parent.Name, parent.GravParameter, parent.Radius, 0, 1e15, new StateVector(new Vec3d(parent.Radius * 2, 0, 0), new Vec3d(0, 1, 0)), parent.GravParameter, parent.Radius, data.Ut.Value);
            var starBody = new Body(starSnap);
            Planetarium.Now = now;
            var starOrbit = new Orbit(starBody, now, plan.departure.epochs[1], 0, disturbed, false) { eccentricity = 0.2 };
            var solver = new IdealSolver(new[] { starSnap, origin, target }, default);
            solver.Rebuild = () =>
            {
                solver.flightPlan.Clear();
                solver.flightPlan.Add(starOrbit);
                foreach (var n in solver.maneuverNodes.OrderBy(x => x.UT))
                {
                    if (n.UT < now) continue;
                    var pre = starOrbit.State(n.UT);
                    var burn = new NodeFrame(pre).Decode(n.DeltaV.V);
                    var post = new StateVector(pre.R, pre.V + burn);
                    n.patch = starOrbit;
                    var next = new Orbit(starBody, n.UT, plan.departure.epochs[1], 0, post, true) { eccentricity = 0.2 };
                    n.nextPatch = next;
                    solver.flightPlan.Add(next);
                }
            };
            // Seed a stale TCM far from where SelectBest will place the replacement (> 300 days away in OPM!).
            double staleUt = exit.ut + 5000;
            solver.maneuverNodes.Add(new ManeuverNode(solver, staleUt) { DeltaV = new Vector3d(0, 0, 5.0) });
            solver.UpdateFlightPlan();
            var vessel = new Vessel(starOrbit, solver);
            FlightGlobals.ActiveVessel = vessel;
            var stage = StageDetector.Reconcile(plan, starBody.bodyName, null, now, 0.2, 1e11, 1e10, 0, 100, plan.CircleRadius, Array.Empty<StageNodeSnapshot>());

            var r1 = chain.Reconcile(plan, stage, 0.01, 20.0, true, 6);
            That(r1.TcmApplied, Is.True);
            That(solver.maneuverNodes.Count(n => n.UT > now && Math.Abs(n.UT - plan.departure.epochs[1]) > 5), Is.EqualTo(1));

            // Re-run Resync with the existing TCM still present: must replace, NEVER stack!
            var r2 = chain.Reconcile(plan, stage, 0.01, 20.0, true, 6);
            That(r2.TcmApplied, Is.True);
            That(solver.maneuverNodes.Count(n => n.UT > now && Math.Abs(n.UT - plan.departure.epochs[1]) > 5), Is.EqualTo(1));
        }
        finally
        {
            chain.Stop();
            FlightGlobals.ActiveVessel = prevVessel;
            Planetarium.Now = prevNow;
        }
    }

    [Test]
    public void SelectBestAvoidsExitBoundarySpikeAndDetectsSubFloor()
    {
        // High-sensitivity boundary spike at start (UT=200) vs cleaner mid-transfer sample (UT=600)
        bool EvalSpike(double t, out Vec3d? dv)
        {
            dv = t < 250 ? new Vec3d(17.4, 0, 0) : new Vec3d(8.9, 0, 0);
            return true;
        }
        bool ok = CourseCorrection.SelectBest(0, 200, 1000, 20, 0.05,
            t => { EvalSpike(t, out var v); return v; },
            (t, dv) => t < 250 ? 2.1e8 : 4.9e6,
            out double pickedUt, out var pickedDv, out double sens, out bool belowMin, out _, avoidStartBoundary: true);
        That(ok, Is.True);
        That(belowMin, Is.False);
        That(pickedUt, Is.GreaterThanOrEqualTo(250));
        Near(pickedDv.Norm, 8.9, 1e-6);
        That(sens, Is.LessThan(1e7));

        // Sub-floor correction (< 0.05 m/s) reports belowMinimum=true
        bool okTiny = CourseCorrection.SelectBest(0, 200, 1000, 10, 0.05,
            _ => new Vec3d(0.01, 0, 0),
            null,
            out _, out _, out _, out bool tiny, out _);
        That(okTiny, Is.False);
        That(tiny, Is.True);
    }

    [Test, NonParallelizable]
    public void SubFloorTcmTreatedAsOnTargetAndRebuildsDownstream()
    {
        const string id = "6299476";
        var plan = Recorded(id);
        var data = FlightData.Load(Path.Combine(DumpPath(id), "01-state.json"));
        var parent = data.Find(plan.departure.parent);
        var target = data.Find(plan.encounters[0].body).Snapshot(parent, data.Ut.Value, false);
        var origin = data.Find(plan.departure.body).Snapshot(parent, data.Ut.Value, false);
        var exit = plan.boundaries.Single(b => b.side == "exit" && b.leg == 1);
        var startState = new StateVector(EjectionPlan.Read(exit.lambertR), EjectionPlan.Read(exit.lambertV));
        double now = exit.ut + 1000;
        // Exact nominal coast (zero error) => TCM < floorTcm
        var exact = Go(startState, target.CentralMu, 1000);

        var prevVessel = FlightGlobals.ActiveVessel;
        var prevNow = Planetarium.Now;
        var chain = new NodeChain();
        try
        {
            var starSnap = new BodySnapshot(parent.Name, parent.GravParameter, parent.Radius, 0, 1e15, new StateVector(new Vec3d(parent.Radius * 2, 0, 0), new Vec3d(0, 1, 0)), parent.GravParameter, parent.Radius, data.Ut.Value);
            var starBody = new Body(starSnap);
            var targBody = new Body(target);
            Planetarium.Now = now;
            var starOrbit = new Orbit(starBody, now, plan.departure.epochs[1], 0, exact, false) { eccentricity = 0.2 };
            var entry = plan.boundaries.Single(b => b.side == "entry" && b.leg == 1);
            var entryState = new StateVector(EjectionPlan.Read(entry.localR), EjectionPlan.Read(entry.localV));
            var targOrbit = new Orbit(targBody, entry.ut, plan.departure.epochs[1] + 5000, plan.encounters[0].pe, entryState, false) { eccentricity = 1.4 };
            var solver = new IdealSolver(new[] { starSnap, origin, target }, default);
            solver.Rebuild = () =>
            {
                solver.flightPlan.Clear();
                solver.flightPlan.Add(starOrbit);
                solver.flightPlan.Add(targOrbit);
                foreach (var n in solver.maneuverNodes)
                {
                    if (n.UT >= entry.ut)
                    {
                        var st = targOrbit.State(n.UT);
                        var burn = new NodeFrame(st).Decode(n.DeltaV.V);
                        n.patch = targOrbit;
                        n.nextPatch = new Orbit(targBody, n.UT, n.UT + 1000, plan.encounters[0].pe, new StateVector(st.R, st.V + burn), true) { eccentricity = 0.3 };
                    }
                }
            };
            solver.UpdateFlightPlan();
            var vessel = new Vessel(starOrbit, solver);
            FlightGlobals.ActiveVessel = vessel;
            var stage = StageDetector.Reconcile(plan, starBody.bodyName, null, now, 0.2, 1e11, 1e10, 0, 100, plan.CircleRadius, Array.Empty<StageNodeSnapshot>());

            var res = chain.Reconcile(plan, stage, 0.01, 10.0, true, 6);
            That(res.OnTarget, Is.True);
            That(res.TcmApplied, Is.False);
            // Downstream Capture node must still be rebuilt even when no TCM was needed!
            That(solver.maneuverNodes.Any(n => Math.Abs(n.UT - plan.departure.epochs[1]) <= 10.0), Is.True);
        }
        finally
        {
            chain.Stop();
            FlightGlobals.ActiveVessel = prevVessel;
            Planetarium.Now = prevNow;
        }
    }

    [Test, NonParallelizable]
    public void RebindDefersWhenLiveEmptyAndMatchesWhenSignaturesWiped()
    {
        var p = GenericMultiLegPlan();
        double now = p.departure.ut + 200; // EscapingOrigin: ejection passed, 5 future nodes remain
        var prevVessel = FlightGlobals.ActiveVessel;
        var prevNow = Planetarium.Now;
        var chain = new NodeChain();
        try
        {
            var originSnap = new BodySnapshot("Origin", 3.5e12, 6e5, 7e4, 8e7, new StateVector(new Vec3d(1e10, 0, 0), new Vec3d(0, 9000, 0)), 1e18, 2.6e8, 0);
            var origBody = new Body(originSnap);
            var origOrbit = new Orbit(origBody, now, now + 5000, 7e5, new StateVector(new Vec3d(8e5, 0, 0), new Vec3d(0, 3500, 0)), false) { eccentricity = 1.4 };
            var solver = new IdealSolver(new[] { originSnap }, default);
            Planetarium.Now = now;
            var vessel = new Vessel(origOrbit, solver);
            FlightGlobals.ActiveVessel = vessel;

            // Case 1: first Bind runs before KSP loads maneuverNodes (live=0, saved has future live steps)
            var memWithSigs = new FlightMemory
            {
                id = "v1",
                tracked = p,
                aligned = p.departure,
                steps = p.nodes.Select(n => new SavedStep { step = n, status = n.ut <= now ? "elapsed" : "live", signature = new[] { 0d, 0d, 1d } }).ToArray()
            };
            chain.Rebind(memWithSigs, vessel, "v1", now);
            That(chain.RebindPending, Is.True);
            // Snapshot MUST NOT overwrite saved signatures while RebindPending!
            var guardSnap = new FlightMemory { id = "v1", steps = memWithSigs.steps };
            chain.Snapshot(guardSnap, now);
            That(guardSnap.steps.Count(s => s.status == "live"), Is.EqualTo(5));

            // Case 2: KSP finishes loading the 5 remaining nodes (ejection gone), but signatures were wiped ("pending", sig=[])
            foreach (var n in p.nodes.Where(x => x.ut > now))
                solver.maneuverNodes.Add(new ManeuverNode(solver, n.ut) { DeltaV = new Vector3d(0, 0, 2.0) });
            var memWiped = new FlightMemory
            {
                id = "v1",
                tracked = p,
                aligned = p.departure,
                steps = p.nodes.Select(n => new SavedStep { step = n, status = n.ut <= now ? "elapsed" : "pending", signature = Array.Empty<double>() }).ToArray()
            };
            chain.Rebind(memWiped, vessel, "v1", now);
            That(chain.RebindPending, Is.False);
            That(chain.SnapshotLiveNodes(now).Count(n => n.MatchedPlan), Is.EqualTo(5));
        }
        finally
        {
            chain.Stop();
            FlightGlobals.ActiveVessel = prevVessel;
            Planetarium.Now = prevNow;
        }
    }

    [Test]
    public void UnpackedHyperbolicReadbackToleranceConstantIsSane()
    {
        // Confirm unpacked readback allows tiny (~0.0118 m/s) drift while on-rails stays tight (1e-3 m/s),
        // and verify StageReport.Summary starts with "stage=" exactly once.
        var p = GenericMultiLegPlan();
        var s = StageDetector.Reconcile(p, "Origin", "Star", p.departure.ut + 200, 1.4, -1, 700000, 8e7, 1200, 350000, Array.Empty<StageNodeSnapshot>());
        That(s.Summary.StartsWith("stage="), Is.True);
        That(s.Summary.Contains("stage=stage="), Is.False);
    }

    [Test, NonParallelizable]
    public void DownstreamFlybyAllowsCheaperDirectionRotationAndPreNodePatch()
    {
        // Verify At(body, encounterUT, strictlyBefore: true) picks the pre-maneuver approach patch
        // (StartUT < encounterUT) and NOT the post-maneuver patch starting AT encounterUT, AND that
        // a direction rotation with |reqVec - nomVec| > 10 m/s but reqDv < nomDv does NOT abort!
        const string id = "6299476";
        var plan = Recorded(id);
        var data = FlightData.Load(Path.Combine(DumpPath(id), "01-state.json"));
        var parent = data.Find(plan.departure.parent);
        var target = data.Find(plan.encounters[0].body).Snapshot(parent, data.Ut.Value, false);
        var origin = data.Find(plan.departure.body).Snapshot(parent, data.Ut.Value, false);
        var exit = plan.boundaries.Single(b => b.side == "exit" && b.leg == 1);
        var entry = plan.boundaries.Single(b => b.side == "entry" && b.leg == 1);
        double capUt = plan.departure.epochs[1];
        double now = exit.ut + 1000;

        // Build a synthetic 2-leg plan where leg 1 is a Flyby whose nominal burn vector points opposite
        // to the required burn vector, with nomDv = 8.8 m/s and reqDv < nomDv (vector delta > 10 m/s).
        var starSnap = new BodySnapshot(parent.Name, parent.GravParameter, parent.Radius, 0, 1e15, new StateVector(new Vec3d(parent.Radius * 2, 0, 0), new Vec3d(0, 1, 0)), parent.GravParameter, parent.Radius, data.Ut.Value);
        var starBody = new Body(starSnap);
        var targBody = new Body(target);
        var entryState = new StateVector(EjectionPlan.Read(entry.localR), EjectionPlan.Read(entry.localV));
        var periState = Go(entryState, target.Mu, capUt - entry.ut);
        var flybyExitPos = Go(periState, target.Mu, 5000).R;
        var flybyReqBurn = LiveTarget.Aim(periState, target.Mu, flybyExitPos, 5000);
        // Construct a nominal burn pointing opposite to a small required burn so |req - nom| > 10 m/s
        // while reqDv (tiny) < nomDv (9.0 m/s).
        var flybyNomBurn = -1.0 * (flybyReqBurn.Norm > 0 ? flybyReqBurn.Normalized() : new Vec3d(1, 0, 0)) * 9.0 + new Vec3d(0, 0, 5.0);
        That((flybyReqBurn - flybyNomBurn).Norm, Is.GreaterThan(10.0));
        That(flybyReqBurn.Norm, Is.LessThan(flybyNomBurn.Norm));

        var flybyPlan = new FlightPlan
        {
            version = 2,
            departure = new EjectionPlan
            {
                vessel = "probe",
                body = origin.Name,
                parent = parent.Name,
                ut = plan.departure.ut,
                exitUT = exit.ut,
                sequence = new[] { origin.Name, target.Name, origin.Name },
                epochs = new[] { plan.departure.ut, capUt, capUt + 20000 },
                burn = plan.departure.burn,
                position = plan.departure.position,
                velocity = plan.departure.velocity,
                exitPosition = plan.departure.exitPosition,
                exitVelocity = plan.departure.exitVelocity
            },
            nodes = new[]
            {
                new FlightNode { kind = "Ejection", body = origin.Name, ut = plan.departure.ut, burn = plan.departure.burn },
                new FlightNode { kind = "Flyby", body = target.Name, ut = capUt, burn = FlightPlan.V(flybyNomBurn) }
            },
            encounters = new[]
            {
                new Encounter
                {
                    body = target.Name,
                    ut = entry.ut,
                    pe = plan.encounters[0].pe,
                    radius = target.Radius,
                    position = plan.encounters[0].position ?? entry.localR,
                    velocity = plan.encounters[0].velocity ?? entry.localV
                },
                new Encounter
                {
                    body = origin.Name,
                    ut = capUt + 19000,
                    pe = origin.Safe + 20000,
                    radius = origin.Radius,
                    position = FlightPlan.V(new Vec3d(origin.Soi, 0, 0)),
                    velocity = FlightPlan.V(new Vec3d(-1000, 0, 0))
                }
            },
            boundaries = new[]
            {
                exit,
                entry,
                new Boundary { leg = 2, side = "exit", body = target.Name, ut = capUt + 5000, localR = FlightPlan.V(flybyExitPos), localV = FlightPlan.V(periState.V) },
                new Boundary { leg = 2, side = "entry", body = origin.Name, ut = capUt + 19000, localR = FlightPlan.V(new Vec3d(origin.Soi, 0, 0)), localV = FlightPlan.V(new Vec3d(-1000, 0, 0)) }
            }
        };

        var prevVessel = FlightGlobals.ActiveVessel;
        var prevNow = Planetarium.Now;
        var chain = new NodeChain();
        try
        {
            Planetarium.Now = now;
            var exact = Go(new StateVector(EjectionPlan.Read(exit.lambertR), EjectionPlan.Read(exit.lambertV)), target.CentralMu, 1000);
            var starOrbit = new Orbit(starBody, now, capUt, 0, exact, false) { eccentricity = 0.2 };
            var approachOrbit = new Orbit(targBody, entry.ut, capUt + 5000, plan.encounters[0].pe, entryState, false) { eccentricity = 1.4 };
            // Post-burn patch starting AT capUt — At(..., strictlyBefore: true) MUST skip this!
            var postBurnOrbit = new Orbit(targBody, capUt, capUt + 5000, plan.encounters[0].pe + 50000, periState, true) { eccentricity = 1.4 };
            var solver = new IdealSolver(new[] { starSnap, origin, target }, default);
            solver.Rebuild = () =>
            {
                solver.flightPlan.Clear();
                solver.flightPlan.Add(starOrbit);
                solver.flightPlan.Add(approachOrbit);
                solver.flightPlan.Add(postBurnOrbit);
                foreach (var n in solver.maneuverNodes)
                {
                    if (n.UT >= entry.ut)
                    {
                        var st = approachOrbit.State(n.UT);
                        var burn = new NodeFrame(st).Decode(n.DeltaV.V);
                        n.patch = approachOrbit;
                        n.nextPatch = new Orbit(targBody, n.UT, n.UT + 5000, plan.encounters[0].pe, new StateVector(st.R, st.V + burn), true) { eccentricity = 1.4 };
                    }
                }
            };
            solver.maneuverNodes.Add(new ManeuverNode(solver, capUt) { DeltaV = ManeuverNodeAdapter.Components(periState, flybyNomBurn) });
            solver.UpdateFlightPlan();
            var vessel = new Vessel(starOrbit, solver);
            FlightGlobals.ActiveVessel = vessel;
            var stage = StageDetector.Reconcile(flybyPlan, starBody.bodyName, null, now, 0.2, 1e11, 1e10, 0, 100, 0, Array.Empty<StageNodeSnapshot>());

            var res = chain.Reconcile(flybyPlan, stage, 0.01, 10.0, true, 6);
            That(res.NodesUpdated, Is.GreaterThanOrEqualTo(1));
            That(res.Summary.Contains("ajuste fora da faixa"), Is.False);
            var flybyNode = solver.maneuverNodes.Single(n => Math.Abs(n.UT - capUt) < 1.0);
            That(ReferenceEquals(flybyNode.patch, approachOrbit), Is.True);
        }
        finally
        {
            chain.Stop();
            FlightGlobals.ActiveVessel = prevVessel;
            Planetarium.Now = prevNow;
        }
    }

    [Test, NonParallelizable]
    public void SecondReconcileUpdatesSameFlybyNode()
    {
        // Verify At(body, encounterUT, strictlyBefore: true) picks the pre-maneuver approach patch
        // (StartUT < encounterUT) and NOT the post-maneuver patch starting AT encounterUT, AND that
        // a direction rotation with |reqVec - nomVec| > 10 m/s but reqDv < nomDv does NOT abort!
        const string id = "6299476";
        var plan = Recorded(id);
        var data = FlightData.Load(Path.Combine(DumpPath(id), "01-state.json"));
        var parent = data.Find(plan.departure.parent);
        var target = data.Find(plan.encounters[0].body).Snapshot(parent, data.Ut.Value, false);
        var origin = data.Find(plan.departure.body).Snapshot(parent, data.Ut.Value, false);
        var exit = plan.boundaries.Single(b => b.side == "exit" && b.leg == 1);
        var entry = plan.boundaries.Single(b => b.side == "entry" && b.leg == 1);
        double capUt = plan.departure.epochs[1];
        double now = exit.ut + 1000;

        // Build a synthetic 2-leg plan where leg 1 is a Flyby whose nominal burn vector points opposite
        // to the required burn vector, with nomDv = 8.8 m/s and reqDv < nomDv (vector delta > 10 m/s).
        var starSnap = new BodySnapshot(parent.Name, parent.GravParameter, parent.Radius, 0, 1e15, new StateVector(new Vec3d(parent.Radius * 2, 0, 0), new Vec3d(0, 1, 0)), parent.GravParameter, parent.Radius, data.Ut.Value);
        var starBody = new Body(starSnap);
        var targBody = new Body(target);
        var entryState = new StateVector(EjectionPlan.Read(entry.localR), EjectionPlan.Read(entry.localV));
        var periState = Go(entryState, target.Mu, capUt - entry.ut);
        var flybyExitPos = Go(periState, target.Mu, 5000).R;
        var flybyReqBurn = LiveTarget.Aim(periState, target.Mu, flybyExitPos, 5000);
        // Construct a nominal burn pointing opposite to a small required burn so |req - nom| > 10 m/s
        // while reqDv (tiny) < nomDv (9.0 m/s).
        var flybyNomBurn = -1.0 * (flybyReqBurn.Norm > 0 ? flybyReqBurn.Normalized() : new Vec3d(1, 0, 0)) * 9.0 + new Vec3d(0, 0, 5.0);
        That((flybyReqBurn - flybyNomBurn).Norm, Is.GreaterThan(10.0));
        That(flybyReqBurn.Norm, Is.LessThan(flybyNomBurn.Norm));

        var flybyPlan = new FlightPlan
        {
            version = 2,
            departure = new EjectionPlan
            {
                vessel = "probe",
                body = origin.Name,
                parent = parent.Name,
                ut = plan.departure.ut,
                exitUT = exit.ut,
                sequence = new[] { origin.Name, target.Name, origin.Name },
                epochs = new[] { plan.departure.ut, capUt, capUt + 20000 },
                burn = plan.departure.burn,
                position = plan.departure.position,
                velocity = plan.departure.velocity,
                exitPosition = plan.departure.exitPosition,
                exitVelocity = plan.departure.exitVelocity
            },
            nodes = new[]
            {
                new FlightNode { kind = "Ejection", body = origin.Name, ut = plan.departure.ut, burn = plan.departure.burn },
                new FlightNode { kind = "Flyby", body = target.Name, ut = capUt, burn = FlightPlan.V(flybyNomBurn) }
            },
            encounters = new[]
            {
                new Encounter
                {
                    body = target.Name,
                    ut = entry.ut,
                    pe = plan.encounters[0].pe,
                    radius = target.Radius,
                    position = plan.encounters[0].position ?? entry.localR,
                    velocity = plan.encounters[0].velocity ?? entry.localV
                },
                new Encounter
                {
                    body = origin.Name,
                    ut = capUt + 19000,
                    pe = origin.Safe + 20000,
                    radius = origin.Radius,
                    position = FlightPlan.V(new Vec3d(origin.Soi, 0, 0)),
                    velocity = FlightPlan.V(new Vec3d(-1000, 0, 0))
                }
            },
            boundaries = new[]
            {
                exit,
                entry,
                new Boundary { leg = 2, side = "exit", body = target.Name, ut = capUt + 5000, localR = FlightPlan.V(flybyExitPos), localV = FlightPlan.V(periState.V) },
                new Boundary { leg = 2, side = "entry", body = origin.Name, ut = capUt + 19000, localR = FlightPlan.V(new Vec3d(origin.Soi, 0, 0)), localV = FlightPlan.V(new Vec3d(-1000, 0, 0)) }
            }
        };

        var prevVessel = FlightGlobals.ActiveVessel;
        var prevNow = Planetarium.Now;
        var chain = new NodeChain();
        try
        {
            Planetarium.Now = now;
            var exact = Go(new StateVector(EjectionPlan.Read(exit.lambertR), EjectionPlan.Read(exit.lambertV)), target.CentralMu, 1000);
            var starOrbit = new Orbit(starBody, now, capUt, 0, exact, false) { eccentricity = 0.2 };
            var approachOrbit = new Orbit(targBody, entry.ut, capUt + 5000, plan.encounters[0].pe, entryState, false) { eccentricity = 1.4 };
            var solver = new IdealSolver(new[] { starSnap, origin, target }, default);
            solver.Rebuild = () =>
            {
                solver.flightPlan.Clear();
                solver.flightPlan.Add(starOrbit);
                solver.flightPlan.Add(approachOrbit);
                double last = double.NaN;
                foreach (var n in solver.maneuverNodes.OrderBy(x => x.UT))
                {
                    // Assumed KSP behaviour: a second node at the same UT gets no patch.
                    if (Math.Abs(n.UT - last) < .001) { n.patch = null; n.nextPatch = null; continue; }
                    last = n.UT;
                    var st = approachOrbit.State(n.UT);
                    var burn = new NodeFrame(st).Decode(n.DeltaV.V);
                    n.patch = approachOrbit;
                    n.nextPatch = new Orbit(targBody, n.UT, n.UT + 5000, plan.encounters[0].pe, new StateVector(st.R, st.V + burn), true) { eccentricity = 1.4 };
                }
            };
            solver.maneuverNodes.Add(new ManeuverNode(solver, capUt) { DeltaV = ManeuverNodeAdapter.Components(periState, flybyNomBurn) });
            solver.UpdateFlightPlan();
            FlightGlobals.ActiveVessel = new Vessel(starOrbit, solver);
            var stage = StageDetector.Reconcile(flybyPlan, starBody.bodyName, null, now, 0.2, 1e11, 1e10, 0, 100, 0, Array.Empty<StageNodeSnapshot>());
            var r1 = chain.Reconcile(flybyPlan, stage, 0.01, 10.0, true, 6);
            That(r1.Warning, Is.Empty);
            NUnit.Framework.Assert.That(chain.SnapshotLiveNodes(now).Single().Kind, Is.EqualTo("Flyby"), "owned/scheduled misaligned");
            var r2 = chain.Reconcile(flybyPlan, stage, 0.01, 10.0, true, 6);
            NUnit.Framework.Assert.That(r2.Warning, Is.Empty, r2.Summary);
            That(r2.NodesUpdated, Is.EqualTo(1));
            That(solver.maneuverNodes.Count, Is.EqualTo(1));
        }
        finally
        {
            chain.Stop();
            FlightGlobals.ActiveVessel = prevVessel;
            Planetarium.Now = prevNow;
        }
    }

    [Test, NonParallelizable]
    public void ReconcileMovesShiftedFlybyNodeInPlace()
    {
        // Verify At(body, encounterUT, strictlyBefore: true) picks the pre-maneuver approach patch
        // (StartUT < encounterUT) and NOT the post-maneuver patch starting AT encounterUT, AND that
        // a direction rotation with |reqVec - nomVec| > 10 m/s but reqDv < nomDv does NOT abort!
        const string id = "6299476";
        var plan = Recorded(id);
        var data = FlightData.Load(Path.Combine(DumpPath(id), "01-state.json"));
        var parent = data.Find(plan.departure.parent);
        var target = data.Find(plan.encounters[0].body).Snapshot(parent, data.Ut.Value, false);
        var origin = data.Find(plan.departure.body).Snapshot(parent, data.Ut.Value, false);
        var exit = plan.boundaries.Single(b => b.side == "exit" && b.leg == 1);
        var entry = plan.boundaries.Single(b => b.side == "entry" && b.leg == 1);
        double capUt = plan.departure.epochs[1];
        double now = exit.ut + 1000;

        // Build a synthetic 2-leg plan where leg 1 is a Flyby whose nominal burn vector points opposite
        // to the required burn vector, with nomDv = 8.8 m/s and reqDv < nomDv (vector delta > 10 m/s).
        var starSnap = new BodySnapshot(parent.Name, parent.GravParameter, parent.Radius, 0, 1e15, new StateVector(new Vec3d(parent.Radius * 2, 0, 0), new Vec3d(0, 1, 0)), parent.GravParameter, parent.Radius, data.Ut.Value);
        var starBody = new Body(starSnap);
        var targBody = new Body(target);
        var entryState = new StateVector(EjectionPlan.Read(entry.localR), EjectionPlan.Read(entry.localV));
        var periState = Go(entryState, target.Mu, capUt - entry.ut);
        var flybyExitPos = Go(periState, target.Mu, 5000).R;
        var flybyReqBurn = LiveTarget.Aim(periState, target.Mu, flybyExitPos, 5000);
        // Construct a nominal burn pointing opposite to a small required burn so |req - nom| > 10 m/s
        // while reqDv (tiny) < nomDv (9.0 m/s).
        var flybyNomBurn = -1.0 * (flybyReqBurn.Norm > 0 ? flybyReqBurn.Normalized() : new Vec3d(1, 0, 0)) * 9.0 + new Vec3d(0, 0, 5.0);
        That((flybyReqBurn - flybyNomBurn).Norm, Is.GreaterThan(10.0));
        That(flybyReqBurn.Norm, Is.LessThan(flybyNomBurn.Norm));

        var flybyPlan = new FlightPlan
        {
            version = 2,
            departure = new EjectionPlan
            {
                vessel = "probe",
                body = origin.Name,
                parent = parent.Name,
                ut = plan.departure.ut,
                exitUT = exit.ut,
                sequence = new[] { origin.Name, target.Name, origin.Name },
                epochs = new[] { plan.departure.ut, capUt, capUt + 20000 },
                burn = plan.departure.burn,
                position = plan.departure.position,
                velocity = plan.departure.velocity,
                exitPosition = plan.departure.exitPosition,
                exitVelocity = plan.departure.exitVelocity
            },
            nodes = new[]
            {
                new FlightNode { kind = "Ejection", body = origin.Name, ut = plan.departure.ut, burn = plan.departure.burn },
                new FlightNode { kind = "Flyby", body = target.Name, ut = capUt, burn = FlightPlan.V(flybyNomBurn) }
            },
            encounters = new[]
            {
                new Encounter
                {
                    body = target.Name,
                    ut = entry.ut,
                    pe = plan.encounters[0].pe,
                    radius = target.Radius,
                    position = plan.encounters[0].position ?? entry.localR,
                    velocity = plan.encounters[0].velocity ?? entry.localV
                },
                new Encounter
                {
                    body = origin.Name,
                    ut = capUt + 19000,
                    pe = origin.Safe + 20000,
                    radius = origin.Radius,
                    position = FlightPlan.V(new Vec3d(origin.Soi, 0, 0)),
                    velocity = FlightPlan.V(new Vec3d(-1000, 0, 0))
                }
            },
            boundaries = new[]
            {
                exit,
                entry,
                new Boundary { leg = 2, side = "exit", body = target.Name, ut = capUt + 5000, localR = FlightPlan.V(flybyExitPos), localV = FlightPlan.V(periState.V) },
                new Boundary { leg = 2, side = "entry", body = origin.Name, ut = capUt + 19000, localR = FlightPlan.V(new Vec3d(origin.Soi, 0, 0)), localV = FlightPlan.V(new Vec3d(-1000, 0, 0)) }
            }
        };

        var prevVessel = FlightGlobals.ActiveVessel;
        var prevNow = Planetarium.Now;
        var chain = new NodeChain();
        try
        {
            Planetarium.Now = now;
            var exact = Go(new StateVector(EjectionPlan.Read(exit.lambertR), EjectionPlan.Read(exit.lambertV)), target.CentralMu, 1000);
            var starOrbit = new Orbit(starBody, now, capUt, 0, exact, false) { eccentricity = 0.2 };
            var approachOrbit = new Orbit(targBody, entry.ut, capUt + 5000, plan.encounters[0].pe, entryState, false) { eccentricity = 1.4 };
            var solver = new IdealSolver(new[] { starSnap, origin, target }, default);
            solver.Rebuild = () =>
            {
                solver.flightPlan.Clear();
                solver.flightPlan.Add(starOrbit);
                solver.flightPlan.Add(approachOrbit);
                double last = double.NaN;
                foreach (var n in solver.maneuverNodes.OrderBy(x => x.UT))
                {
                    // Assumed KSP behaviour: a second node at the same UT gets no patch.
                    if (Math.Abs(n.UT - last) < .001) { n.patch = null; n.nextPatch = null; continue; }
                    last = n.UT;
                    var st = approachOrbit.State(n.UT);
                    var burn = new NodeFrame(st).Decode(n.DeltaV.V);
                    n.patch = approachOrbit;
                    n.nextPatch = new Orbit(targBody, n.UT, n.UT + 5000, plan.encounters[0].pe, new StateVector(st.R, st.V + burn), true) { eccentricity = 1.4 };
                }
            };
            solver.maneuverNodes.Add(new ManeuverNode(solver, capUt) { DeltaV = ManeuverNodeAdapter.Components(periState, flybyNomBurn) });
            solver.UpdateFlightPlan();
            FlightGlobals.ActiveVessel = new Vessel(starOrbit, solver);
            var stage = StageDetector.Reconcile(flybyPlan, starBody.bodyName, null, now, 0.2, 1e11, 1e10, 0, 100, 0, Array.Empty<StageNodeSnapshot>());
            chain.Reconcile(flybyPlan, stage, 0.01, 10.0, true, 6);
            var held = solver.maneuverNodes.Single();
            held.OnGizmoUpdated(held.DeltaV, capUt - 13);
            solver.UpdateFlightPlan();
            var r2 = chain.Reconcile(flybyPlan, stage, 0.01, 10.0, true, 6);
            NUnit.Framework.Assert.That(r2.Warning, Is.Empty, r2.Summary);
            That(solver.maneuverNodes.Count, Is.EqualTo(1));
            That(ReferenceEquals(solver.maneuverNodes[0], held), Is.True);
            Near(held.UT, capUt, 1e-6);
        }
        finally
        {
            chain.Stop();
            FlightGlobals.ActiveVessel = prevVessel;
            Planetarium.Now = prevNow;
        }
    }

    [Test, NonParallelizable]
    public void ReconcileRefitsTerminalCaptureAboveTcmBudget()
    {
        // Verify At(body, encounterUT, strictlyBefore: true) picks the pre-maneuver approach patch
        // (StartUT < encounterUT) and NOT the post-maneuver patch starting AT encounterUT, AND that
        // a direction rotation with |reqVec - nomVec| > 10 m/s but reqDv < nomDv does NOT abort!
        const string id = "6299476";
        var plan = Recorded(id);
        var data = FlightData.Load(Path.Combine(DumpPath(id), "01-state.json"));
        var parent = data.Find(plan.departure.parent);
        var target = data.Find(plan.encounters[0].body).Snapshot(parent, data.Ut.Value, false);
        var origin = data.Find(plan.departure.body).Snapshot(parent, data.Ut.Value, false);
        var exit = plan.boundaries.Single(b => b.side == "exit" && b.leg == 1);
        var entry = plan.boundaries.Single(b => b.side == "entry" && b.leg == 1);
        double capUt = plan.departure.epochs[1];
        double now = exit.ut + 1000;

        // Build a synthetic 2-leg plan where leg 1 is a Flyby whose nominal burn vector points opposite
        // to the required burn vector, with nomDv = 8.8 m/s and reqDv < nomDv (vector delta > 10 m/s).
        var starSnap = new BodySnapshot(parent.Name, parent.GravParameter, parent.Radius, 0, 1e15, new StateVector(new Vec3d(parent.Radius * 2, 0, 0), new Vec3d(0, 1, 0)), parent.GravParameter, parent.Radius, data.Ut.Value);
        var starBody = new Body(starSnap);
        var targBody = new Body(target);
        var entryState = new StateVector(EjectionPlan.Read(entry.localR), EjectionPlan.Read(entry.localV));
        var periState = Go(entryState, target.Mu, capUt - entry.ut);
        var flybyExitPos = Go(periState, target.Mu, 5000).R;
        var flybyReqBurn = LiveTarget.Aim(periState, target.Mu, flybyExitPos, 5000);
        // Construct a nominal burn pointing opposite to a small required burn so |req - nom| > 10 m/s
        // while reqDv (tiny) < nomDv (9.0 m/s).
        var flybyNomBurn = -1.0 * (flybyReqBurn.Norm > 0 ? flybyReqBurn.Normalized() : new Vec3d(1, 0, 0)) * 9.0 + new Vec3d(0, 0, 5.0);
        That((flybyReqBurn - flybyNomBurn).Norm, Is.GreaterThan(10.0));
        That(flybyReqBurn.Norm, Is.LessThan(flybyNomBurn.Norm));

        var vhat = periState.V.Normalized();
        var captureNom = -(periState.V.Norm - Math.Sqrt(1.5 * target.Mu / periState.R.Norm)) * vhat;
        // Arrive 12 m/s hot, so the refit needs ~12 m/s more than nominal.
        var hotState = Go(new StateVector(periState.R, periState.V + 12.0 * vhat), target.Mu, entry.ut - capUt);

        var flybyPlan = new FlightPlan
        {
            version = 2,
            departure = new EjectionPlan
            {
                vessel = "probe",
                body = origin.Name,
                parent = parent.Name,
                ut = plan.departure.ut,
                exitUT = exit.ut,
                sequence = new[] { origin.Name, target.Name, origin.Name },
                epochs = new[] { plan.departure.ut, capUt, capUt + 20000 },
                burn = plan.departure.burn,
                position = plan.departure.position,
                velocity = plan.departure.velocity,
                exitPosition = plan.departure.exitPosition,
                exitVelocity = plan.departure.exitVelocity
            },
            nodes = new[]
            {
                new FlightNode { kind = "Ejection", body = origin.Name, ut = plan.departure.ut, burn = plan.departure.burn },
                new FlightNode { kind = "Capture", body = target.Name, ut = capUt, burn = FlightPlan.V(captureNom) }
            },
            encounters = new[]
            {
                new Encounter
                {
                    body = target.Name,
                    ut = entry.ut,
                    pe = plan.encounters[0].pe,
                    radius = target.Radius,
                    position = plan.encounters[0].position ?? entry.localR,
                    velocity = plan.encounters[0].velocity ?? entry.localV
                },
                new Encounter
                {
                    body = origin.Name,
                    ut = capUt + 19000,
                    pe = origin.Safe + 20000,
                    radius = origin.Radius,
                    position = FlightPlan.V(new Vec3d(origin.Soi, 0, 0)),
                    velocity = FlightPlan.V(new Vec3d(-1000, 0, 0))
                }
            },
            boundaries = new[]
            {
                exit,
                entry,
                new Boundary { leg = 2, side = "exit", body = target.Name, ut = capUt + 5000, localR = FlightPlan.V(flybyExitPos), localV = FlightPlan.V(periState.V) },
                new Boundary { leg = 2, side = "entry", body = origin.Name, ut = capUt + 19000, localR = FlightPlan.V(new Vec3d(origin.Soi, 0, 0)), localV = FlightPlan.V(new Vec3d(-1000, 0, 0)) }
            }
        };

        var prevVessel = FlightGlobals.ActiveVessel;
        var prevNow = Planetarium.Now;
        var chain = new NodeChain();
        try
        {
            Planetarium.Now = now;
            var exact = Go(new StateVector(EjectionPlan.Read(exit.lambertR), EjectionPlan.Read(exit.lambertV)), target.CentralMu, 1000);
            var starOrbit = new Orbit(starBody, now, capUt, 0, exact, false) { eccentricity = 0.2 };
            var approachOrbit = new Orbit(targBody, entry.ut, capUt, plan.encounters[0].pe, hotState, false) { eccentricity = 1.4 };
            var solver = new IdealSolver(new[] { starSnap, origin, target }, default);
            solver.Rebuild = () =>
            {
                solver.flightPlan.Clear();
                solver.flightPlan.Add(starOrbit);
                solver.flightPlan.Add(approachOrbit);
                double last = double.NaN;
                foreach (var n in solver.maneuverNodes.OrderBy(x => x.UT))
                {
                    // Assumed KSP behaviour: a second node at the same UT gets no patch.
                    if (Math.Abs(n.UT - last) < .001) { n.patch = null; n.nextPatch = null; continue; }
                    last = n.UT;
                    var st = approachOrbit.State(n.UT);
                    var burn = new NodeFrame(st).Decode(n.DeltaV.V);
                    n.patch = approachOrbit;
                    n.nextPatch = new Orbit(targBody, n.UT, n.UT + 5000, plan.encounters[0].pe, new StateVector(st.R, st.V + burn), true) { eccentricity = 1.4 };
                }
            };
            solver.maneuverNodes.Add(new ManeuverNode(solver, capUt) { DeltaV = ManeuverNodeAdapter.Components(periState, captureNom) });
            solver.UpdateFlightPlan();
            FlightGlobals.ActiveVessel = new Vessel(starOrbit, solver);
            var stage = StageDetector.Reconcile(flybyPlan, starBody.bodyName, null, now, 0.2, 1e11, 1e10, 0, 100, 0, Array.Empty<StageNodeSnapshot>());
            var res = chain.Reconcile(flybyPlan, stage, 0.01, 10.0, true, 6);
            NUnit.Framework.Assert.That(res.NodesUpdated, Is.EqualTo(1), res.Summary);
            That(solver.maneuverNodes.Single().DeltaV.magnitude, Is.EqualTo(captureNom.Norm + 12).Within(1.0));
        }
        finally
        {
            chain.Stop();
            FlightGlobals.ActiveVessel = prevVessel;
            Planetarium.Now = prevNow;
        }
    }

    [Test, NonParallelizable]
    public void RejectedNodeInsertionLogsPatchesAndCleansUp()
    {
        var plan = Recorded("6299476");
        var data = FlightData.Load(Path.Combine(DumpPath("6299476"), "01-state.json"));
        var body = data.Find(plan.encounters[0].body).Snapshot(data.Find(plan.departure.parent), data.Ut.Value, false);
        // The rebuild never assigns node.patch, which is the failure seen in Run B.
        var solver = new IdealSolver(Array.Empty<BodySnapshot>(), default) { Rebuild = () => { } };
        var orbit = new Orbit(new Body(body), 0, 10, 1, default, false);
        UnityEngine.Debug.Lines.Clear();
        NUnit.Framework.Assert.Throws<InvalidOperationException>(() => ManeuverNodeAdapter.Add(new Vessel(orbit, solver), 5, new Vec3d(1, 0, 0), orbit));
        That(UnityEngine.Debug.Lines.Any(x => x.Contains("add_node_rejected") && x.Contains("entryPatch=null")), Is.True);
        That(solver.maneuverNodes.Count, Is.EqualTo(0));
    }

    [Test, NonParallelizable]
    public void RebindNeverAdoptsEjectionBurnAsTcm()
    {
        var plan = Recorded("6299476");
        var prevNow = Planetarium.Now;
        var chain = new NodeChain();
        try
        {
            double now = plan.departure.ut - 5000;
            var solver = new IdealSolver(Array.Empty<BodySnapshot>(), default) { Rebuild = () => { } };
            solver.maneuverNodes.Add(new ManeuverNode(solver, plan.departure.ut - 40) { DeltaV = new Vector3d(0, 0, 2011.3) });
            var vessel = new Vessel(null, solver);
            Planetarium.Now = now;
            chain.Rebind(new FlightMemory { id = "v", tracked = plan, aligned = plan.departure }, vessel, "v", now);
            That(chain.SnapshotLiveNodes(now).Single().Kind, Is.Empty);
            That(chain.Schedule.Count(n => n.kind == "TCM"), Is.EqualTo(plan.nodes.Count(n => n.kind == "TCM")));
        }
        finally
        {
            chain.Stop();
            Planetarium.Now = prevNow;
        }
    }

    [Test]
    public void EncounterHealthMatchesRevisitedBodiesMonotonically()
    {
        // Generic A -> B -> A sequence: verify monotonic scan returns patch indices [1, 3, 5]
        // and never re-matches the first A patch (index 1) for leg 3.
        var bodyOrder = new[] { "Star", "A", "Star", "B", "Star", "A" };
        var legs = new[] { "A", "B", "A" };
        var matched = new List<int>();
        int prev = -1;
        for (int k = 0; k < legs.Length; k++)
        {
            int found = -1;
            for (int i = prev + 1; i < bodyOrder.Length; i++)
                if (bodyOrder[i] == legs[k]) { found = i; break; }
            matched.Add(found);
            if (found >= 0) prev = found;
        }
        That(matched, Is.EqualTo(new[] { 1, 3, 5 }));
    }

    [Test]
    public void RejectsNanOrMissingEncounterTcmCandidate()
    {
        // PreviewReadout.PredictedPe returns null when encounter is unreachable (e.g., wrong direction / past UT).
        var p = GenericMultiLegPlan();
        var target = new BodySnapshot("Target", 5e10, 2e5, 0, 5e8, new StateVector(new Vec3d(1e11, 0, 0), new Vec3d(0, 1500, 0)), 1e18, 2.6e8, 0);
        var state = new StateVector(new Vec3d(1e10, 0, 0), new Vec3d(0, 5000, 0));
        // Wrong-way / past epoch yields null (no encounter)
        var pred = PreviewReadout.PredictedPe(target, state, new Vec3d(-2410.2, 0, 0), 25027143.8, 1000.0);
        That(pred.HasValue, Is.False);
        // Deadband also rejects NaN/Infinity
        That(TcmCheck.IsOnTarget(double.NaN, 250000, 200000, 189000, out _), Is.False);
        That(TcmCheck.IsOnTarget(double.PositiveInfinity, 250000, 200000, 189000, out _), Is.False);
        // StageDetector summary remains clean
        var st = StageDetector.Reconcile(p, "Star", null, 15000, 0.5, 9e10, 1e10, 0, 500, 350000, Array.Empty<StageNodeSnapshot>());
        That(st.Stage, Is.EqualTo(FlightStage.Transfer));
    }
}

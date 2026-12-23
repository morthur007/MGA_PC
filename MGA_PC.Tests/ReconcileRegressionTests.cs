// SPDX-License-Identifier: MPL-2.0
using MGA_PC.Cli;
using MGA_PC.KSP;
using NUnit.Framework;
using System.Collections;
using System.Reflection;
using UnityEngine;

namespace MGA_PC;
public partial class Cases
{
    static void Require(bool ok, string why) => Assert.That(ok, Is.True, why);
    const double ReloadTurn = 174.8093 * Math.PI / 180;

    static BodySnapshot TurnBody(BodySnapshot b, Func<Vec3d, Vec3d> turn) => new BodySnapshot(b.Name, b.Mu, b.Radius,
        b.Atmosphere, b.Soi, new StateVector(turn(b.Epoch.R), turn(b.Epoch.V)), b.CentralMu, b.CentralRadius,
        b.ReferenceUT, b.TerrainRadius);

    // Real Reconcile on a heliocentric coast 2 m/s off, with the live world turned by `turn`.
    static (ManeuverNode tcm, FlightPlan plan, int nodes, string error) CoastReconcile(Func<Vec3d, Vec3d> turn, bool past = false, float throttle = 0)
    {
        const string id = "6299476";
        var plan = Recorded(id);
        var data = FlightData.Load(Path.Combine(DumpPath(id), "01-state.json"));
        var parent = data.Find(plan.departure.parent);
        var target = data.Find(plan.encounters[0].body).Snapshot(parent, data.Ut.Value, false);
        var origin = data.Find(plan.departure.body).Snapshot(parent, data.Ut.Value, false);
        var exit = plan.boundaries.Single(b => b.side == "exit" && b.leg == 1);
        double now = exit.ut + 1000;
        var coast = Go(new StateVector(EjectionPlan.Read(exit.lambertR), EjectionPlan.Read(exit.lambertV)), target.CentralMu, 1000);
        var live = new StateVector(turn(coast.R), turn(coast.V + new Vec3d(2.0, 0, 0)));

        var prevVessel = FlightGlobals.ActiveVessel;
        var prevNow = Planetarium.Now;
        var chain = new NodeChain();
        try
        {
            var star = new BodySnapshot(parent.Name, parent.GravParameter, parent.Radius, 0, 1e15,
                new StateVector(new Vec3d(parent.Radius * 2, 0, 0), new Vec3d(0, 1, 0)), parent.GravParameter, parent.Radius, data.Ut.Value);
            var starBody = new Body(star);
            Planetarium.Now = now;
            var orbit = new Orbit(starBody, now, plan.departure.epochs[1], 0, live, false) { eccentricity = 0.2 };
            var solver = new IdealSolver(new[] { star, TurnBody(origin, turn), TurnBody(target, turn) }, default);
            solver.Rebuild = () =>
            {
                solver.flightPlan.Add(orbit);
                foreach (var n in solver.maneuverNodes.OrderBy(x => x.UT))
                {
                    if (n.UT < now) continue;
                    var pre = orbit.State(n.UT);
                    n.patch = orbit;
                    n.nextPatch = new Orbit(starBody, n.UT, plan.departure.epochs[1], 0,
                        new StateVector(pre.R, pre.V + new NodeFrame(pre).Decode(n.DeltaV.V)), true) { eccentricity = 0.2 };
                    solver.flightPlan.Add(n.nextPatch);
                }
            };
            if (past)
                solver.maneuverNodes.Add(new ManeuverNode(solver, now - 215) { DeltaV = new Vector3d(0, 0, 5.2381) });
            solver.UpdateFlightPlan();
            var vessel = new Vessel(orbit, solver);
            vessel.ctrlState.mainThrottle = throttle;
            FlightGlobals.ActiveVessel = vessel;
            var stage = new StageReport { Stage = FlightStage.Transfer, LegIndex = 1 };
            try
            {
                chain.Reconcile(plan, stage, 0.01, 10.0, true, 6);
            }
            catch (InvalidOperationException e)
            {
                return (null, plan, solver.maneuverNodes.Count, e.Message);
            }
            var tcm = solver.maneuverNodes.Single(n => n.UT > now);
            // A second pass must not turn an already aligned plan again.
            var boundary = plan.boundaries[1].primaryR.ToArray();
            chain.Reconcile(plan, stage, 0.01, 10.0, true, 6);
            That(plan.boundaries[1].primaryR, Is.EqualTo(boundary));
            return (tcm, plan, solver.maneuverNodes.Count, null);
        }
        finally
        {
            chain.Stop();
            FlightGlobals.ActiveVessel = prevVessel;
            Planetarium.Now = prevNow;
        }
    }

    [Test, NonParallelizable]
    public void RotatedFrameAfterReloadGivesTheSameBurn()
    {
        var same = CoastReconcile(v => v);
        Debug.Lines.Clear();
        var turned = CoastReconcile(v => FrameAlignment.Turn(v, ReloadTurn));
        That(turned.error, Is.Null);
        That(turned.tcm.UT, Is.EqualTo(same.tcm.UT).Within(1e-3));
        // Node components are local, so they must not depend on the inertial axes.
        That((turned.tcm.DeltaV - same.tcm.DeltaV).magnitude, Is.LessThan(1e-4));
        That(Debug.Lines.Any(l => l.Contains("frame_align angleDeg=174.8093")), Is.True);
        That(Debug.Lines.Where(l => l.Contains("frame_check")).All(l => l.Contains("angleDeg=0.0000")), Is.True);
    }

    [Test, NonParallelizable]
    public void UnexplainedFrameMismatchLeavesNodesAlone()
    {
        // A tilt is not a turn about the pole.
        Vec3d Tilt(Vec3d v) => new Vec3d(v.X, v.Y * Math.Cos(.3) - v.Z * Math.Sin(.3), v.Y * Math.Sin(.3) + v.Z * Math.Cos(.3));
        var result = CoastReconcile(Tilt, past: true);
        That(result.error, Does.Contain("nodes left unchanged"));
        That(result.nodes, Is.EqualTo(1));
    }

    [Test, NonParallelizable]
    public void PastNodeIsRemovedUnlessTheEngineIsRunning()
    {
        That(CoastReconcile(v => v, past: true).nodes, Is.EqualTo(1));
        That(CoastReconcile(v => v, past: true, throttle: 1).nodes, Is.EqualTo(2));
    }

    [Test]
    public void TurningAPlanCoversEveryStoredVector()
    {
        var original = Recorded("7075682");
        var plan = Recorded("7075682");
        FrameAlignment.TurnInPlace(plan, 1.0);
        var before = Vectors(original).ToArray();
        var after = Vectors(plan).ToArray();
        That(after.Length, Is.EqualTo(before.Length));
        for (int i = 0; i < before.Length; i++)
        {
            var v = new Vec3d(before[i].v[0], before[i].v[1], before[i].v[2]);
            var w = new Vec3d(after[i].v[0], after[i].v[1], after[i].v[2]);
            Require((w - FrameAlignment.Turn(v, 1.0)).Norm <= 1e-9 * v.Norm, before[i].path);
        }

        // Every three-number array is a vector, except these scalar lists.
        static IEnumerable<(string path, double[] v)> Vectors(object o, string path = "plan")
        {
            if (o is double[] d)
            {
                if (d.Length == 3 && !(path.EndsWith(".epochs") || path.EndsWith(".seed") || path.EndsWith(".altitudes")))
                    yield return (path, d);
            }
            else if (o is IEnumerable list && o is not string)
            {
                int i = 0;
                foreach (var item in list)
                    foreach (var x in Vectors(item, path + "[" + i++ + "]")) yield return x;
            }
            else if (o != null && o.GetType().IsClass && o is not string)
                foreach (var f in o.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public))
                    foreach (var x in Vectors(f.GetValue(o), path + "." + f.Name)) yield return x;
        }
    }

    // postStart: how far the post-burn patch starts from the node time (rounding in the game).
    [TestCase(0.0)]
    [TestCase(-1e-7)]
    [NonParallelizable]
    public void MoonAimKeepsItsBurnWhenItsOwnNodeIsLive(double postStart)
    {
        const string id = "8950105"; // the reported Karen mission, nominal aim 3.964 m/s
        var plan = Recorded(id);
        var brake = plan.Brake;
        var aim = plan.nodes.Single(n => n.kind == "MoonAim");
        var data = FlightData.Load(Path.Combine(DumpPath(id), "01-state.json"));
        var planet = data.Find(brake.Planet);
        var target = planet.Snapshot(data.Find(planet.Parent), data.Ut.Value, false);
        var moon = data.Find(brake.Moon).Snapshot(planet, data.Ut.Value, false);
        var edge = plan.boundaries.Last();
        double now = brake.AimUT - 1000;
        var start = Go(new StateVector(EjectionPlan.Read(edge.localR), EjectionPlan.Read(edge.localV)), target.Mu, now - edge.ut);

        var prevVessel = FlightGlobals.ActiveVessel;
        var prevNow = Planetarium.Now;
        var chain = new NodeChain();
        try
        {
            Planetarium.Now = now;
            var body = new Body(target);
            var solver = new IdealSolver(new[] { target, moon }, default);
            var pre = new Orbit(body, now, brake.AimUT, 0, start, false) { patchEndTransition = MGA_PC.KSP.Orbit.PatchTransitionType.MANEUVER };
            var at = pre.State(brake.AimUT);
            var burn = ManeuverNodeAdapter.Components(at, EjectionPlan.Read(aim.burn));
            var node = new ManeuverNode(solver, brake.AimUT) { DeltaV = burn };
            solver.maneuverNodes.Add(node);
            solver.Rebuild = () =>
            {
                solver.flightPlan.Add(pre);
                node.patch = pre;
                var state = pre.State(node.UT);
                node.nextPatch = new Orbit(body, node.UT + postStart, brake.PeUT, 0,
                    new StateVector(state.R, state.V + new NodeFrame(state).Decode(node.DeltaV.V)), true);
                solver.flightPlan.Add(node.nextPatch);
            };
            solver.UpdateFlightPlan();
            FlightGlobals.ActiveVessel = new Vessel(pre, solver);
            var stage = new StageReport { Stage = FlightStage.TargetSoi, Phase = "inbound", LegIndex = plan.encounters.Length };
            Debug.Lines.Clear();
            chain.Reconcile(plan, stage, 0.01, 10.0, true, 6);
            Require(Debug.Lines.Any(l => l.Contains("reconcile set kind=MoonAim")), string.Join("\n", Debug.Lines));
            double nominal = EjectionPlan.Read(aim.burn).Norm;
            That(node.DeltaV.magnitude, Is.EqualTo(nominal).Within(0.1));
        }
        finally
        {
            chain.Stop();
            FlightGlobals.ActiveVessel = prevVessel;
            Planetarium.Now = prevNow;
        }
    }

    // The live Circularize node ends the capture arc slightly before the recomputed time.
    [TestCase(0.5)]
    [TestCase(40)]
    [NonParallelizable]
    public void CircularizeIsNotInterruptedByItsOwnNode(double early)
    {
        const double mu = 5.1844895008e10, r = 339000, now = 1000;
        double capture = now + 100, half = MGA_PC.Search.Arrival.HalfPeriod(mu, r, r);
        var at = new StateVector(new Vec3d(r, 0, 0), new Vec3d(0, Math.Sqrt(mu / r) - 8e-5, 0));
        var plan = GenericMultiLegPlan();
        plan.parkingRadius = plan.captureApo = r;
        plan.arrivalMu = mu;
        plan.departure.sequence = new[] { "Origin", "Plock" };
        plan.departure.epochs = new[] { 0d, capture };
        plan.encounters = new[] { new Encounter { body = "Plock", ut = capture, pe = r, radius = 189000 } };
        plan.boundaries = new[]
        {
            new Boundary { body = "Origin", side = "exit", leg = 1 },
            new Boundary { body = "Plock", side = "entry", leg = 1, ut = now }
        };
        var burn = FlightPlan.V(new Vec3d(0, 1e-4, 0));
        plan.nodes = new[]
        {
            new FlightNode { kind = "Capture", body = "Plock", ut = capture, burn = burn },
            new FlightNode { kind = "Circularize", body = "Plock", ut = capture + half - early, burn = burn }
        };

        var prevVessel = FlightGlobals.ActiveVessel;
        var prevNow = Planetarium.Now;
        var chain = new NodeChain();
        try
        {
            Planetarium.Now = now;
            var body = new Body(new BodySnapshot("Plock", mu, 189000, 0, 1e9, new StateVector(new Vec3d(3e9, 0, 0), new Vec3d(0, 100, 0)), mu * 1e6, 2e8, now));
            var solver = new IdealSolver(new[] { body.Data }, default);
            var first = new ManeuverNode(solver, capture) { DeltaV = new Vector3d(0, 0, 1e-4) };
            var second = new ManeuverNode(solver, capture + half - early) { DeltaV = new Vector3d(0, 0, 1e-4) };
            solver.maneuverNodes.Add(first);
            solver.maneuverNodes.Add(second);
            Orbit incoming = new Orbit(body, now, capture, r, Go(at, mu, now - capture), false) { eccentricity = 0 };
            solver.Rebuild = () =>
            {
                solver.flightPlan.Add(incoming);
                var current = incoming;
                foreach (var n in solver.maneuverNodes.OrderBy(x => x.UT))
                {
                    var next = solver.maneuverNodes.OrderBy(x => x.UT).FirstOrDefault(x => x.UT > n.UT);
                    var state = current.State(n.UT);
                    n.patch = current;
                    current = new Orbit(body, n.UT, next?.UT ?? n.UT + 4 * half, r,
                        new StateVector(state.R, state.V + new NodeFrame(state).Decode(n.DeltaV.V)), true)
                        { eccentricity = 0, patchEndTransition = next == null ? MGA_PC.KSP.Orbit.PatchTransitionType.FINAL : MGA_PC.KSP.Orbit.PatchTransitionType.MANEUVER };
                    n.nextPatch = current;
                    solver.flightPlan.Add(current);
                }
            };
            solver.UpdateFlightPlan();
            FlightGlobals.ActiveVessel = new Vessel(incoming, solver);
            var stage = new StageReport { Stage = FlightStage.TargetSoi, Phase = "awaiting_circularization", LegIndex = 1 };
            Debug.Lines.Clear();
            var result = chain.Reconcile(plan, stage, 0.01, 10.0, true, 6);
            Require(!Debug.Lines.Any(l => l.Contains("circularize_skipped")), string.Join("\n", Debug.Lines));
            That(result.NodesUpdated, Is.EqualTo(1));
            That(solver.maneuverNodes.Count, Is.EqualTo(2));
            That(solver.maneuverNodes.Max(n => n.UT), Is.EqualTo(capture + half).Within(.01));
        }
        finally
        {
            chain.Stop();
            FlightGlobals.ActiveVessel = prevVessel;
            Planetarium.Now = prevNow;
        }
    }
}

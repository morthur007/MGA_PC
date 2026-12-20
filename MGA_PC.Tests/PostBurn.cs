// SPDX-License-Identifier: MPL-2.0
using System.Text.Json;
using NUnit.Framework;
using MGA_PC.KSP;
using MGA_PC.Cli;
namespace MGA_PC;
public partial class Cases
{
    [Test]
    public void B3RebuildPrecedesInsertion()
    {
        JsonElement Read(string id, string file) => JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Path.Combine(DumpPath(id), file + ".json")));
        var initial = Read("4337431", "01-state");
        var state = initial.GetProperty("vessel").GetProperty("orbit").GetProperty("state");
        var tick = Read("5200611", "02-plan").GetProperty("lastInsertion");
        That(tick.GetProperty("ut").GetDouble(), Is.EqualTo(initial.GetProperty("ut").GetDouble()));
        foreach (var axis in new[] { "r", "v" })
            That(tick.GetProperty("before" + axis.ToUpperInvariant()).Deserialize<double[]>(), Is.EqualTo(state.GetProperty(axis).Deserialize<double[]>()));
        Near(Read("4337431", "04-ksp-patches")[3].GetProperty("PeR").GetDouble(), 799998.41925, .00001);
        Near(tick.GetProperty("before")[2].GetProperty("pe").GetDouble(), 800011.06934, .00001);
        That(tick.GetProperty("before").GetRawText(), Is.EqualTo(tick.GetProperty("after").GetRawText()));
    }
    [TestCase("4656514", 2, 5, -.00117)]
    [TestCase("8400670", 2, 5, -.00091)]
    [TestCase("4723670", 4, 11, -.0111)]
    public void RecordedRetooled(string id, int nodes, int patches, double firstPe)
    {
        JsonElement Read(string file) => JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Path.Combine(DumpPath(id), file + ".json")));
        var o = Read("04-ksp-patches");
        var plan = Read("02-plan").GetProperty("plan");
        That(o.GetArrayLength(), Is.EqualTo(patches));
        That(Read("03-ksp-nodes").GetArrayLength(), Is.EqualTo(nodes));
        That(plan.GetProperty("gateCResidual").GetDouble(), Is.LessThan(1e-9));
        Near(o[3].GetProperty("PeR").GetDouble() - plan.GetProperty("encounters")[0].GetProperty("pe").GetDouble(), firstPe, .0001);
    }

    [Test]
    public void WarpFallback()
    {
        var w = new WarpSession();
        var rates = new List<int>();
        w.Begin("sem 5x", rates.Add);
        That(w.Ready(false, false), Is.True);
        w.Finish(false, false, rates.Add);
        That(rates.Count, Is.EqualTo(0));
        w.Begin(null, rates.Add);
        That(w.Ready(false, true), Is.False);
        That(w.Ready(true, true), Is.False);
        That(w.Ready(true, true), Is.True);
        w.Finish(true, false, rates.Add);
        That(rates, Is.EqualTo(new[] { 1, 0 }));
        w.Begin(null, rates.Add);
        w.Finish(true, true, rates.Add);
        That(rates, Is.EqualTo(new[] { 1, 0, 1 }));
    }
    [TestCase(.5, 0)]
    [TestCase(3, 0)]
    [TestCase(.5, 1)]
    [TestCase(3, 1)]
    [TestCase(.5, 2)]
    [TestCase(3, 2)]
    [TestCase(3, 3)]
    [NonParallelizable]
    public void PostBurnEve(double error, int remove)
    {
        var dir = DumpPath("8400670");
        var data = FlightData.Load(Path.Combine(dir, "01-state.json"));
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "02-plan.json")));
        var plan = doc.RootElement.GetProperty("plan").Deserialize<FlightPlan>(PlanWriter.Options);
        var dep = plan.departure;
        var seq = dep.sequence.Select(name => data.Find(name).Snapshot(data.Find(dep.parent), data.Ut.Value, false)).ToArray();
        var solver = new IdealSolver(seq, null);
        var k = new Body(seq[0]);
        var eve = new Body(seq[1]);
        double mu = seq[0].CentralMu, epoch = data.Ut.Value;
        var sun = new Body(new BodySnapshot(dep.parent, mu, seq[0].CentralRadius, 0, 1e14, seq[0].Epoch, mu, seq[0].CentralRadius));
        var before = new StateVector(EjectionPlan.Read(dep.position), EjectionPlan.Read(dep.velocity));
        var parking = new Orbit(k, dep.ut, dep.ut, 0, before);
        var chain = new NodeChain();
        var previous = FlightGlobals.ActiveVessel;
        bool spent = false;
        double pe = 0;
        // Rebuild from the executed burn independently of the pending maneuver list.
        // Find both SOI crossings by propagation, never by snapping to plan boundaries.
        solver.Rebuild = () =>
        {
            var arcs = solver.flightPlan;
            var nodes = solver.maneuverNodes;
            var burn = nodes.FirstOrDefault(n => n.UT == dep.ut);
            if (!spent)
            {
                arcs.Add(parking);
                burn.patch = parking;
            }
            Vec3d impulse = spent ? EjectionPlan.Read(dep.burn) + new Vec3d(0, 0, error) : new NodeFrame(before).Decode(burn.DeltaV.V);
            var escape = new StateVector(before.R, before.V + impulse);
            if (!spent && impulse.Norm == 0)
                return;
            double Cross(double lo, double hi, Func<double, bool> passed)
            {
                for (int i = 0; i < 55; i++)
                {
                    double t = (lo + hi) / 2;
                    if (passed(t))
                        hi = t;
                    else
                        lo = t;
                }
                return hi;
            }
            double t0 = Cross(dep.ut, dep.exitUT + 10000, t => Go(escape, k.gravParameter, t - dep.ut).R.Norm > seq[0].Soi);
            var outbound = new Orbit(k, dep.ut, t0, before.R.Norm, escape, true);
            arcs.Add(outbound);
            if (!spent)
                burn.nextPatch = outbound;
            var x = outbound.State(t0);
            var b = seq[0].At(t0 - epoch);
            var solar = new StateVector(x.R + b.R, x.V + b.V);
            var mid = nodes.FirstOrDefault(n => n.UT > t0 && n.UT < plan.encounters[0].ut);
            if (mid != null)
            {
                mid.patch = new Orbit(sun, t0, mid.UT, 0, solar);
                arcs.Add(mid.patch);
                var m = mid.patch.State(mid.UT);
                solar = new StateVector(m.R, m.V + new NodeFrame(m).Decode(mid.DeltaV.V));
                t0 = mid.UT;
            }
            StateVector Local(double t)
            {
                var r = Go(solar, mu, t - t0);
                var planet = seq[1].At(t - epoch);
                return new StateVector(r.R - planet.R, r.V - planet.V);
            }
            double arrival = dep.epochs[1];
            double tin = Cross(t0, arrival, t => Local(t).R.Norm < seq[1].Soi);
            var coast = new Orbit(sun, t0, tin, 0, solar, mid != null);
            if (mid != null)
                mid.nextPatch = coast;
            arcs.Add(coast);
            var entry = Local(tin);
            if (entry.R.Norm > seq[1].Soi + 1)
                return;
            var h = entry.R.Cross(entry.V);
            pe = h.NormSq / eve.gravParameter / (1 + (entry.V.Cross(h) / eve.gravParameter - entry.R.Normalized()).Norm);
            var approach = new Orbit(eve, tin, arrival, pe, entry);
            arcs.Add(approach);
            var cap = nodes.FirstOrDefault(n => n.UT == arrival);
            if (cap == null)
                return;
            cap.patch = approach;
            var e = approach.State(arrival);
            cap.nextPatch = new Orbit(eve, arrival, arrival + 10, pe, new StateVector(e.R, e.V + new NodeFrame(e).Decode(cap.DeltaV.V)), true);
            arcs.Add(cap.nextPatch);
        };
        try
        {
            FlightGlobals.ActiveVessel = new Vessel(parking, solver);
            Planetarium.Now = epoch;
            chain.Apply(plan, true, false, .01);
            ManualEjection.OnExit(dep.exitUT, new StateVector(EjectionPlan.Read(dep.exitPosition), EjectionPlan.Read(dep.exitVelocity)));
            for (int i = 0; i < 12; i++)
                chain.Tick();
            Assert.That(solver.maneuverNodes.Count, Is.EqualTo(2), chain.Status);
            if (remove == 1)
            {
                var ui = new FlightMemory { id = "flight-1", results = new[] { plan }, summaries = new[] { "Kerbin → Eve" }, keep = true, max = "10" };
                chain.Snapshot(ui, epoch);
                var scenario = new FlightScenario();
                scenario.OnLoad(new ConfigNode());
                FlightScenario.Read = () => ui;
                var save = new ConfigNode();
                scenario.OnSave(save);
                FlightScenario.Read = null;
                That(chain.Active(plan), Is.True);
                That(ui.results[0], Is.SameAs(plan));
                That(solver.maneuverNodes.Count, Is.EqualTo(2));
                var loaded = new FlightScenario();
                loaded.OnLoad(save);
                That(loaded.Store.Find("other"), Is.Null);
                var savedUI = loaded.Store.Find(ui.id);
                That(savedUI.keep, Is.True);
                That(savedUI.summaries[0], Is.EqualTo(ui.summaries[0]));
                That(savedUI.steps.Length, Is.EqualTo(2));
                foreach (var node in solver.maneuverNodes.ToArray())
                {
                    solver.maneuverNodes.Remove(node);
                    solver.maneuverNodes.Add(new ManeuverNode(solver, node.UT) { DeltaV = node.DeltaV });
                }
                solver.UpdateFlightPlan();
                chain.Stop();
                chain = new NodeChain();
                plan = savedUI.tracked;
                chain.Rebind(savedUI, FlightGlobals.ActiveVessel, ui.id, epoch);
                That(chain.Active(plan), Is.True);
            }
            spent = true;
            Planetarium.Now = dep.ut + 120;
            if (remove == 3)
                chain.BeforeClear();
            solver.maneuverNodes.RemoveRange(0, Math.Min(2, remove));
            solver.UpdateFlightPlan();
            if (remove == 0)
            {
                var live = solver.maneuverNodes[1];
                var saved = live.DeltaV;
                live.DeltaV = new Vector3d(0, 0, 0);
                var edited = Assert.Throws<InvalidOperationException>(() => chain.Adjust(plan, .01));
                That(edited.Message, Does.Contain("editado kind=Capture nodeUT=").And.Contain("nowUT=").And.Contain("dvDiffMps="));
                live.DeltaV = saved;
                solver.maneuverNodes.Add(new ManeuverNode(solver, dep.ut + 500));
                var foreign = Assert.Throws<InvalidOperationException>(() => chain.Adjust(plan, .01));
                That(foreign.Message, Does.Contain("externo kind=unknown"));
                solver.maneuverNodes.RemoveAt(2);
            }
            chain.Adjust(plan, .01);
            Console.WriteLine($"D1 error={error} remove={remove} dPe={pe - plan.encounters[0].pe:G8} {chain.Status}");
            Assert.That(chain.Schedule.Select(n => n.kind), Is.EqualTo(new[] { "TCM", "Capture" }), chain.Status);
            Near(pe, plan.encounters[0].pe, 1);
            var handles = solver.maneuverNodes.ToArray();
            for (int i = 0; i < 6; i++)
                chain.Tick();
            chain.Adjust(plan, .01);
            That(solver.maneuverNodes, Is.EqualTo(handles));
            Near(pe, plan.encounters[0].pe, 1);
            var capture = solver.maneuverNodes.Single(n => n.UT == dep.epochs[1]);
            var final = capture.nextPatch.Initial;
            That(final.V.NormSq, Is.LessThan(2 * eve.gravParameter / final.R.Norm));
        }
        finally { Planetarium.Now = 0; FlightGlobals.ActiveVessel = previous; chain.Stop(); }
    }
}

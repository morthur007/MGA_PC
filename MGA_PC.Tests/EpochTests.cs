// SPDX-License-Identifier: MPL-2.0
using System.Text.Json;
using MGA_PC.Cli;
using MGA_PC.Search;
using NUnit.Framework;

namespace MGA_PC;
public partial class Cases
{
    const double LateEpoch = 1e9;
    // At 1e9 s one ULP is ~0.12 us. Allow eight ULPs for repeated UT
    // additions/subtractions. The velocity bound matches node readback
    // precision (0.1 mm/s), 100 times tighter than the default refiner gate.
    const double EpochSeconds = 1e-6, EpochVelocity = 1e-4;

    static BodySnapshot AtEpoch(BodySnapshot b, double epoch) =>
        new(b.Name, b.Mu, b.Radius, b.Atmosphere, b.Soi, b.Epoch,
            b.CentralMu, b.CentralRadius, epoch, b.TerrainRadius);

    [Test]
    public void EpochInvariantRefinement()
    {
        var ship = Real("snapshot").Vessel.Orbit.State.State();
        var stock = StockCatalog();
        FlightPlan Refine(double epoch)
        {
            var catalog = stock.Select(b => AtEpoch(b, epoch)).ToArray();
            var seq = new[] { "Kerbin", "Eve", "Kerbin", "Duna" }
                .Select(name => catalog.Single(b => b.Name == name)).ToArray();
            var problem = new MgaProblem(seq, 9e7, altitudeMeters: seq.Select(b => b.Atmosphere + 10000).ToArray(), vessel: ship);
            var seed = new[] { 12743084.370823015, 2248789.0815001996, 6473549.486826616, 6841399.517122129 };
            var path = TrajectoryRefiner.Refine(problem, seed, catalog: catalog, windowSeconds: 3000);
            That(path.Status, Is.EqualTo(SolverStatus.Success));
            return FlightPlan.Build(seq, path, "epoch", "Sun");
        }
        var a = Refine(0);
        var b = Refine(LateEpoch);
        That(b.nodes.Select(n => n.kind), Is.EqualTo(a.nodes.Select(n => n.kind)));
        Near(a.departure.total, b.departure.total, EpochVelocity);
        for (int i = 0; i < a.nodes.Length; i++)
        {
            Near(a.nodes[i].ut, b.nodes[i].ut - LateEpoch, EpochSeconds);
            Check(EjectionPlan.Read(a.nodes[i].burn), EjectionPlan.Read(b.nodes[i].burn), EpochVelocity);
        }
    }

    [Test]
    public void EpochInvariantMoonBrake()
    {
        BrakePlan Solve(double epoch)
        {
            var job = LunarBatch(1, 1);
            var p = job.Results.Single().Plan;
            double Shift(double ut) => epoch + (ut - job.To.ReferenceUT);
            p.departure.epochs = p.departure.epochs.Select(Shift).ToArray();
            foreach (var edge in p.boundaries) edge.ut = Shift(edge.ut);
            var moons = job.Tree.Children(job.To.Name).Select(m => AtEpoch(m, epoch)).ToArray();
            var result = MoonBrake.Solve(p, AtEpoch(job.To, epoch), moons, job.Margin, autoMargin: true);
            That(result, Is.Not.Null);
            return result;
        }
        var a = Solve(0);
        var b = Solve(LateEpoch);
        That(b.Moon, Is.EqualTo(a.Moon));
        That(b.Ballistic, Is.EqualTo(a.Ballistic));
        Near(a.AimUT, b.AimUT - LateEpoch, EpochSeconds);
        Near(a.EntryUT, b.EntryUT - LateEpoch, EpochSeconds);
        // The hyperbolic passage and return propagate entry roundoff through
        // two further arcs. Use the 1 ms maneuver-time matching threshold.
        Near(a.MoonPeUT, b.MoonPeUT - LateEpoch, .001);
        Near(a.ExitUT, b.ExitUT - LateEpoch, .001);
        Near(a.PeUT, b.PeUT - LateEpoch, .001);
        Check(EjectionPlan.Read(a.Aim), EjectionPlan.Read(b.Aim), EpochVelocity);
        Check(EjectionPlan.Read(a.Burn), EjectionPlan.Read(b.Burn), EpochVelocity);
        Near(a.MoonAssistedEllipticalCaptureDv, b.MoonAssistedEllipticalCaptureDv, EpochVelocity);
    }

    [Test]
    public void EpochInvariantTCM()
    {
        const string id = "9632430";
        var dir = DumpPath(id);
        var data = FlightData.Load(Path.Combine(dir, "01-state.json"));
        var patch = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Path.Combine(dir, "04-ksp-patches.json")))[5];
        var solar = patch.GetProperty("start").Deserialize<Cartesian>(new JsonSerializerOptions { PropertyNameCaseInsensitive = true }).State();
        var body = data.Find("Kerbin").Snapshot(data.Find("Sun"), data.Ut.Value, false);
        (double time, Vec3d burn) Select(double epoch)
        {
            double Shift(double ut) => epoch + (ut - data.Ut.Value);
            double start = Shift(patch.GetProperty("StartUT").GetDouble());
            var plan = Recorded(id);
            var entry = plan.boundaries[3];
            entry.ut = Shift(entry.ut);
            double flyby = Shift(plan.nodes[2].ut);
            Vec3d? Aim(double t) => LiveTarget.AimEncounter(Go(solar, body.CentralMu, t - start),
                body.CentralMu, t, entry, body.Mu, flyby);
            bool ok = CourseCorrection.Select(start + 10000, start, entry.ut, 10, 0, Aim, out var time, out var dv, out var why);
            Assert.That(ok, Is.True, why);
            return (time - epoch, dv);
        }
        var a = Select(0);
        var b = Select(LateEpoch);
        Near(a.time, b.time, EpochSeconds);
        Check(a.burn, b.burn, EpochVelocity);
    }
}

// SPDX-License-Identifier: MPL-2.0
using NUnit.Framework;
using MGA_PC.Cli;
using System.Text.Json;
namespace MGA_PC;
public partial class Cases
{
    [Test]
    public void SignedAxesFromRetooledLog()
    {
        int mask = 0;
        foreach (var line in File.ReadLines(Path.Combine(AppContext.BaseDirectory, "examples", "diagnose-1.13.0.jsonl")))
        {
            using var json = JsonDocument.Parse(line);
            var root = json.RootElement;
            Vec3d Read(string name) => EjectionPlan.Read(root.GetProperty(name).Deserialize<double[]>());
            var actual = CoordinateFrame.Xzy(Read("GetBurnVector"));
            var expected = Read("expectedRH");
            Near(actual.Norm, 1, 1e-9);
            Check(actual, Read("readRH"));
            Check(actual, expected, 1e-9);
            Near((actual - expected).Norm, root.GetProperty("errorMps").GetDouble(), 1e-18);
            mask |= 1 << root.GetProperty("axis").GetInt32();
        }
        Near(mask, 7);
    }
    [Test]
    public void PlanRoundTripAndGuards()
    {
        var catalog = StockCatalog();
        var b = new[] { "Kerbin", "Duna" }.Select(n => catalog.Single(c => c.Name == n)).ToArray();
        var ship = Real("snapshot").Vessel;
        var p = new MgaProblem(b, vessel: ship.Orbit.State.State());
        var t = TrajectoryRefiner.Refine(p, DifferentialEvolution.Optimize(p, 42).X, catalog: catalog);
        var json = JsonSerializer.Serialize(PlanWriter.Create(b, t, ship.Name, "Sun"), PlanWriter.Options);
        var plan = JsonSerializer.Deserialize<EjectionPlan>(json, PlanWriter.Options);
        void Validate(double now) => plan.Check(ship.Name, "Kerbin", "Sun", now, b[0].Mu, b[0].Soi);
        Validate(202);
        plan.CheckState(t.SynchronizedDeparture.Value.Before);
        void Reject(Action action)
        {
            try
            {
                action();
            }
            catch (ArgumentException) { return; }
            throw new Exception("Invalid plan accepted");
        }
        Reject(() => Validate(plan.ut));
        Reject(() => plan.CheckState(ship.Orbit.State.State()));
        plan.burn[0] += 1;
        Reject(() => Validate(202));
    }
}

// SPDX-License-Identifier: MPL-2.0
using MGA_PC.KSP;
using MGA_PC.Cli;
using NUnit.Framework;
using System.Text.Json;
namespace MGA_PC;
public partial class Cases
{
    [Test]
    public void ImportFieldAndLine()
    {
        string file = Example("burn-183031");
        var raw = File.ReadAllText(file);
        PlanJson.Validate(raw, file, true);
        var error = Assert.Throws<InvalidDataException>(() => PlanJson.Validate(raw.Replace("\"schema\": 1", "\"schema\": null"), file, true));
        That(error.Message, Does.Contain(file).And.Contain("linha 2").And.Contain("$.schema"));
    }
    [Test]
    public void DsmPlanReplay()
    {
        var catalog = StockCatalog();
        var pair = new[] { "Kerbin", "Jool" }.Select(name => catalog.Single(b => b.Name == name)).ToArray();
        var p = new MgaProblem(pair, altitudeMeters: pair.Select(b => b.Atmosphere + 10000).ToArray(), vessel: Real("snapshot").Vessel.Orbit.State.State(), dsmMask: 1);
        var best = DifferentialEvolution.Optimize(p, 42);
        var path = TrajectoryRefiner.Refine(p, best.X, catalog: catalog, windowSeconds: 3600);
        That(path.Status, Is.EqualTo(SolverStatus.Success));
        var plan = FlightPlan.Build(pair, path, "test", "Sun");
        var json = JsonSerializer.Serialize(plan, PlanWriter.Options);
        PlanJson.Validate(json, "flightplan.json", false);
        var legacy = System.Text.Json.Nodes.JsonNode.Parse(json).AsObject();
        foreach (var name in new[] { "plane", "resonantPair", "returnYears", "returnBranch", "returnSeed", "returnSolution" })
            legacy.Remove(name);
        PlanJson.Validate(legacy.ToJsonString(), "legacy.json", false);
        That(plan.nodes.Select(n => n.kind), Is.EqualTo(new[] { "Ejection", "DSM", "Capture" }));
        Near(plan.nodes.Sum(n => EjectionPlan.Read(n.burn).Norm), path.DeltaV, 1e-7);
        var l = path.Legs[0];
        var pre = Go(l.Departure, p.Mu, l.Dsm.Offset);
        var end = Go(new StateVector(pre.R, pre.V + l.Dsm.Burn), p.Mu, l.End - l.Start - l.Dsm.Offset);
        Check(end.R, l.Arrival.R, 1);
        Check(end.V, l.Arrival.V, 1e-4);
    }
    [Test]
    public async Task PlanningWorker()
    {
        var catalog = StockCatalog();
        var job = new PlanningJob
        {
            From = catalog.Single(b => b.Name == "Kerbin"),
            To = catalog.Single(b => b.Name == "Eve"),
            Via = Array.Empty<BodySnapshot>(),
            Catalog = catalog,
            Name = "test",
            Parent = "Sun",
            Grid = false,
            Multi = false,
            Dsm = false,
            Apo = null,
            Start = 120,
            Width = 30000000,
            Budget = 90000000,
            Legs = 1,
            Milliseconds = 10000,
            Margin = 10000,
            Capture = true,
            Vessel = Real("snapshot").Vessel.Orbit.State.State()
        };
        await Task.Run(() => job.Run(default));
        That(job.Results.Count, Is.Positive);
        That(job.Results[0].Plan.nodes.Length, Is.EqualTo(2));
        job.Grid = true;
        await Task.Run(() => job.Run(default));
        That(job.Map.Cost.Length, Is.EqualTo(4096));
        Assert.Throws<OperationCanceledException>(() => job.Run(new CancellationToken(true)));
    }
    [TestCase("Kerbin", "Jool", "Duna")]
    [TestCase("Mun", "Minmus", null)]
    public void SiblingSearch(string from, string to, string via)
    {
        var d = Real("snapshot");
        var parent = d.Find(d.Find(from).Parent);
        var catalog = d.Bodies.Where(b => b.Parent == parent.Name).Select(b => b.Snapshot(parent, d.Ut.Value, false)).ToArray();
        BodySnapshot Find(string s) => catalog.Single(b => b.Name == s);
        var r = MGA_PC.Search.RouteSearcher.Run(Find(from), Find(to), catalog.Where(b => b.Name == via).ToArray(), catalog, b => b.Atmosphere + 10000,
            maxLegs: via == null ? 1 : 2, seed: 45, seeds: new[] { 45 }, generations: 15, topK: 8, vessel: via == null ? null : d.Vessel.Orbit.State.State(), milliseconds: 15000);
        That(r.Ranked.Any(h => h.Sequence.Length == (via == null ? 2 : 3) && h.Path.Residual <= .01), Is.True);
    }
}

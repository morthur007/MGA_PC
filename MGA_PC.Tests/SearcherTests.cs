// SPDX-License-Identifier: MPL-2.0
using MGA_PC.Search;
using NUnit.Framework;
namespace MGA_PC;
public partial class Cases
{
    static SearchReport Discover(int cap = 7, double budget = 9e7, CancellationToken token = default)
    {
        var c = StockCatalog();
        BodySnapshot B(string name) => c.Single(b => b.Name == name);
        return RouteSearcher.Run(B("Kerbin"), B("Jool"), new[] { B("Eve"), B("Kerbin"), B("Duna") }, c,
            b => b.Name switch { "Kerbin" => 80000, "Eve" => 110000, "Duna" => 70000, _ => 300000 },
            maxSequences: cap, budget: budget, generations: 80, milliseconds: 30000, seeds: new[] { 42, 7, 123 }, topK: 4,
            vessel: Real("snapshot").Vessel.Orbit.State.State(), token: token);
    }
    [Test]
    public void RankOnlyClosedPaths()
    {
        var report = Discover();
        Near(report.Tried, 7);
        Near(report.SeedRuns, 21);
        That(report.Refined > 21 && report.Refined <= 84, Is.True);
        That(report.Ranked.Any(r => string.Join(",", r.Sequence.Select(b => b.Name)) == "Kerbin,Eve,Kerbin,Jool"), Is.True);
        That(report.Ranked.Count >= 2 && !report.Truncated, Is.True);
        Near(report.Ranked.Count + report.RejectedRoutes.Count, 7);
        double cost = 0;
        foreach (var hit in report.Ranked)
        {
            That(hit.Path.DeltaV >= cost && hit.Path.SynchronizedDeparture.HasValue && hit.Duration <= 9e7, Is.True);
            That(hit.Sequence.Length <= 4 && hit.Path.Status == SolverStatus.Success, Is.True);
            cost = hit.Path.DeltaV;
        }
        That(report.Ranked.Any(r => r.Sequence.Count(b => b.Name == "Kerbin") == 2), Is.True);
    }
    [Test]
    public void SearchCapsAndBudget()
    {
        var report = Discover(2, 1);
        Near(report.Tried, 2);
        Near(report.Rejections["budget"], 2);
        That(report.Truncated, Is.True);
    }
    [Test]
    public void CancelDiscovery()
    {
        try
        {
            Discover(token: new CancellationToken(true));
        }
        catch (OperationCanceledException) { return; }
        throw new Exception("Did not cancel");
    }
}

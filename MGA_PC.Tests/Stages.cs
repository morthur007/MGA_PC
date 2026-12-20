// SPDX-License-Identifier: MPL-2.0
using System.Text.Json;
using MGA_PC.Cli;
using MGA_PC.KSP;
using MGA_PC.Search;
using NUnit.Framework;
namespace MGA_PC;
public partial class Cases
{
    [Test]
    public void StagedStars()
    {
        var tree = new Hierarchy();
        var c = StockCatalog();
        foreach (var name in new[] { "Kerbin", "Jool" })
        {
            var b = c.Single(x => x.Name == name);
            var star = new BodySnapshot(name + "Star", b.Mu * 100000, b.Radius * 100, b.Atmosphere * 100, b.Soi * 100, new StateVector(100 * b.Epoch.R, Math.Sqrt(1000) * b.Epoch.V), b.CentralMu * 100000, b.CentralRadius * 100);
            tree.Add("root", star);
            double r = star.Soi * .15;
            tree.Add(star.Name, new BodySnapshot(name, 1e10, 1e5, 0, 1e7, new StateVector(new Vec3d(r, 0), new Vec3d(0, Math.Sqrt(star.Mu / r))), star.Mu, star.Radius));
        }
        var route = StagedTransfer.Solve(tree, "Kerbin", "Jool");
        That(route, Is.Not.Null);
        That(route.Central.Sequence.Select(s => s.Name), Is.EqualTo(new[] { "KerbinStar", "JoolStar" }));
        That(route.Escape.BodyUT < route.Escape.BoundaryUT && route.Arrival.BodyUT > route.Arrival.BoundaryUT, Is.True);
    }
    [Test]
    public void FrozenRefit()
    {
        var dir = DumpPath("3716748");
        var data = FlightData.Load(Path.Combine(dir, "01-state.json"));
        var plan = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Path.Combine(dir, "02-plan.json"))).GetProperty("plan").Deserialize<FlightPlan>(PlanWriter.Options);
        var seq = plan.departure.sequence.Select(n => data.Find(n).Snapshot(data.Find(plan.departure.parent), data.Ut.Value, false)).ToArray();
        var order = new List<string>();
        var warp = new WarpSession();
        warp.Begin(null, x => order.Add("5x"));
        That(warp.Ready(false, true) || warp.Ready(true, true), Is.False);
        if (warp.Ready(true, true))
        {
            order.Add("read");
            var frozen = data.Vessel.Orbit.State.State();
            var updated = SelectedRoute.Refit(plan, seq, frozen);
            order.Add("refit");
            That(updated.departure.sequence, Is.EqualTo(plan.departure.sequence));
            Feedback("3716748");
            order.Add("feedback");
        }
        warp.Finish(true, false, x => order.Add("1x"));
        That(order, Is.EqualTo(new[] { "5x", "read", "refit", "feedback", "1x" }));
    }
}

// SPDX-License-Identifier: MPL-2.0
using System.Diagnostics;
using MGA_PC.Search;
namespace MGA_PC.Cli;
internal static class CoreBench
{
    public static int Run(string file)
    {
        var data = FlightData.Load(file);
        var sun = data.Find("Sun");
        var stock = data.Bodies.Where(b => b.Parent == "Sun").Select(b => b.Snapshot(sun, data.Ut.Value, false)).ToArray();
        BodySnapshot Extra(int i, double mu, double radius, double epoch, string prefix = "", double soi = 0)
        {
            double r = soi > 0 ? soi * (.12 + i * .03) : 1e11 * (1 + i * .2), v = Math.Sqrt(mu / r);
            return new BodySnapshot(prefix + "X" + i, 1e7, 1e4, 0, 2e5, new StateVector(new Vec3d(r, 0), new Vec3d(0, v)), mu, radius, epoch);
        }
        var large = stock.Concat(Enumerable.Range(1, 33).Select(i => Extra(i, sun.GravParameter, sun.Radius, data.Ut.Value))).ToArray();
        var stars = new[] { "Kerbin", "Duna", "Jool" }.Select((n, i) =>
        {
            var b = stock.Single(y => y.Name == n);
            return new BodySnapshot("Star" + i, b.Mu * 100000, b.Radius * 100, b.Atmosphere * 100, b.Soi * 100,
            new StateVector(100 * b.Epoch.R, Math.Sqrt(1000) * b.Epoch.V), b.CentralMu * 100000, b.CentralRadius * 100);
        }).ToArray();
        var systems = stars.Select(b => Enumerable.Range(1, 16).Select(i => Extra(i, b.Mu, b.Radius, 0, b.Name, b.Soi)).ToArray()).ToArray();
        void Measure(string name, BodySnapshot[] family, BodySnapshot a, BodySnapshot z)
        {
            var via = family.Where(x => x != a && x != z).ToArray();
            var p = new MgaProblem(new[] { a, z });
            var x = new[] { p.Upper[0] * .1, (p.Lower[1] + p.Upper[1]) / 2 };
            for (int i = 0; i < 2000; i++)
                p.Evaluate(x);
            var timer = new Stopwatch();
            double sum = 0;
            long start = GC.GetAllocatedBytesForCurrentThread();
            timer.Start();
            for (int i = 0; i < 40000; i++)
            {
                x[0] = p.Upper[0] * i / 40000;
                sum += p.Evaluate(x).DeltaV;
            }
            timer.Stop();
            long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
            double rate = 40000 / timer.Elapsed.TotalSeconds;
            GC.KeepAlive(sum);
            for (int rep = 0; rep < 4; rep++)
            {
                GC.Collect();
                var gc = GC.CollectionCount(0);
                long mem = GC.GetTotalAllocatedBytes(true);
                timer.Restart();
                var first = RouteSearcher.Run(a, z, Array.Empty<BodySnapshot>(), family, b => b.Atmosphere + 10000, maxLegs: 1, generations: 14, seeds: new[] { 42 }, milliseconds: 60000);
                double latency = first.Ranked.Count > 0 ? timer.Elapsed.TotalMilliseconds : double.NaN;
                var all = RouteSearcher.Run(a, z, via, family, b => b.Atmosphere + 10000, maxLegs: 2, maxSequences: 100, generations: 14, seeds: new[] { 42 }, milliseconds: 60000
#if !BASELINE
                , workers: 2
#endif
                );
                timer.Stop();
                long allocated = GC.GetTotalAllocatedBytes(true) - mem;
                if (rep != 0)
                    Console.WriteLine($"{name} ms={timer.Elapsed.TotalMilliseconds:F2} first={latency:F2} eval/s={rate:F0} pruned={via.Length + 1 - all.Tried}/{via.Length + 1} bytes={allocated} GC0={GC.CollectionCount(0) - gc} hot={bytes} hits={all.Ranked.Count}");
            }
        }
        Measure("stock17", stock, stock.Single(b => b.Name == "Kerbin"), stock.Single(b => b.Name == "Jool"));
        Measure("large50", large, stock.Single(b => b.Name == "Kerbin"), stock.Single(b => b.Name == "Jool"));
        Measure("stars52", stars, stars[0], stars[2]);
        GC.KeepAlive(systems);
#if !BASELINE
        var tree = new Hierarchy();
        for (int i = 0; i < stars.Length; i++)
        {
            tree.Add("Root", stars[i]);
            foreach (var body in systems[i])
                tree.Add(stars[i].Name, body);
        }
        var clock = Stopwatch.StartNew();
        var staged = StagedTransfer.Solve(tree, systems[0][0].Name, systems[2][0].Name);
        Console.WriteLine($"staged ms={clock.Elapsed.TotalMilliseconds:F2} complete={staged != null} escapeInterface={staged?.Escape.InterfaceImpulse.Norm:F2} arrivalInterface={staged?.Arrival.InterfaceImpulse.Norm:F2}");
#endif
        return 0;
    }
}
